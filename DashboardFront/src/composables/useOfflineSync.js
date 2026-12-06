import { ref, computed } from 'vue'

const OUTBOX_KEY = 'dash_outbox_v1'

const isNetworkOnline = ref(typeof navigator !== 'undefined' ? navigator.onLine : true)
const isBackendReachable = ref(true)
const isSignalRConnected = ref(true)
const hasSignalRInitialized = ref(false)
const hasConnectedOnce = ref(false)

let wasOffline = false
let _requestFn = null
let retryFlushTimer = null
const syncListeners = new Set()

const loadOutboxFromStorage = () => {
  try {
    const raw = localStorage.getItem(OUTBOX_KEY)
    return raw ? JSON.parse(raw) : []
  } catch {
    return []
  }
}

const outbox = ref(loadOutboxFromStorage())
const isFlushing = ref(false)

const saveOutbox = () => {
  try {
    localStorage.setItem(OUTBOX_KEY, JSON.stringify(outbox.value))
  } catch (e) {
    console.warn('[OfflineSync] Failed to persist outbox', e)
  }
}

// --- AUDIO ALERTS ---
export function playDisconnectBeep() {
  try {
    const AudioCtx = window.AudioContext || window.webkitAudioContext
    if (!AudioCtx) return
    const ctx = new AudioCtx()
    const osc = ctx.createOscillator()
    const gain = ctx.createGain()
    osc.connect(gain)
    gain.connect(ctx.destination)
    osc.type = 'square'
    osc.frequency.setValueAtTime(880, ctx.currentTime)
    gain.gain.setValueAtTime(0.1, ctx.currentTime)
    osc.start()
    osc.stop(ctx.currentTime + 0.7)
    osc.onended = () => ctx.close().catch(() => {})
  } catch {}
}

export function playReconnectBeep() {
  try {
    const AudioCtx = window.AudioContext || window.webkitAudioContext
    if (!AudioCtx) return
    const ctx = new AudioCtx()
    const osc = ctx.createOscillator()
    const gain = ctx.createGain()
    osc.connect(gain)
    gain.connect(ctx.destination)
    osc.type = 'sine'
    const t = ctx.currentTime
    osc.frequency.setValueAtTime(1100, t)
    gain.gain.setValueAtTime(0.06, t)
    gain.gain.setValueAtTime(0, t + 0.08)
    gain.gain.setValueAtTime(0.06, t + 0.14)
    gain.gain.setValueAtTime(0, t + 0.22)
    osc.start(t)
    osc.stop(t + 0.24)
    osc.onended = () => ctx.close().catch(() => {})
  } catch {}
}

const scheduleRetryFlush = () => {
  clearTimeout(retryFlushTimer)
  if (outbox.value.length === 0 || !isNetworkOnline.value) return
  retryFlushTimer = setTimeout(() => {
    flushOutbox()
  }, 3000)
}

const evaluateTransition = () => {
  const currentlyOffline =
    !isNetworkOnline.value ||
    !isBackendReachable.value ||
    (hasSignalRInitialized.value && !isSignalRConnected.value)

  if (!hasConnectedOnce.value) {
    if (!currentlyOffline && hasSignalRInitialized.value && isSignalRConnected.value) {
      hasConnectedOnce.value = true
      wasOffline = false
    }
    return
  }

  if (currentlyOffline && !wasOffline) {
    wasOffline = true
    playDisconnectBeep()
  } else if (!currentlyOffline && wasOffline) {
    wasOffline = false
    playReconnectBeep()
    flushOutbox()
  }
}

export function registerSyncRequest(fn) {
  _requestFn = fn
}

export function markBackendUp() {
  if (!isBackendReachable.value) {
    isBackendReachable.value = true
    evaluateTransition()
  }
  if (!hasConnectedOnce.value && isNetworkOnline.value) {
    hasConnectedOnce.value = true
  }
}

export function markBackendDown() {
  if (isBackendReachable.value) {
    isBackendReachable.value = false
    evaluateTransition()
  }
}

export function setSignalRState(connected, initialized = true) {
  hasSignalRInitialized.value = initialized
  isSignalRConnected.value = connected
  if (connected) {
    isBackendReachable.value = true
  }
  evaluateTransition()
}

export function saveCache(key, data) {
  try {
    localStorage.setItem(`dash_cache_${key}`, JSON.stringify(data))
  } catch {}
}

export function loadCache(key, fallback = null) {
  try {
    const raw = localStorage.getItem(`dash_cache_${key}`)
    return raw ? JSON.parse(raw) : fallback
  } catch {
    return fallback
  }
}

