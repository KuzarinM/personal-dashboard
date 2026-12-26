<script setup>
import { ref, computed, onMounted, onUnmounted } from 'vue'
import { request } from '@/api'
import { useSignalR } from '@/composables/useSignalR'
import { useOfflineSync } from '@/composables/useOfflineSync'
import RedmineTasksSettingsModal from './RedmineTasksSettingsModal.vue'

const props = defineProps({
  dashboardId: Number,
  allowEdit: { type: Boolean, default: true }
})

const { on, off } = useSignalR()
const { saveCache, loadCache } = useOfflineSync()

const state = ref({
  isConfigured: false,
  baseUrl: '',
  yellowStaleHours: 48,
  activeSession: null,
  issues: [],
  widgetPrefs: {
    tasksDefaultGreenOpen: true,
    tasksDefaultYellowOpen: false,
    tasksDefaultShowParents: false
  }
})
const loading = ref(true)
const syncing = ref(false)
const showParents = ref(false)
const showGreen = ref(true)
const showYellow = ref(false) // по умолчанию закрыта
const prefsInitialized = ref(false)
const isSettingsOpen = ref(false)
const nowTs = ref(Date.now())

const applyDefaults = (prefs) => {
  if (!prefs) return
  showGreen.value = prefs.tasksDefaultGreenOpen ?? true
  showYellow.value = prefs.tasksDefaultYellowOpen ?? false
  showParents.value = prefs.tasksDefaultShowParents ?? false
}

const fetchState = async () => {
  if (!props.dashboardId) return
  try {
    const data = await request(`/redmine/${props.dashboardId}/state`, { skipAuthRedirect: true })
    state.value = data
    if (!prefsInitialized.value && data.widgetPrefs) {
      applyDefaults(data.widgetPrefs)
      prefsInitialized.value = true
    }
    saveCache(`redmine_state_${props.dashboardId}`, data)
  } catch (e) {
    if (e.isNetworkError) {
      const cached = loadCache(`redmine_state_${props.dashboardId}`)
      if (cached) {
        state.value = cached
        if (!prefsInitialized.value && cached.widgetPrefs) {
          applyDefaults(cached.widgetPrefs)
          prefsInitialized.value = true
        }
      }
    }
  } finally {
    loading.value = false
  }
}

const onPrefsSaved = (newPrefs) => {
  state.value.widgetPrefs = newPrefs
  applyDefaults(newPrefs)
}

const forceSync = async () => {
  if (syncing.value) return
  syncing.value = true
  try {
    await request(`/redmine/${props.dashboardId}/sync`, { method: 'POST' })
    await fetchState()
  } catch (e) {
    alert(e.message)
  } finally {
    syncing.value = false
  }
}

const visibleIssues = computed(() => {
  return (state.value.issues || []).filter(i => {
    if (!showParents.value && i.hasChildren && i.isAssignedToMe) return false
    return true
  })
})

const greenIssues = computed(() => visibleIssues.value.filter(i => i.zone === 'Green'))
const yellowIssues = computed(() => visibleIssues.value.filter(i => i.zone === 'Yellow'))
const staleYellowCount = computed(() => yellowIssues.value.filter(i => i.isYellowStale).length)
const unreadYellowCount = computed(() => yellowIssues.value.filter(i => i.hasUnreadZoneChange).length)
const unreadCount = computed(() => visibleIssues.value.filter(i => i.hasUnreadZoneChange).length)

const activeTimerText = computed(() => {
  const s = state.value.activeSession
  if (!s || !s.redmineIssueId || !s.startedAtUtc) return ''
  const diffSec = Math.max(0, Math.floor((nowTs.value - new Date(s.startedAtUtc).getTime()) / 1000))
  const h = Math.floor(diffSec / 3600)
  const m = Math.floor((diffSec % 3600) / 60)
  const sec = diffSec % 60
  const pad = n => String(n).padStart(2, '0')
  return `${pad(h)}:${pad(m)}:${pad(sec)}`
})

