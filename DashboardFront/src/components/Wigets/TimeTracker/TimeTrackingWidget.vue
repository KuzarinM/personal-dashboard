<script setup>
import { ref, onMounted, onUnmounted, computed } from 'vue'
import { request } from '@/api'
import { useOfflineSync } from '@/composables/useOfflineSync'
import { useSignalR } from '@/composables/useSignalR'

const props = defineProps({ dashboardId: Number })

const {
  isOffline,
  enqueueOperation,
  saveCache,
  loadCache,
  onSyncEvent,
  offSyncEvent
} = useOfflineSync()

const selectedDate = ref(new Date())
const summary = ref({ totalLogged: '00:00', totalMinutes: 0, tasks: [] })
const loading = ref(true)

const logModel = ref({ taskName: '', timeInput: '' })
const timeInputRef = ref(null)
const dateInputRef = ref(null)

const { on, off } = useSignalR()

// Локальная дата YYYY-MM-DD без UTC-сдвига
const getLocalDateKey = (dateObj = selectedDate.value) => {
  const y = dateObj.getFullYear()
  const m = String(dateObj.getMonth() + 1).padStart(2, '0')
  const d = String(dateObj.getDate()).padStart(2, '0')
  return `${y}-${m}-${d}`
}

const displayDate = computed(() => {
  const today = new Date()
  if (selectedDate.value.toDateString() === today.toDateString()) return 'TODAY'
  return selectedDate.value.toLocaleDateString('en-US', { day: 'numeric', month: 'short' }).toUpperCase()
})

const datePickerValue = computed({
  get: () => getLocalDateKey(selectedDate.value),
  set: (val) => {
    if (!val) return
    const [y, m, d] = val.split('-').map(Number)
    selectedDate.value = new Date(y, m - 1, d, 12, 0, 0)
    fetchSummary()
  }
})

const changeDate = (days) => {
  const d = new Date(selectedDate.value)
  d.setDate(d.getDate() + days)
  selectedDate.value = d
  fetchSummary()
}

const openDatePicker = () => {
  if (dateInputRef.value) {
    try { dateInputRef.value.showPicker() }
    catch { dateInputRef.value.focus() }
  }
}

// Локальный парсер времени (зеркало бэкенда для оффлайна)
const parseTimeMinutes = (input) => {
  const s = input.trim().toLowerCase()
  const intervalMatch = s.match(/^(\d{1,2}):(\d{2})\s*-\s*(\d{1,2}):(\d{2})$/)
  if (intervalMatch) {
    const startMin = parseInt(intervalMatch[1], 10) * 60 + parseInt(intervalMatch[2], 10)
    let endMin = parseInt(intervalMatch[3], 10) * 60 + parseInt(intervalMatch[4], 10)
    if (endMin < startMin) endMin += 24 * 60
    return endMin - startMin
  }
  let total = 0
  const hMatch = s.match(/(\d+)\s*[hч]/)
  if (hMatch) total += parseInt(hMatch[1], 10) * 60
  const mMatch = s.match(/(\d+)\s*[mм]/)
  if (mMatch) total += parseInt(mMatch[1], 10)
  return total > 0 ? total : null
}

const formatMinutes = (mins) => {
  const h = Math.floor(mins / 60)
  const m = mins % 60
  return `${String(h).padStart(2, '0')}:${String(m).padStart(2, '0')}`
}

const persistCache = () => {
  saveCache(`time_${getLocalDateKey()}`, summary.value)
}

const recalcSummaryTotals = () => {
  let total = 0
  summary.value.tasks.forEach(t => {
    t.minutes = t.entries.reduce((acc, e) => acc + (e.minutes || 0), 0)
    t.formattedTime = formatMinutes(t.minutes)
    total += t.minutes
  })
  summary.value.tasks = summary.value.tasks.filter(t => t.entries.length > 0)
  summary.value.totalMinutes = total
  summary.value.totalLogged = formatMinutes(total)
  persistCache()
}

