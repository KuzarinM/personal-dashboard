<script setup>
import { ref, watch, onMounted, onBeforeUnmount } from 'vue'
import { request } from '@/api'
import { useOfflineSync } from '@/composables/useOfflineSync'
import NotesTabs from './NotesTabs.vue'
import NoteEditor from './NoteEditor.vue'
import NotesArchive from './NotesArchive.vue'
import NotePreview from './NotePreview.vue'

const props = defineProps({
  dashboardId: Number,
  initialNotes: { type: Array, default: () => [] },
  allowEdit: Boolean
})

const {
  isOffline,
  enqueueOperation,
  hasPendingNoteOp,
  onSyncEvent,
  offSyncEvent
} = useOfflineSync()

const widgetRef = ref(null)
const activeTabId = ref('links')
const notes = ref([])
const archivedNotes = ref([])
const showArchive = ref(false)
const isLoadingArchive = ref(false)
const previewUrl = ref(null)
const focusedNoteId = ref(null)

const openPreview = (url) => {
  previewUrl.value = url
  activeTabId.value = 'preview'
}
defineExpose({ openPreview })

// Сортировка: сначала закреплённые, затем Order, затем Id DESC (новые слева)
const sortNotes = () => {
  notes.value.sort((a, b) => {
    if (Boolean(a.pinned) !== Boolean(b.pinned)) {
      return Number(Boolean(b.pinned)) - Number(Boolean(a.pinned))
    }
    const orderDiff = (a.order ?? 0) - (b.order ?? 0)
    if (orderDiff !== 0) return orderDiff
    return (b.id ?? 0) - (a.id ?? 0)
  })
}

const mapServerNote = (n) => ({
  ...n,
  pinned: Boolean(n.isPinned),
  order: n.order ?? 0,
  type: n.type || 'Text',
  history: [{ content: n.content || '', cursor: 0 }],
  historyIndex: 0,
  serverContent: n.content || ''
})

watch(() => props.initialNotes, (newVal) => {
  if (!newVal) return

  if (notes.value.length === 0) {
    notes.value = newVal.map(mapServerNote)
    sortNotes()
    return
  }

  const serverIds = newVal.map(n => n.id)
  newVal.forEach(serverNote => {
    const localNote = notes.value.find(n => n.id === serverNote.id)
    if (localNote) {
      // Если по этой заметке есть несинхронизированная оффлайн-правка, не затираем её до синка
      if (hasPendingNoteOp(localNote.id)) {
        localNote.serverContent = serverNote.content || ''
        return
      }

      localNote.title = serverNote.title
      localNote.pinned = Boolean(serverNote.isPinned)
      localNote.order = serverNote.order ?? 0
      localNote.isArchived = serverNote.isArchived
      localNote.type = serverNote.type || 'Text'
      localNote.publicId = serverNote.publicId

      const isFocused = focusedNoteId.value === localNote.id
      if (localNote.content === localNote.serverContent) {
        if (localNote.content !== serverNote.content && !isFocused) {
          localNote.content = serverNote.content
          localNote.history = [{ content: serverNote.content || '', cursor: 0 }]
          localNote.historyIndex = 0
        }
      }
      localNote.serverContent = serverNote.content || ''
    } else {
      notes.value.push(mapServerNote(serverNote))
    }
  })

  // Удаляем отсутствующие на сервере, НО сохраняем временные оффлайн-заметки (id < 0)
  for (let i = notes.value.length - 1; i >= 0; i--) {
    const n = notes.value[i]
    if (n.id > 0 && !serverIds.includes(n.id)) {
      notes.value.splice(i, 1)
    }
  }

  sortNotes()
}, { deep: true, immediate: true })

const flushPendingDebouncesToOutbox = () => {
  // 1. Все активные 1с-таймеры дебаунса немедленно сбрасываем в outbox
  for (const [noteId, timer] of debounceTimers.entries()) {
    clearTimeout(timer)
    debounceTimers.delete(noteId)
    const note = notes.value.find(n => n.id === noteId)
    if (note && note.content !== note.serverContent) {
      enqueueOperation('note_update', props.dashboardId, {
        noteId: note.id,
        content: note.content,
        baseServerContent: note.serverContent ?? ''
      })
    }
  }

  // 2. Подхватываем любые оставшиеся UNSAVED-заметки, которых нет в очереди
  for (const note of notes.value) {
    if (note.content !== note.serverContent && !hasPendingNoteOp(note.id)) {
      enqueueOperation('note_update', props.dashboardId, {
        noteId: note.id,
        content: note.content,
        baseServerContent: note.serverContent ?? ''
      })
    }
  }
}

