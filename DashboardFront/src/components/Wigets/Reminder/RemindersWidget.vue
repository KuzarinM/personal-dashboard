<script setup>
import { ref, onMounted, onUnmounted } from 'vue'
import { request } from '@/api'
import { useOfflineSync } from '@/composables/useOfflineSync'
import AlarmOverlay from '@/components/Wigets/Reminder/AlarmOverlay.vue'

const props = defineProps({ dashboardId: Number })

const {
  isOffline,
  enqueueOperation,
  saveCache,
  loadCache,
  onSyncEvent,
  offSyncEvent
} = useOfflineSync()

const reminders = ref([])
const newMessage = ref('')
const timeInput = ref('')
const permissionStatus = ref(typeof Notification !== 'undefined' ? Notification.permission : 'default')
const recurrence = ref('None')
const loading = ref(false)
const isSubmitting = ref(false)

const activeAlarm = ref(null)
const ringingId = ref(null)
const useOverlay = ref(localStorage.getItem('reminders_overlay') !== 'false')

const toggleOverlay = () => {
  useOverlay.value = !useOverlay.value
  localStorage.setItem('reminders_overlay', useOverlay.value)
}

// --- TIME PARSER (Поддержка RU: ч/м/с и EN: h/m/s + HH:MM) ---
const parseTimeInput = (input) => {
  const now = new Date()
  const target = new Date(now)
  let intervalMin = 0
  const s = input.toLowerCase().trim()
  if (!s) return null

  const relRegex = /^(?:(\d+)\s*[hч])?\s*(?:(\d+)\s*[mм])?\s*(?:(\d+)\s*[sс])?$/i
  const matchRelative = s.match(relRegex)

  if (matchRelative && (matchRelative[1] || matchRelative[2] || matchRelative[3])) {
    const hours = parseInt(matchRelative[1] || '0', 10)
    const mins = parseInt(matchRelative[2] || '0', 10)
    const secs = parseInt(matchRelative[3] || '0', 10)

    if (hours + mins + secs > 0) {
      target.setHours(target.getHours() + hours)
      target.setMinutes(target.getMinutes() + mins)
      target.setSeconds(target.getSeconds() + secs)
      intervalMin = (hours * 60) + mins + (secs > 0 ? 1 : 0)
      return { target, intervalMin }
    }
    return null
  }

  const timeMatch = s.match(/^(\d{1,2}):(\d{2})$/)
  if (timeMatch) {
    const h = parseInt(timeMatch[1], 10)
    const m = parseInt(timeMatch[2], 10)
    if (h >= 0 && h <= 23 && m >= 0 && m <= 59) {
      target.setHours(h, m, 0, 0)
      if (target <= now) target.setDate(target.getDate() + 1)
      return { target, intervalMin: 0 }
    }
  }

  return null
}

const formatDisplayTime = (date, recType) => {
  const timeStr = date.toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' })
  if (recType === 'Daily') return `Every day ${timeStr}`
  if (recType === 'Interval') return `${timeStr} (Loop)`
  const now = new Date()
  if (date.toDateString() === now.toDateString()) return timeStr
  return `${date.toLocaleDateString([], { day: 'numeric', month: 'short' })} ${timeStr}`
}

const persistCache = () => {
  saveCache(`reminders_${props.dashboardId}`, reminders.value.map(r => ({
    id: r.id,
    message: r.message,
    targetTime: r.localDate.toISOString(),
    recurrenceType: r.recurrenceType,
    recurrenceIntervalMin: r.recurrenceIntervalMin
  })))
}

// --- API ACTIONS ---
const fetchReminders = async () => {
  loading.value = true
  try {
    const data = await request(`/reminders/${props.dashboardId}`, { skipAuthRedirect: true })
    reminders.value = data.map(r => {
      let dateStr = r.targetTime
      if (!dateStr.endsWith('Z') && !dateStr.includes('+')) dateStr += 'Z'
      return { ...r, localDate: new Date(dateStr) }
    })
    persistCache()
  } catch (e) {
    if (e.isNetworkError || isOffline.value) {
      const cached = loadCache(`reminders_${props.dashboardId}`, [])
      reminders.value = cached.map(r => ({ ...r, localDate: new Date(r.targetTime) }))
    }
  } finally {
    loading.value = false
  }
}