export function enqueueOperation(type, dashboardId, payload) {
  const list = outbox.value

  if (type === 'note_update') {
    const existingCreate = list.find(o => o.type === 'note_create' && o.payload.tempId === payload.noteId)
    if (existingCreate) {
      if (payload.title !== undefined) existingCreate.payload.title = payload.title
      if (payload.content !== undefined) existingCreate.payload.content = payload.content
      if (payload.isPinned !== undefined) existingCreate.payload.isPinned = payload.isPinned
      if (payload.isArchived !== undefined) existingCreate.payload.isArchived = payload.isArchived
      if (payload.type !== undefined) existingCreate.payload.type = payload.type
      saveOutbox()
      return
    }

    const existingUpdate = list.find(o => o.type === 'note_update' && o.payload.noteId === payload.noteId)
    if (existingUpdate) {
      const base = existingUpdate.payload.baseServerContent ?? payload.baseServerContent
      existingUpdate.payload = { ...existingUpdate.payload, ...payload, baseServerContent: base }
      saveOutbox()
      return
    }
  }

  if (type === 'note_delete' && payload.noteId < 0) {
    outbox.value = list.filter(o =>
      !(o.type === 'note_create' && o.payload.tempId === payload.noteId) &&
      !(o.type === 'note_update' && o.payload.noteId === payload.noteId)
    )
    saveOutbox()
    return
  }

  if (type === 'note_reorder') {
    outbox.value = list.filter(o => !(o.type === 'note_reorder' && o.dashboardId === dashboardId))
  }

  if (type === 'reminder_ack' && payload.id < 0) {
    const existingCreate = list.find(o => o.type === 'reminder_create' && o.payload.tempId === payload.id)
    if (existingCreate) {
      if (payload.recurrenceType === 'None') {
        outbox.value = list.filter(o => !(o.type === 'reminder_create' && o.payload.tempId === payload.id))
      } else if (payload.nextTargetTimeIso) {
        existingCreate.payload.targetTime = payload.nextTargetTimeIso
      }
      saveOutbox()
      return
    }
  }

  if (type === 'reminder_delete' && payload.id < 0) {
    outbox.value = list.filter(o => !(o.type === 'reminder_create' && o.payload.tempId === payload.id))
    saveOutbox()
    return
  }

  outbox.value.push({
    id: `op_${Date.now()}_${Math.random().toString(36).slice(2, 7)}`,
    type,
    dashboardId,
    payload,
    createdAt: Date.now()
  })
  saveOutbox()
}

export function hasPendingNoteOp(noteId) {
  return outbox.value.some(o =>
    (o.type === 'note_update' && o.payload.noteId === noteId) ||
    (o.type === 'note_create' && o.payload.tempId === noteId)
  )
}

const notifySyncListeners = (event, data) => {
  syncListeners.forEach(cb => {
    try { cb(event, data) } catch {}
  })
}