// --- SYNC EVENTS (маппинг tempId и pull при конфликте) ---
const handleSyncEvent = (event, data) => {
  if (event === 'before_outbox_flush') {
    flushPendingDebouncesToOutbox()
  } else if (event === 'note_id_mapped') {
    const { tempId, realNote } = data
    const localNote = notes.value.find(n => n.id === tempId)
    if (localNote) {
      localNote.id = realNote.id
      localNote.order = realNote.order ?? localNote.order
      localNote.serverContent = localNote.content
      if (activeTabId.value === tempId) {
        activeTabId.value = realNote.id
      }
    }
  } else if (event === 'note_synced') {
    const localNote = notes.value.find(n => n.id === data.noteId)
    if (localNote && localNote.content === data.content) {
      localNote.serverContent = data.content
    }
  } else if (event === 'note_conflict_pulled') {
    const { noteId, serverNote } = data
    const localNote = notes.value.find(n => n.id === noteId)
    if (localNote) {
      localNote.serverContent = serverNote.content || ''
      localNote.content = serverNote.content || ''
      localNote.history = [{ content: localNote.content, cursor: 0 }]
      localNote.historyIndex = 0
    }
  }
}

// --- HOTKEYS: ALT + СТРЕЛКИ ---
const handleTabSwitch = (direction) => {
  if (showArchive.value) return
  const tabs = ['links']
  if (previewUrl.value) tabs.push('preview')
  notes.value.forEach(n => tabs.push(n.id))

  const currentIndex = tabs.indexOf(activeTabId.value)
  if (currentIndex === -1) return

  let nextIndex = currentIndex + direction
  if (nextIndex < 0) nextIndex = tabs.length - 1
  if (nextIndex >= tabs.length) nextIndex = 0

  const nextTabId = tabs[nextIndex]
  activeTabId.value = nextTabId
  if (nextTabId !== 'preview') previewUrl.value = null
}

const onWindowKeyDown = (e) => {
  if (!e.altKey) return
  if (e.key === 'ArrowLeft' || e.key === 'ArrowRight') {
    const isInsideWidget = widgetRef.value && widgetRef.value.contains(document.activeElement)
    const isBodyActive = document.activeElement === document.body
    if (isInsideWidget || isBodyActive) {
      e.preventDefault()
      handleTabSwitch(e.key === 'ArrowRight' ? 1 : -1)
    }
  }
}

onMounted(() => {
  window.addEventListener('keydown', onWindowKeyDown)
  onSyncEvent(handleSyncEvent)
})
onBeforeUnmount(() => {
  window.removeEventListener('keydown', onWindowKeyDown)
  offSyncEvent(handleSyncEvent)
})

// --- API WRAPPERS ---
const apiCreate = async (type = 'Text') => {
  return await request('/notes', {
    method: 'POST',
    body: JSON.stringify({ dashboardId: props.dashboardId, title: 'New Note', type })
  })
}
const apiUpdate = async (noteId, payload) => {
  await request(`/notes/${noteId}`, { method: 'PATCH', body: JSON.stringify(payload) })
}
const apiDelete = async (noteId) => {
  await request(`/notes/${noteId}`, { method: 'DELETE' })
}
const fetchArchived = async () => {
  isLoadingArchive.value = true
  try {
    archivedNotes.value = await request(`/notes/archive/${props.dashboardId}`)
  } catch (e) {
    console.error(e)
  } finally {
    isLoadingArchive.value = false
  }
}

// --- DEBOUNCED SAVE WITH OFFLINE FALLBACK ---
const debounceTimers = new Map()
const onNoteSave = (note) => {
  if (!props.allowEdit) return
  clearTimeout(debounceTimers.get(note.id))

  const timer = setTimeout(async () => {
    const baseServerContent = note.serverContent ?? ''
    if (isOffline.value || note.id < 0) {
      enqueueOperation('note_update', props.dashboardId, {
        noteId: note.id,
        content: note.content,
        baseServerContent
      })
      return
    }
    try {
      await apiUpdate(note.id, { content: note.content })
      note.serverContent = note.content
    } catch (e) {
      if (e.isNetworkError) {
        enqueueOperation('note_update', props.dashboardId, {
          noteId: note.id,
          content: note.content,
          baseServerContent
        })
      } else {
        console.error(e)
      }
    }
  }, 1000)

  debounceTimers.set(note.id, timer)
}

const pullServerData = (note) => {
  note.content = note.serverContent
  note.history = [{ content: note.serverContent, cursor: 0 }]
  note.historyIndex = 0
}