// --- API ACTIONS ---
const fetchSummary = async () => {
  loading.value = true
  const dateKey = getLocalDateKey()
  try {
    const data = await request(`/time/daily-summary?date=${encodeURIComponent(dateKey)}`)
    summary.value = {
      totalLogged: data.totalFormatted || '00:00',
      totalMinutes: data.totalMinutes || 0,
      tasks: data.tasks || []
    }
    persistCache()
  } catch (e) {
    if (e.isNetworkError || isOffline.value) {
      const cached = loadCache(`time_${dateKey}`, { totalLogged: '00:00', totalMinutes: 0, tasks: [] })
      summary.value = cached
    } else {
      console.error('TimeTracker Error:', e)
    }
  } finally {
    loading.value = false
  }
}

const logTime = async () => {
  if (!logModel.value.taskName || !logModel.value.timeInput) return
  const minutes = parseTimeMinutes(logModel.value.timeInput)
  if (!minutes) {
    alert("Invalid time format. Use '1h 30m', '1ч', '20м' or '10:00-11:30'")
    return
  }

  const payload = {
    taskName: logModel.value.taskName.trim(),
    timeInput: logModel.value.timeInput.trim(),
    tags: [],
    date: getLocalDateKey()
  }

  const applyOfflineLog = () => {
    let task = summary.value.tasks.find(t => t.taskName.toLowerCase() === payload.taskName.toLowerCase())
    if (!task) {
      task = {
        taskId: -Date.now(),
        taskName: payload.taskName,
        minutes: 0,
        formattedTime: '00:00',
        tags: [],
        entries: []
      }
      summary.value.tasks.push(task)
    }
    task.entries.push({
      id: -Date.now(),
      minutes,
      formattedTime: formatMinutes(minutes)
    })
    recalcSummaryTotals()
    enqueueOperation('time_log', props.dashboardId, payload)
    logModel.value.taskName = ''
    logModel.value.timeInput = ''
  }

  if (isOffline.value) {
    applyOfflineLog()
    return
  }

  loading.value = true
  try {
    await request('/time/log', {
      method: 'POST',
      body: JSON.stringify(payload)
    })
    logModel.value.taskName = ''
    logModel.value.timeInput = ''
    await fetchSummary()
  } catch (e) {
    loading.value = false
    if (e.isNetworkError) applyOfflineLog()
    else alert(e.message)
  }
}

const deleteEntry = async (id) => {
  if (!confirm('Delete this time entry?')) return

  const applyOfflineDelete = () => {
    summary.value.tasks.forEach(t => {
      t.entries = t.entries.filter(e => e.id !== id)
    })
    recalcSummaryTotals()
    if (id > 0) {
      enqueueOperation('time_delete', props.dashboardId, { id })
    }
  }

  if (isOffline.value || id < 0) {
    applyOfflineDelete()
    return
  }

  loading.value = true
  try {
    await request(`/time/entries/${id}`, { method: 'DELETE' })
    await fetchSummary()
  } catch (e) {
    loading.value = false
    if (e.isNetworkError) applyOfflineDelete()
  }
}

const addTag = async (taskId) => {
  const tag = prompt('Enter new tag name (e.g. dev, bugfix):')
  if (!tag) return

  if (isOffline.value || taskId < 0) {
    const t = summary.value.tasks.find(x => x.taskId === taskId)
    if (t && !t.tags.some(tg => (tg.name || '').toLowerCase() === tag.trim().toLowerCase())) {
      t.tags.push({ id: -Date.now(), name: tag.trim() })
      persistCache()
    }
    if (taskId > 0) {
      enqueueOperation('time_tag_add', props.dashboardId, { taskId, tagName: tag.trim() })
    }
    return
  }

  loading.value = true
  try {
    await request(`/time/tasks/${taskId}/tags`, {
      method: 'POST',
      body: JSON.stringify({ tagName: tag })
    })
    await fetchSummary()
  } catch (e) {
    loading.value = false
    if (e.isNetworkError) {
      enqueueOperation('time_tag_add', props.dashboardId, { taskId, tagName: tag.trim() })
    }
  }
}