const addReminder = async () => {
  if (!newMessage.value || !timeInput.value) return
  isSubmitting.value = true
  const parsed = parseTimeInput(timeInput.value)
  if (!parsed) {
    alert('Format: "18:30", "30m", "30м", "1ч 15м", "20с"')
    isSubmitting.value = false
    return
  }

  let finalRecurrence = recurrence.value
  if (finalRecurrence === 'Interval' && parsed.intervalMin === 0) {
    finalRecurrence = 'None'
    alert('Loop requires relative time (e.g. "30m" / "30м"). Switched to Once.')
  }

  const payload = {
    message: newMessage.value,
    targetTime: parsed.target.toISOString(),
    recurrenceType: finalRecurrence,
    recurrenceIntervalMin: parsed.intervalMin
  }

  const applyOfflineCreate = () => {
    const tempId = -Date.now()
    reminders.value.push({
      id: tempId,
      ...payload,
      localDate: new Date(payload.targetTime)
    })
    reminders.value.sort((a, b) => a.localDate - b.localDate)
    persistCache()
    enqueueOperation('reminder_create', props.dashboardId, { tempId, ...payload })
    newMessage.value = ''
    timeInput.value = ''
    recurrence.value = 'None'
  }

  if (isOffline.value) {
    applyOfflineCreate()
    isSubmitting.value = false
    return
  }

  try {
    await request(`/reminders/${props.dashboardId}`, {
      method: 'POST',
      body: JSON.stringify(payload)
    })
    newMessage.value = ''
    timeInput.value = ''
    recurrence.value = 'None'
    await fetchReminders()
  } catch (e) {
    if (e.isNetworkError) applyOfflineCreate()
    else alert(e.message)
  } finally {
    isSubmitting.value = false
  }
}

const acknowledge = async (rem) => {
  if (!rem) return
  activeAlarm.value = null
  ringingId.value = null

  let nextTargetTimeIso = null
  if (rem.recurrenceType === 'None') {
    reminders.value = reminders.value.filter(r => r.id !== rem.id)
  } else if (rem.recurrenceType === 'Daily') {
    const next = new Date(rem.localDate)
    next.setDate(next.getDate() + 1)
    rem.localDate = next
    nextTargetTimeIso = next.toISOString()
  } else if (rem.recurrenceType === 'Interval') {
    const next = new Date(Date.now() + Math.max(1, rem.recurrenceIntervalMin) * 60000)
    rem.localDate = next
    nextTargetTimeIso = next.toISOString()
  }
  persistCache()

  if (isOffline.value || rem.id < 0) {
    enqueueOperation('reminder_ack', props.dashboardId, {
      id: rem.id,
      recurrenceType: rem.recurrenceType,
      nextTargetTimeIso
    })
    return
  }

  try {
    await request(`/reminders/${rem.id}/ack`, { method: 'POST' })
    await fetchReminders()
  } catch (e) {
    if (e.isNetworkError) {
      enqueueOperation('reminder_ack', props.dashboardId, {
        id: rem.id,
        recurrenceType: rem.recurrenceType,
        nextTargetTimeIso
      })
    } else {
      fetchReminders()
    }
  }
}

const deleteManual = async (id) => {
  reminders.value = reminders.value.filter(r => r.id !== id)
  persistCache()

  if (isOffline.value || id < 0) {
    enqueueOperation('reminder_delete', props.dashboardId, { id })
    return
  }

  try {
    await request(`/reminders/${id}`, { method: 'DELETE' })
  } catch (e) {
    if (e.isNetworkError) {
      enqueueOperation('reminder_delete', props.dashboardId, { id })
    }
  }
}

// --- ALARM LOGIC ---
const checkReminders = () => {
  const now = new Date()
  reminders.value.forEach(r => {
    if (r.localDate <= now) {
      if (ringingId.value === r.id) return
      triggerAlarm(r)
    }
  })
}

const triggerAlarm = (rem) => {
  ringingId.value = rem.id

  try {
    const ctx = new (window.AudioContext || window.webkitAudioContext)()
    const osc = ctx.createOscillator()
    const gain = ctx.createGain()
    osc.connect(gain)
    gain.connect(ctx.destination)
    osc.type = 'square'
    const t = ctx.currentTime
    osc.frequency.setValueAtTime(880, t)
    gain.gain.setValueAtTime(0.1, t); gain.gain.setValueAtTime(0, t + 0.1)
    gain.gain.setValueAtTime(0.1, t + 0.2); gain.gain.setValueAtTime(0, t + 0.3)
    gain.gain.setValueAtTime(0.1, t + 0.4); gain.gain.setValueAtTime(0, t + 0.5)
    osc.start()
    osc.stop(t + 0.6)
  } catch {}

  if (useOverlay.value) {
    activeAlarm.value = rem
  }

  if (typeof Notification !== 'undefined' && Notification.permission === 'granted') {
    const n = new Notification('⏰ ' + rem.message, {
      body: rem.recurrenceType !== 'None' ? 'Recurring Task Triggered' : 'Time is up!',
      requireInteraction: true,
      icon: '/favicon.svg'
    })
    n.onclick = () => {
      window.focus()
      acknowledge(rem)
    }
  }
}

const requestPermission = () => {
  if (typeof Notification !== 'undefined') {
    Notification.requestPermission().then(p => (permissionStatus.value = p))
  }
}

const handleSyncEvent = (event) => {
  if (event === 'outbox_flushed') {
    fetchReminders()
  }
}