const startTask = async (issue) => {
  if (!props.allowEdit) return
  try {
    await request(`/redmine/${props.dashboardId}/active/${issue.redmineIssueId}/start`, {
      method: 'POST',
      body: JSON.stringify({ tzOffsetMinutes: new Date().getTimezoneOffset() })
    })
    if (issue.hasUnreadZoneChange) {
      await ackIssue(issue.redmineIssueId)
    } else {
      await fetchState()
    }
  } catch (e) {
    alert(e.message)
  }
}

const stopTask = async () => {
  if (!props.allowEdit) return
  try {
    await request(`/redmine/${props.dashboardId}/active/stop`, {
      method: 'POST',
      body: JSON.stringify({ tzOffsetMinutes: new Date().getTimezoneOffset() })
    })
    await fetchState()
  } catch (e) {
    alert(e.message)
  }
}

const ackIssue = async (issueId) => {
  try {
    await request(`/redmine/${props.dashboardId}/issues/${issueId}/ack`, { method: 'POST' })
    await fetchState()
  } catch {}
}

const ackAll = async () => {
  try {
    await request(`/redmine/${props.dashboardId}/issues/ack-all`, { method: 'POST' })
    await fetchState()
  } catch {}
}

const issueUrl = (id) => `${(state.value.baseUrl || '').replace(/\/$/, '')}/issues/${id}`

const formatHoursInZone = (hours) => {
  if (hours < 24) return `${Math.round(hours)}ч`
  const d = Math.floor(hours / 24)
  const h = Math.round(hours % 24)
  return `${d}д ${h}ч`
}

let timerInt
onMounted(() => {
  fetchState()
  on('redmine', fetchState)
  timerInt = setInterval(() => { nowTs.value = Date.now() }, 1000)
})
onUnmounted(() => {
  off('redmine', fetchState)
  clearInterval(timerInt)
})
</script>