// --- ACTIONS ---
const addNote = async () => {
  if (!props.allowEdit) return
  const minUnpinnedOrder = notes.value
    .filter(n => !n.pinned)
    .reduce((min, n) => Math.min(min, n.order ?? 0), 0)

  const createLocallyOffline = () => {
    const tempId = -Date.now()
    const newNote = {
      id: tempId,
      title: 'New Note',
      content: '',
      isArchived: false,
      pinned: false,
      isPinned: false,
      type: 'Text',
      order: minUnpinnedOrder - 1,
      serverContent: '',
      history: [{ content: '', cursor: 0 }],
      historyIndex: 0
    }
    notes.value.push(newNote)
    sortNotes()
    activeTabId.value = tempId
    showArchive.value = false
    previewUrl.value = null
    enqueueOperation('note_create', props.dashboardId, {
      tempId,
      title: 'New Note',
      type: 'Text',
      content: ''
    })
  }

  if (isOffline.value) {
    createLocallyOffline()
    return
  }

  try {
    const newNoteData = await apiCreate('Text')
    const newNote = mapServerNote(newNoteData)
    notes.value.push(newNote)
    sortNotes()
    activeTabId.value = newNote.id
    showArchive.value = false
    previewUrl.value = null
  } catch (e) {
    if (e.isNetworkError) createLocallyOffline()
    else alert(e.message)
  }
}

const togglePin = async (note) => {
  if (!props.allowEdit) return
  note.pinned = !note.pinned
  note.isPinned = note.pinned
  sortNotes()

  if (isOffline.value || note.id < 0) {
    enqueueOperation('note_update', props.dashboardId, { noteId: note.id, isPinned: note.pinned })
    return
  }
  try {
    await apiUpdate(note.id, { isPinned: note.pinned })
  } catch (e) {
    if (e.isNetworkError) {
      enqueueOperation('note_update', props.dashboardId, { noteId: note.id, isPinned: note.pinned })
    }
  }
}

const archiveNote = async (indexOrNote) => {
  if (!props.allowEdit) return
  const index = typeof indexOrNote === 'number'
    ? indexOrNote
    : notes.value.findIndex(n => n.id === indexOrNote.id)
  if (index === -1) return

  const note = notes.value[index]
  notes.value.splice(index, 1)
  if (activeTabId.value === note.id) activeTabId.value = 'links'

  if (isOffline.value || note.id < 0) {
    enqueueOperation('note_update', props.dashboardId, { noteId: note.id, isArchived: true })
    return
  }

  try {
    await apiUpdate(note.id, { isArchived: true })
    if (archivedNotes.value.length > 0) archivedNotes.value.unshift({ ...note, isArchived: true })
  } catch (e) {
    if (e.isNetworkError) {
      enqueueOperation('note_update', props.dashboardId, { noteId: note.id, isArchived: true })
    } else {
      notes.value.splice(index, 0, note)
      alert('Error')
    }
  }
}

const restoreNote = async (index) => {
  const note = archivedNotes.value[index]
  archivedNotes.value.splice(index, 1)
  try {
    await apiUpdate(note.id, { isArchived: false })
    notes.value.push({
      ...note,
      isArchived: false,
      pinned: Boolean(note.isPinned),
      order: note.order ?? 0,
      serverContent: note.content || '',
      history: [{ content: note.content || '', cursor: 0 }],
      historyIndex: 0
    })
    sortNotes()
  } catch (e) {
    if (e.isNetworkError) {
      enqueueOperation('note_update', props.dashboardId, { noteId: note.id, isArchived: false })
      notes.value.push({
        ...note,
        isArchived: false,
        pinned: Boolean(note.isPinned),
        order: note.order ?? 0,
        serverContent: note.content || '',
        history: [{ content: note.content || '', cursor: 0 }],
        historyIndex: 0
      })
      sortNotes()
    }
  }
}

const deleteForever = async (index) => {
  const note = archivedNotes.value[index]
  archivedNotes.value.splice(index, 1)
  if (isOffline.value || note.id < 0) {
    enqueueOperation('note_delete', props.dashboardId, { noteId: note.id })
    return
  }
  try {
    await apiDelete(note.id)
  } catch (e) {
    if (e.isNetworkError) {
      enqueueOperation('note_delete', props.dashboardId, { noteId: note.id })
    }
  }
}

const renameNote = async (note, explicitTitle = null) => {
  if (!props.allowEdit) return
  const t = explicitTitle !== null ? explicitTitle : prompt('Name:', note.title)
  if (!t) return
  note.title = t

  if (isOffline.value || note.id < 0) {
    enqueueOperation('note_update', props.dashboardId, { noteId: note.id, title: t })
    return
  }
  try {
    await apiUpdate(note.id, { title: t })
  } catch (e) {
    if (e.isNetworkError) {
      enqueueOperation('note_update', props.dashboardId, { noteId: note.id, title: t })
    }
  }
}