let interval
onMounted(() => {
  fetchReminders()
  interval = setInterval(checkReminders, 1000)
  onSyncEvent(handleSyncEvent)
})
onUnmounted(() => {
  clearInterval(interval)
  offSyncEvent(handleSyncEvent)
})
</script>

<template>
  <div class="space-y-3 relative group/widget">
    <Teleport to="body">
      <AlarmOverlay
        :is-open="!!activeAlarm"
        :message="activeAlarm?.message"
        @dismiss="acknowledge(activeAlarm)"
      />
    </Teleport>

    <div class="flex items-center justify-between text-[10px] font-mono font-bold text-pink-500 uppercase tracking-widest border-b border-pink-500/20 pb-1">
      <span class="flex items-center gap-2"><span>🔔</span> REMINDERS</span>

      <div class="flex items-center gap-2">
        <button
          @click="toggleOverlay"
          class="text-[8px] border px-1 rounded transition md:opacity-0 md:group-hover/widget:opacity-100"
          :class="useOverlay ? 'text-pink-400 border-pink-500/50 hover:bg-pink-900/20' : 'text-zinc-600 border-zinc-700 hover:text-zinc-400'"
          :title="useOverlay ? 'Disable Fullscreen Alarm' : 'Enable Fullscreen Alarm'"
        >
          SCREEN: {{ useOverlay ? 'ON' : 'OFF' }}
        </button>
        <button v-if="permissionStatus !== 'granted'" @click="requestPermission" class="text-[8px] border border-pink-500/50 px-1 rounded hover:bg-pink-500 hover:text-black transition">ENABLE</button>
        <span v-else class="text-pink-500/50">{{ reminders.length }}</span>
      </div>
    </div>

    <div class="flex flex-col gap-2 bg-zinc-900/30 p-2 rounded border border-zinc-800">
      <input v-model="newMessage" class="bg-transparent border-b border-zinc-800 text-xs font-mono text-zinc-300 focus:border-pink-500 outline-none placeholder:text-zinc-700" placeholder="Task...">
      <div class="flex gap-2">
        <input v-model="timeInput" @keydown.enter="addReminder" class="flex-1 bg-transparent border-b border-zinc-800 text-xs font-mono text-pink-400 focus:border-pink-500 outline-none placeholder:text-zinc-600" placeholder="30м, 1ч, 30m, 18:30">
        <select v-model="recurrence" class="bg-zinc-950 text-[10px] text-zinc-500 border border-zinc-800 rounded outline-none focus:border-pink-500 cursor-pointer w-16">
          <option value="None">Once</option>
          <option value="Daily">Daily</option>
          <option value="Interval">Loop</option>
        </select>
        <button @click="addReminder" :disabled="isSubmitting" class="text-[10px] text-zinc-500 hover:text-pink-500 font-bold border border-zinc-700 px-2 rounded hover:border-pink-500 transition">
          {{ isSubmitting ? '...' : 'SET' }}
        </button>
      </div>
    </div>

    <div v-if="reminders.length === 0" class="text-zinc-700 text-[10px] font-mono italic text-center py-2">NO_ACTIVE_TASKS</div>
    <div v-else class="flex flex-col gap-1 max-h-40 overflow-y-auto custom-scrollbar">
      <div
        v-for="rem in reminders"
        :key="rem.id"
        class="flex items-center justify-between p-2 rounded border transition group"
        :class="[
          ringingId === rem.id
            ? 'bg-red-900/20 border-red-500 animate-pulse'
            : 'bg-zinc-900/50 border-zinc-800 hover:border-pink-500/30'
        ]"
      >
        <div class="flex flex-col overflow-hidden w-full cursor-pointer" @click="ringingId === rem.id ? acknowledge(rem) : null">
          <div class="flex justify-between items-center">
            <span class="text-xs font-bold truncate" :class="ringingId === rem.id ? 'text-red-400' : 'text-zinc-300'">{{ rem.message }}</span>
            <button v-if="ringingId === rem.id" class="text-[9px] bg-red-500 text-black px-1 rounded font-bold hover:bg-red-400 ml-2">ACK</button>
          </div>
          <div class="flex items-center gap-1 text-[9px] font-mono">
            <span :class="ringingId === rem.id ? 'text-red-300' : 'text-pink-400'">{{ formatDisplayTime(rem.localDate, rem.recurrenceType) }}</span>
            <span v-if="rem.recurrenceType !== 'None'" class="text-zinc-600 bg-zinc-800 px-1 rounded text-[8px]">↻</span>
          </div>
        </div>
        <button @click="deleteManual(rem.id)" class="text-zinc-600 hover:text-red-500 text-xs md:opacity-0 md:group-hover:opacity-100 transition px-1 ml-2">×</button>
      </div>
    </div>
  </div>
</template>

<style scoped>
.custom-scrollbar::-webkit-scrollbar { width: 3px; }
.custom-scrollbar::-webkit-scrollbar-thumb { background: #ec4899; }
</style>