const removeTag = async (taskId, tagId) => {
  if (isOffline.value || taskId < 0 || tagId < 0) {
    const t = summary.value.tasks.find(x => x.taskId === taskId)
    if (t) {
      t.tags = t.tags.filter(tg => tg.id !== tagId)
      persistCache()
    }
    if (taskId > 0 && tagId > 0) {
      enqueueOperation('time_tag_remove', props.dashboardId, { taskId, tagId })
    }
    return
  }

  loading.value = true
  try {
    await request(`/time/tasks/${taskId}/tags/${tagId}`, { method: 'DELETE' })
    await fetchSummary()
  } catch (e) {
    loading.value = false
    if (e.isNetworkError) {
      enqueueOperation('time_tag_remove', props.dashboardId, { taskId, tagId })
    }
  }
}

const appendToTask = (taskName) => {
  logModel.value.taskName = taskName
  if (timeInputRef.value) timeInputRef.value.focus()
}

const handleSyncEvent = (event) => {
  if (event === 'outbox_flushed') {
    fetchSummary()
  }
}

onMounted(() => {
  fetchSummary()
  onSyncEvent(handleSyncEvent)
  on('timetracking', fetchSummary)
})
onUnmounted(() => {
  offSyncEvent(handleSyncEvent)
  off('timetracking', fetchSummary)
})

</script>