export async function flushOutbox() {
  if (isFlushing.value || !_requestFn) return
  if (!isNetworkOnline.value) return

  // Сбрасываем активные дебаунсы (например, текст заметки) в очередь перед отправкой
  notifySyncListeners('before_outbox_flush', {})

  if (outbox.value.length === 0) return

  clearTimeout(retryFlushTimer)
  isFlushing.value = true
  const serverNotesCache = new Map()
  let syncedAny = false
  let stoppedByNetwork = false

  try {
    while (outbox.value.length > 0) {
      const op = outbox.value[0]
      try {
        if (op.type === 'note_create') {
          const created = await _requestFn('/notes', {
            method: 'POST',
            body: JSON.stringify({
              dashboardId: op.dashboardId,
              title: op.payload.title || 'New Note',
              type: op.payload.type || 'Text'
            })
          })

          const patch = {}
          if (op.payload.content) patch.content = op.payload.content
          if (op.payload.isPinned) patch.isPinned = op.payload.isPinned
          if (op.payload.isArchived) patch.isArchived = op.payload.isArchived
          if (Object.keys(patch).length > 0) {
            await _requestFn(`/notes/${created.id}`, {
              method: 'PATCH',
              body: JSON.stringify(patch)
            })
          }

          const tempId = op.payload.tempId
          outbox.value.slice(1).forEach(nextOp => {
            if (nextOp.type === 'note_reorder' && Array.isArray(nextOp.payload.noteIds)) {
              nextOp.payload.noteIds = nextOp.payload.noteIds.map(id => id === tempId ? created.id : id)
            } else if (nextOp.payload?.noteId === tempId) {
              nextOp.payload.noteId = created.id
            }
          })
          notifySyncListeners('note_id_mapped', { tempId, realNote: created })
        }
        else if (op.type === 'note_update') {
          const patchPayload = { ...op.payload }
          const noteId = patchPayload.noteId
          const baseServerContent = patchPayload.baseServerContent
          delete patchPayload.noteId
          delete patchPayload.baseServerContent

          let pulledConflict = false
          if (patchPayload.content !== undefined && baseServerContent !== undefined) {
            if (!serverNotesCache.has(op.dashboardId)) {
              const srvNotes = await _requestFn(`/content/${op.dashboardId}/notes`)
              serverNotesCache.set(op.dashboardId, srvNotes)
            }
            const srvNotes = serverNotesCache.get(op.dashboardId) || []
            const srvNote = srvNotes.find(n => n.id === noteId)

            if (srvNote && (srvNote.content ?? '') !== (baseServerContent ?? '')) {
              delete patchPayload.content
              pulledConflict = true
              notifySyncListeners('note_conflict_pulled', { noteId, serverNote: srvNote })
            }
          }

          if (Object.keys(patchPayload).length > 0) {
            await _requestFn(`/notes/${noteId}`, {
              method: 'PATCH',
              body: JSON.stringify(patchPayload)
            })
            if (!pulledConflict && patchPayload.content !== undefined) {
              notifySyncListeners('note_synced', { noteId, content: patchPayload.content })
            }
          }
        }
        else if (op.type === 'note_delete') {
          await _requestFn(`/notes/${op.payload.noteId}`, { method: 'DELETE' })
        }
        else if (op.type === 'note_reorder') {
          const validIds = (op.payload.noteIds || []).filter(id => id > 0)
          if (validIds.length > 0) {
            await _requestFn('/notes/reorder', {
              method: 'PUT',
              body: JSON.stringify({ dashboardId: op.dashboardId, noteIds: validIds })
            })
          }
        }
        else if (op.type === 'reminder_create') {
          const created = await _requestFn(`/reminders/${op.dashboardId}`, {
            method: 'POST',
            body: JSON.stringify({
              message: op.payload.message,
              targetTime: op.payload.targetTime,
              recurrenceType: op.payload.recurrenceType,
              recurrenceIntervalMin: op.payload.recurrenceIntervalMin
            })
          })
          const tempId = op.payload.tempId
          outbox.value.slice(1).forEach(nextOp => {
            if ((nextOp.type === 'reminder_ack' || nextOp.type === 'reminder_delete') && nextOp.payload?.id === tempId) {
              nextOp.payload.id = created.id
            }
          })
        }
        else if (op.type === 'reminder_ack') {
          await _requestFn(`/reminders/${op.payload.id}/ack`, { method: 'POST' })
        }
        else if (op.type === 'reminder_delete') {
          await _requestFn(`/reminders/${op.payload.id}`, { method: 'DELETE' })
        }
        else if (op.type === 'time_log') {
          await _requestFn('/time/log', {
            method: 'POST',
            body: JSON.stringify(op.payload)
          })
        }
        else if (op.type === 'time_delete') {
          if (op.payload.id > 0) {
            await _requestFn(`/time/entries/${op.payload.id}`, { method: 'DELETE' })
          }
        }
        else if (op.type === 'time_tag_add') {
          if (op.payload.taskId > 0) {
            await _requestFn(`/time/tasks/${op.payload.taskId}/tags`, {
              method: 'POST',
              body: JSON.stringify({ tagName: op.payload.tagName })
            })
          }
        }
        else if (op.type === 'time_tag_remove') {
          if (op.payload.taskId > 0 && op.payload.tagId > 0) {
            await _requestFn(`/time/tasks/${op.payload.taskId}/tags/${op.payload.tagId}`, {
              method: 'DELETE'
            })
          }
        }

        outbox.value.shift()
        saveOutbox()
        syncedAny = true
      } catch (err) {
        if (err?.isNetworkError) {
          stoppedByNetwork = true
          break
        }
        console.warn('[OfflineSync] Dropping failed operation:', op.type, err.message)
        outbox.value.shift()
        saveOutbox()
      }
    }
  } finally {
    isFlushing.value = false
    if (stoppedByNetwork) {
      scheduleRetryFlush()
    }
    if (syncedAny) {
      notifySyncListeners('outbox_flushed', {})
    }
  }
}

if (typeof window !== 'undefined') {
  window.addEventListener('online', () => {
    isNetworkOnline.value = true
    isBackendReachable.value = true
    evaluateTransition()
    flushOutbox()
  })

  window.addEventListener('offline', () => {
    isNetworkOnline.value = false
    clearTimeout(retryFlushTimer)
    evaluateTransition()
  })
}

export function useOfflineSync() {
  const isOffline = computed(() =>
    !isNetworkOnline.value ||
    !isBackendReachable.value ||
    (hasSignalRInitialized.value && !isSignalRConnected.value)
  )

  const pendingCount = computed(() => outbox.value.length)
  const onSyncEvent = (cb) => syncListeners.add(cb)
  const offSyncEvent = (cb) => syncListeners.delete(cb)

  return {
    isOffline,
    isNetworkOnline,
    isBackendReachable,
    isFlushing,
    pendingCount,
    outbox,
    enqueueOperation,
    hasPendingNoteOp,
    flushOutbox,
    saveCache,
    loadCache,
    onSyncEvent,
    offSyncEvent
  }
}