<template>
  <div class="space-y-3 relative group/widget font-mono">
    <RedmineTasksSettingsModal
      :is-open="isSettingsOpen"
      :dashboard-id="dashboardId"
      :widget-prefs="state.widgetPrefs"
      @close="isSettingsOpen = false"
      @refresh="fetchState"
      @prefs-saved="onPrefsSaved"
    />

    <!-- Header -->
    <div class="flex items-center justify-between text-[10px] font-bold text-rose-400 uppercase tracking-widest border-b border-rose-500/20 pb-1">
      <span class="flex items-center gap-1.5">
        <span>🐞</span> REDMINE_TASKS
        <span v-if="unreadCount > 0" @click="ackAll" title="Сбросить все пометки изменений"
          class="cursor-pointer bg-amber-500/20 text-amber-300 border border-amber-500/40 px-1 rounded text-[9px] hover:bg-amber-500 hover:text-black transition">
          {{ unreadCount }} NEW
        </span>
      </span>
      <div class="flex items-center gap-1.5">
        <button @click="showParents = !showParents"
          class="text-[9px] border px-1 rounded transition"
          :class="showParents ? 'border-rose-500/50 text-rose-300 bg-rose-900/20' : 'border-zinc-800 text-zinc-600 hover:text-zinc-400'"
          title="Показывать родительские задачи">
          PARENTS
        </button>
        <button @click="forceSync" :disabled="syncing" class="text-zinc-500 hover:text-rose-300 transition" title="Принудительная синхронизация">
          <span :class="{ 'animate-spin inline-block': syncing }">⚡</span>
        </button>
        <button @click="isSettingsOpen = true" class="text-zinc-600 hover:text-rose-400 md:opacity-0 md:group-hover/widget:opacity-100 transition" title="Настройки REDMINE_TASKS">
          ⚙
        </button>
      </div>
    </div>

    <div v-if="loading && !state.issues.length" class="text-zinc-600 text-[10px] italic animate-pulse">SYNCING_REDMINE...</div>

    <div v-else-if="!state.isConfigured" class="py-2 text-center">
      <button @click="isSettingsOpen = true" class="text-[10px] border border-dashed border-zinc-700 text-zinc-500 hover:text-rose-400 hover:border-rose-500 px-3 py-1 rounded transition">
        [+] CONFIGURE REDMINE
      </button>
    </div>

    <template v-else>
      <!-- ACTIVE TASK BAR -->
      <div v-if="state.activeSession?.redmineIssueId"
        class="bg-emerald-950/30 border border-emerald-500/50 p-2 rounded flex items-center justify-between gap-2 shadow-[0_0_12px_rgba(16,185,129,0.15)]">
        <div class="min-w-0 flex-1">
          <div class="flex items-center gap-2 text-[10px]">
            <span class="w-2 h-2 bg-emerald-500 rounded-full animate-pulse flex-shrink-0"></span>
            <a :href="issueUrl(state.activeSession.redmineIssueId)" target="_blank" class="text-emerald-400 font-bold hover:underline">
              #{{ state.activeSession.redmineIssueId }}
            </a>
            <span class="text-emerald-200 font-bold tabular-nums">{{ activeTimerText }}</span>
          </div>
          <div class="text-[10px] text-zinc-300 truncate mt-0.5">{{ state.activeSession.issueSubject }}</div>
        </div>
        <button v-if="allowEdit" @click="stopTask"
          class="px-2 py-1 text-[9px] bg-red-900/30 border border-red-500/40 text-red-400 hover:bg-red-500 hover:text-black rounded transition font-bold flex-shrink-0">
          STOP
        </button>
      </div>
      <div v-else-if="state.activeSession?.pausedByBreakIssueId"
        class="bg-blue-950/20 border border-blue-500/30 px-2 py-1.5 rounded text-[10px] text-blue-300 flex justify-between">
        <span>⏸ ON BREAK (#{{ state.activeSession.pausedByBreakIssueId }})</span>
      </div>

      <!-- GREEN ZONE -->
      <div class="space-y-1.5">
        <button @click="showGreen = !showGreen" class="w-full flex justify-between items-center text-[9px] text-emerald-500 font-bold uppercase">
          <span>🟢 GREEN ZONE ({{ greenIssues.length }})</span>
          <span class="text-zinc-600">{{ showGreen ? '▲' : '▼' }}</span>
        </button>

        <template v-if="showGreen">
          <div v-if="greenIssues.length === 0" class="text-zinc-700 text-[10px] italic pl-2 border-l border-zinc-800">NO_GREEN_TASKS</div>
          <div v-else class="space-y-1.5 max-h-64 overflow-y-auto custom-scrollbar pr-1">
            <div
              v-for="issue in greenIssues"
              :key="issue.redmineIssueId"
              class="p-2 rounded border transition flex items-start justify-between gap-2 group/item"
              :class="[
                state.activeSession?.redmineIssueId === issue.redmineIssueId
                  ? 'bg-emerald-950/20 border-emerald-500/60'
                  : issue.hasUnreadZoneChange
                    ? 'bg-zinc-900/80 border-amber-500/50'
                    : 'bg-zinc-900/40 border-zinc-800 hover:border-emerald-500/40'
              ]"
            >
              <div class="min-w-0 flex-1">
                <div class="flex items-center gap-1.5 flex-wrap text-[10px]">
                  <a :href="issueUrl(issue.redmineIssueId)" target="_blank" class="font-bold text-emerald-400 hover:underline">
                    #{{ issue.redmineIssueId }}
                  </a>
                  <span class="text-[9px] text-zinc-500 truncate max-w-[110px]">{{ issue.projectName }}</span>
                  <span v-if="issue.hasChildren" class="text-[8px] bg-zinc-800 text-zinc-400 px-1 rounded">PARENT</span>
                  <button v-if="issue.hasUnreadZoneChange" @click="ackIssue(issue.redmineIssueId)"
                    class="text-[8px] bg-amber-500 text-black px-1 rounded font-bold" title="Отметить просмотренным">
                    ZONE!
                  </button>
                </div>
                <div class="text-xs text-zinc-200 leading-snug mt-0.5 line-clamp-2">{{ issue.subject }}</div>
                <div class="text-[9px] text-zinc-500 mt-1">{{ issue.statusName }}</div>
              </div>

              <button
                v-if="allowEdit && state.activeSession?.redmineIssueId !== issue.redmineIssueId"
                @click="startTask(issue)"
                class="px-2 py-1 text-[10px] bg-emerald-900/20 border border-emerald-500/30 text-emerald-400 hover:bg-emerald-500 hover:text-black rounded transition flex-shrink-0"
                title="Взять в работу"
              >
                ▶
              </button>
            </div>
          </div>
        </template>
      </div>

      <!-- YELLOW ZONE -->
      <div class="space-y-1.5 pt-1 border-t border-zinc-900">
        <button @click="showYellow = !showYellow" class="w-full flex justify-between items-center text-[9px] text-amber-500 font-bold uppercase">
          <span class="flex items-center gap-1.5">
            <span>🟡 YELLOW ZONE ({{ yellowIssues.length }})</span>
            <span v-if="staleYellowCount > 0" class="text-[8px] bg-red-900/40 border border-red-500/50 text-red-300 px-1 rounded">
              ⚠ {{ staleYellowCount }}
            </span>
            <span v-if="unreadYellowCount > 0" class="text-[8px] bg-amber-500/20 border border-amber-500/40 text-amber-300 px-1 rounded">
              {{ unreadYellowCount }} NEW
            </span>
          </span>
          <span class="text-zinc-600">{{ showYellow ? '▲' : '▼' }}</span>
        </button>

        <template v-if="showYellow">
          <div v-if="yellowIssues.length === 0" class="text-zinc-700 text-[10px] italic pl-2 border-l border-zinc-800">EMPTY</div>
          <div v-else class="space-y-1.5 max-h-52 overflow-y-auto custom-scrollbar pr-1">
            <div
              v-for="issue in yellowIssues"
              :key="issue.redmineIssueId"
              class="p-2 rounded border transition flex flex-col gap-0.5"
              :class="issue.isYellowStale
                ? 'bg-red-950/20 border-red-500/60 shadow-[0_0_8px_rgba(239,68,68,0.2)]'
                : 'bg-zinc-900/30 border-zinc-800 hover:border-amber-500/30'"
            >
              <div class="flex items-center justify-between gap-1 text-[10px]">
                <div class="flex items-center gap-1.5 min-w-0">
                  <a :href="issueUrl(issue.redmineIssueId)" target="_blank" class="font-bold text-amber-400 hover:underline">
                    #{{ issue.redmineIssueId }}
                  </a>
                  <span class="text-[9px] text-zinc-500 truncate">{{ issue.projectName }}</span>
                  <button v-if="issue.hasUnreadZoneChange" @click="ackIssue(issue.redmineIssueId)"
                    class="text-[8px] bg-amber-500 text-black px-1 rounded font-bold">
                    ZONE!
                  </button>
                </div>
                <span class="text-[9px] flex-shrink-0" :class="issue.isYellowStale ? 'text-red-400 font-bold animate-pulse' : 'text-zinc-500'">
                  ⏳ {{ formatHoursInZone(issue.hoursInZone) }}
                </span>
              </div>
              <div class="text-xs text-zinc-300 line-clamp-2">{{ issue.subject }}</div>
              <div class="flex justify-between text-[9px] text-zinc-500 mt-0.5">
                <span>{{ issue.statusName }}</span>
                <span v-if="issue.assignedToName">{{ issue.assignedToName }}</span>
              </div>
            </div>
          </div>
        </template>
      </div>
    </template>
  </div>
</template>

<style scoped>
.custom-scrollbar::-webkit-scrollbar { width: 3px; }
.custom-scrollbar::-webkit-scrollbar-thumb { background: #fb7185; }
</style>