<template>
  <div class="space-y-3 relative group/widget flex flex-col">
    <div class="flex items-center justify-between text-[10px] font-mono font-bold text-teal-500 uppercase tracking-widest border-b border-teal-500/20 pb-1 relative z-20">
      <span class="flex items-center gap-2"><span>⏱️</span> TIME_TRACKER</span>

      <div class="flex items-center gap-2 bg-teal-900/10 border border-teal-500/30 rounded px-1 relative">
        <button @click="changeDate(-1)" class="hover:text-white px-1 transition"><</button>
        <div class="relative flex items-center justify-center min-w-[50px] group/date">
          <span @click="openDatePicker" class="text-center text-[9px] cursor-pointer group-hover/date:text-white transition">
            {{ displayDate }}
          </span>
          <input
            type="date"
            ref="dateInputRef"
            v-model="datePickerValue"
            class="absolute w-0 h-0 opacity-0 pointer-events-none"
            tabindex="-1"
          >
        </div>
        <button @click="changeDate(1)" class="hover:text-white px-1 transition">></button>
      </div>
    </div>

    <div class="relative flex-1 flex flex-col gap-3 min-h-[150px]">
      <div
        v-if="loading"
        class="absolute inset-0 z-50 flex flex-col items-center justify-center bg-zinc-950/70 backdrop-blur-sm rounded border border-teal-500/20"
      >
        <div class="w-6 h-6 border-2 border-teal-500/20 border-t-teal-500 rounded-full animate-spin mb-3"></div>
        <span class="text-teal-500 font-mono text-[9px] tracking-widest animate-pulse uppercase">Syncing_Data...</span>
      </div>

      <div :class="{ 'opacity-30 pointer-events-none blur-[1px]': loading }" class="transition-all duration-300 flex flex-col gap-3 flex-1">
        <div class="flex justify-between items-center text-xs font-mono bg-zinc-900/30 p-2 rounded border border-zinc-800">
          <span class="text-zinc-500 uppercase tracking-widest">Total Logged</span>
          <span class="text-teal-400 font-bold text-sm tracking-wider">{{ summary.totalLogged }}</span>
        </div>

        <div class="flex flex-col gap-2 bg-zinc-900/50 p-2 rounded border border-zinc-800 focus-within:border-teal-500/50 transition">
          <input
            v-model="logModel.taskName"
            placeholder="Task name..."
            class="w-full bg-transparent border-b border-zinc-800 text-xs font-mono text-zinc-300 focus:border-teal-500 outline-none pb-1 placeholder:text-zinc-700"
          >
          <div class="flex gap-2">
            <input
              ref="timeInputRef"
              v-model="logModel.timeInput"
              @keydown.enter="logTime"
              placeholder="1h 30m / 1ч 30м"
              class="flex-1 bg-transparent border-b border-zinc-800 text-xs font-mono text-teal-400 focus:border-teal-500 outline-none placeholder:text-zinc-700"
            >
            <button
              @click="logTime"
              :disabled="loading"
              class="text-[10px] bg-teal-900/20 text-teal-500 font-bold border border-teal-500/30 px-3 rounded hover:bg-teal-500 hover:text-black transition disabled:opacity-50"
            >
              LOG
            </button>
          </div>
        </div>

        <div v-if="summary.tasks.length === 0" class="text-zinc-700 text-[10px] font-mono italic text-center py-4 border border-dashed border-zinc-800 rounded">
          NO_RECORDS_FOUND
        </div>

        <div v-else class="flex flex-col gap-2 max-h-56 overflow-y-auto custom-scrollbar pr-1">
          <div
            v-for="task in summary.tasks"
            :key="task.taskId + task.taskName"
            class="bg-zinc-900/40 border border-zinc-800 rounded p-2 flex flex-col gap-1.5 group/task hover:border-teal-500/30 transition"
          >
            <div class="flex justify-between items-start">
              <span
                class="text-xs font-bold text-zinc-300 cursor-pointer hover:text-teal-400 transition truncate mr-2"
                @click="appendToTask(task.taskName)"
                :title="task.taskName"
              >
                {{ task.taskName }}
              </span>
              <div class="flex items-center gap-2 flex-shrink-0">
                <span class="text-[10px] font-mono font-bold text-teal-500 bg-teal-900/20 px-1 rounded">{{ task.formattedTime }}</span>
                <button @click="appendToTask(task.taskName)" class="text-zinc-600 hover:text-teal-400 text-xs" title="Add time to task">+</button>
              </div>
            </div>

            <div class="flex flex-wrap gap-1">
              <div
                v-for="tag in task.tags"
                :key="tag.id"
                class="text-[8px] font-mono bg-zinc-800 border border-zinc-700 text-zinc-400 px-1 rounded flex items-center gap-1 group/tag"
              >
                <span class="text-teal-500/50">#</span>{{ tag.name || tag.tagName }}
                <button @click="removeTag(task.taskId, tag.id)" class="text-zinc-600 hover:text-red-400 ml-1 md:opacity-0 md:group-hover/tag:opacity-100 transition">×</button>
              </div>
              <button @click="addTag(task.taskId)" class="text-[8px] font-mono text-zinc-600 hover:text-teal-400 border border-dashed border-zinc-700 px-1.5 rounded md:opacity-0 md:group-hover/task:opacity-100 transition">
                + tag
              </button>
            </div>

            <div class="flex flex-col mt-1 pl-2 border-l border-zinc-800/50 space-y-0.5">
              <div
                v-for="entry in task.entries"
                :key="entry.id"
                class="flex justify-between items-center group/entry hover:bg-zinc-800/30 px-1 rounded transition"
              >
                <div class="flex items-center gap-2">
                  <span class="text-[8px] text-zinc-600">>></span>
                  <span class="text-[10px] font-mono text-zinc-400">{{ entry.formattedTime }}</span>
                </div>
                <button @click="deleteEntry(entry.id)" class="text-zinc-600 hover:text-red-500 text-[10px] md:opacity-0 md:group-hover/entry:opacity-100 transition">×</button>
              </div>
            </div>
          </div>
        </div>
      </div>
    </div>
  </div>
</template>

<style scoped>
.custom-scrollbar::-webkit-scrollbar { width: 3px; }
.custom-scrollbar::-webkit-scrollbar-thumb { background: #14b8a6; }
</style>