const toggleNoteType = async (note) => {
  if (!props.allowEdit) return
  if (note.type === 'Text') {
    const lines = note.content.split('\n').filter(l => l.trim())
    const items = lines.map(l => ({ text: l, done: false }))
    note.content = JSON.stringify(items)
    note.type = 'Checklist'
    note.history = []
  } else {
    try {
      const items = JSON.parse(note.content) || []
      note.content = items.map(i => (i.done ? '[x] ' : '[ ] ') + i.text).join('\n')
    } catch {
      note.content = ''
    }
    note.type = 'Text'
    note.history = [{ content: note.content, cursor: 0 }]
    note.historyIndex = 0
  }

  const baseServerContent = note.serverContent ?? ''
  if (isOffline.value || note.id < 0) {
    enqueueOperation('note_update', props.dashboardId, {
      noteId: note.id,
      type: note.type,
      content: note.content,
      baseServerContent
    })
    return
  }

  try {
    await apiUpdate(note.id, { type: note.type, content: note.content })
    note.serverContent = note.content
  } catch (e) {
    if (e.isNetworkError) {
      enqueueOperation('note_update', props.dashboardId, {
        noteId: note.id,
        type: note.type,
        content: note.content,
        baseServerContent
      })
    }
  }
}

const handleReorderNotes = async (reordered) => {
  if (!props.allowEdit) return
  reordered.forEach((n, idx) => { n.order = idx })
  notes.value = reordered
  sortNotes()

  const noteIds = notes.value.map(n => n.id)
  if (isOffline.value) {
    enqueueOperation('note_reorder', props.dashboardId, { noteIds })
    return
  }
  try {
    const validIds = noteIds.filter(id => id > 0)
    if (validIds.length > 0) {
      await request('/notes/reorder', {
        method: 'PUT',
        body: JSON.stringify({ dashboardId: props.dashboardId, noteIds: validIds })
      })
    }
  } catch (e) {
    if (e.isNetworkError) {
      enqueueOperation('note_reorder', props.dashboardId, { noteIds })
    }
  }
}

// --- NAVIGATION UI ---
const selectLinks = () => {
  if (!showArchive.value) {
    activeTabId.value = 'links'
    previewUrl.value = null
  }
}
const toggleArchiveView = () => {
  showArchive.value = !showArchive.value
  if (showArchive.value) {
    activeTabId.value = null
    previewUrl.value = null
    fetchArchived()
  } else {
    activeTabId.value = 'links'
  }
}
</script>

<template>
  <div
    ref="widgetRef"
    class="flex flex-col bg-zinc-900/30 border border-zinc-800 rounded-sm overflow-hidden h-full min-h-[500px] outline-none"
    tabindex="-1"
  >
    <NotesTabs
      :notes="notes"
      :activeTabId="activeTabId"
      :previewUrl="previewUrl"
      :showArchive="showArchive"
      :allowEdit="allowEdit"
      @select-links="selectLinks"
      @select-preview="activeTabId = 'preview'"
      @close-preview="previewUrl = null; activeTabId = 'links'"
      @select-note="(id) => { activeTabId = id; previewUrl = null }"
      @rename-note="renameNote"
      @toggle-pin="togglePin"
      @archive-note="archiveNote"
      @add-note="addNote"
      @toggle-archive-view="toggleArchiveView"
      @reorder-notes="handleReorderNotes"
    />

    <div class="flex-1 bg-[#1e1e1e] relative overflow-hidden flex flex-col">
      <div v-show="!showArchive && !previewUrl && activeTabId === 'links'" class="h-full bg-zinc-900/20">
        <slot name="links-content"></slot>
      </div>

      <NotePreview v-if="previewUrl && activeTabId === 'preview'" :url="previewUrl" />

      <NotesArchive
        v-if="showArchive"
        :archivedNotes="archivedNotes"
        :isLoading="isLoadingArchive"
        :allowEdit="allowEdit"
        @restore="restoreNote"
        @delete-forever="deleteForever"
      />

      <template v-if="!showArchive && !previewUrl">
        <template v-for="note in notes" :key="note.id">
          <NoteEditor
            v-show="activeTabId === note.id"
            :note="note"
            :allowEdit="allowEdit"
            @save="onNoteSave"
            @pull="pullServerData"
            @rename="renameNote"
            @toggle-type="toggleNoteType"
            @toggle-pin="togglePin"
            @archive-note="archiveNote"
            @focus="focusedNoteId = note.id"
            @blur="focusedNoteId = null"
          />
        </template>
      </template>
    </div>
  </div>
</template>