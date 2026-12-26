<script setup>
import { ref, computed, onMounted, onUnmounted } from 'vue'
import { request } from '@/api'
import { useSignalR } from '@/composables/useSignalR'
import { useOfflineSync } from '@/composables/useOfflineSync'
import RedmineHoursSettingsModal from './RedmineHoursSettingsModal.vue'

const props = defineProps({ dashboardId: Number })

const { on, off } = useSignalR()
const { saveCache, loadCache } = useOfflineSync()

const state = ref({
  isConfigured: false,
  baseUrl: '',
  issues: [],
  widgetPrefs: {
    hoursDefaultZones: ['Green'],
    hoursDefaultShowParents: false,
    hoursOverrunByMeOnly: false
  }
})
const loading = ref(true)
const activeZones = ref(new Set(['Green'])) // По умолчанию только зелёная зона
const showParents = ref(false)
const prefsInitialized = ref(false)
const isSettingsOpen = ref(false)

const applyDefaults = (prefs) => {
  if (!prefs) return
  const zones = prefs.hoursDefaultZones && prefs.hoursDefaultZones.length ? prefs.hoursDefaultZones : ['Green']
  activeZones.value = new Set(zones)
  showParents.value = prefs.hoursDefaultShowParents ?? false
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

const toggleZone = (z) => {
  const next = new Set(activeZones.value)
  if (next.has(z)) {
    if (next.size === 1) return
    next.delete(z)
  } else {
    next.add(z)
  }
  activeZones.value = next
}

const overrunByMeOnly = computed(() => !!state.value.widgetPrefs?.hoursOverrunByMeOnly)

const filteredIssues = computed(() => {
  return (state.value.issues || []).filter(i => {
    if (!showParents.value && i.hasChildren && i.isAssignedToMe) return false
    if (!activeZones.value.has(i.zone)) return false
    return true
  })
})

const getEffectiveSpent = (issue) =>
  overrunByMeOnly.value ? (issue.spentHoursMe || 0) : (issue.spentHoursTotal || 0)

const getEffectiveRemaining = (issue) => {
  if (issue.estimatedHours === null || issue.estimatedHours === undefined) return null
  return Math.round((issue.estimatedHours - getEffectiveSpent(issue)) * 100) / 100
}

const getProgressPercent = (issue) => {
  if (issue.estimatedHours === null || issue.estimatedHours === undefined) return 0
  const spent = getEffectiveSpent(issue)
  if (issue.estimatedHours <= 0) return spent > 0 ? 100 : 0
  return Math.min(100, Math.round((spent / issue.estimatedHours) * 100))
}

const formatHours = (h) => `${Number(h || 0).toFixed(2).replace(/\.00$/, '')}ч`
const formatLocalMinutes = (mins) => {
  const h = Math.floor((mins || 0) / 60)
  const m = (mins || 0) % 60
  return `${String(h).padStart(2, '0')}:${String(m).padStart(2, '0')}`
}
const issueUrl = (id) => `${(state.value.baseUrl || '').replace(/\/$/, '')}/issues/${id}`

onMounted(() => {
  fetchState()
  on('redmine', fetchState)
  on('timetracking', fetchState)
})
onUnmounted(() => {
  off('redmine', fetchState)
  off('timetracking', fetchState)
})
</script>

<template>
  <div class="space-y-3 relative group/widget font-mono">
    <RedmineHoursSettingsModal
      :is-open="isSettingsOpen"
      :dashboard-id="dashboardId"
      :widget-prefs="state.widgetPrefs"
      @close="isSettingsOpen = false"
      @refresh="fetchState"
      @prefs-saved="onPrefsSaved"
    />

    <!-- Header -->
    <div class="flex items-center justify-between text-[10px] font-bold text-cyan-400 uppercase tracking-widest border-b border-cyan-500/20 pb-1">
      <span class="flex items-center gap-1.5">
        <span>⏳</span> REDMINE_HOURS
        <span v-if="overrunByMeOnly" class="text-[8px] px-1 rounded border border-cyan-500/40 bg-cyan-950/40 text-cyan-300" title="Перерасход считается только по вашим списаниям">
          ME
        </span>
      </span>
      <div class="flex items-center gap-1">
        <button @click="toggleZone('Green')" class="text-[9px] border px-1 rounded transition"
          :class="activeZones.has('Green') ? 'border-emerald-500/60 text-emerald-300 bg-emerald-950/30' : 'border-zinc-800 text-zinc-600'" title="Зелёная зона">G</button>
        <button @click="toggleZone('Yellow')" class="text-[9px] border px-1 rounded transition"
          :class="activeZones.has('Yellow') ? 'border-amber-500/60 text-amber-300 bg-amber-950/30' : 'border-zinc-800 text-zinc-600'" title="Жёлтая зона">Y</button>
        <button @click="toggleZone('Gray')" class="text-[9px] border px-1 rounded transition"
          :class="activeZones.has('Gray') ? 'border-zinc-500 text-zinc-300 bg-zinc-800' : 'border-zinc-800 text-zinc-600'" title="Серая зона">X</button>
        <button @click="showParents = !showParents"
          class="text-[9px] border px-1 rounded transition ml-0.5"
          :class="showParents ? 'border-cyan-500/50 text-cyan-300 bg-cyan-900/20' : 'border-zinc-800 text-zinc-600 hover:text-zinc-400'"
          title="Показывать родительские задачи">
          P
        </button>
        <button @click="isSettingsOpen = true" class="text-zinc-600 hover:text-cyan-400 md:opacity-0 md:group-hover/widget:opacity-100 transition ml-0.5" title="Настройки REDMINE_HOURS">
          ⚙
        </button>
      </div>
    </div>

    <div v-if="loading && !state.issues.length" class="text-zinc-600 text-[10px] italic animate-pulse">LOADING_BUDGET...</div>
    <div v-else-if="!state.isConfigured" class="text-zinc-600 text-[10px] italic text-center py-2">NOT_CONFIGURED</div>
    <div v-else-if="filteredIssues.length === 0" class="text-zinc-700 text-[10px] italic text-center py-2">NO_ISSUES</div>

    <div v-else class="space-y-2 max-h-96 overflow-y-auto custom-scrollbar pr-1">
      <div v-for="issue in filteredIssues" :key="issue.redmineIssueId"
        class="bg-zinc-900/40 border border-zinc-800 p-2 rounded space-y-1.5 hover:border-cyan-500/30 transition">
        <div class="flex justify-between items-start gap-2 text-[10px]">
          <div class="min-w-0">
            <a :href="issueUrl(issue.redmineIssueId)" target="_blank" class="font-bold text-cyan-400 hover:underline mr-1.5">
              #{{ issue.redmineIssueId }}
            </a>
            <span class="text-zinc-300">{{ issue.subject }}</span>
          </div>
          <span class="text-[8px] px-1 rounded border flex-shrink-0"
            :class="{
              'text-emerald-400 border-emerald-500/30': issue.zone === 'Green',
              'text-amber-400 border-amber-500/30': issue.zone === 'Yellow',
              'text-zinc-500 border-zinc-700': issue.zone === 'Gray'
            }">
            {{ issue.zone.toUpperCase() }}
          </span>
        </div>

        <!-- Progress bar -->
        <div v-if="issue.estimatedHours !== null" class="w-full h-1 bg-zinc-950 rounded overflow-hidden">
          <div class="h-full transition-all"
            :class="(getEffectiveRemaining(issue) ?? 0) < 0 ? 'bg-red-500' : 'bg-cyan-500'"
            :style="{ width: getProgressPercent(issue) + '%' }"></div>
        </div>

        <div class="grid grid-cols-2 gap-x-2 gap-y-1 text-[9px] pt-0.5">
          <div class="text-zinc-400">
            Оценка:
            <span v-if="issue.estimatedHours !== null" class="text-zinc-200 font-bold">{{ formatHours(issue.estimatedHours) }}</span>
            <span v-else class="text-zinc-600 italic">не указано</span>
          </div>
          <div class="text-right text-zinc-400">
            Я / Всего:
            <span class="font-bold" :class="overrunByMeOnly ? 'text-cyan-300 underline decoration-dotted' : 'text-cyan-300'">{{ formatHours(issue.spentHoursMe) }}</span>
            <span class="text-zinc-600"> / {{ formatHours(issue.spentHoursTotal) }}</span>
          </div>
          <div>
            <template v-if="issue.estimatedHours !== null">
              <span v-if="getEffectiveRemaining(issue) >= 0" class="text-emerald-400">
                Остаток: <b>{{ formatHours(getEffectiveRemaining(issue)) }}</b>
              </span>
              <span v-else class="text-red-400 font-bold">
                Перерасход: +{{ formatHours(Math.abs(getEffectiveRemaining(issue))) }}
              </span>
            </template>
            <span v-else class="text-zinc-600">Остаток: —</span>
          </div>
          <div class="text-right">
            <span class="text-teal-400 bg-teal-950/30 border border-teal-500/20 px-1 rounded">
              Трекер: {{ formatLocalMinutes(issue.internalTrackedMinutes) }}
            </span>
          </div>
        </div>
      </div>
    </div>
  </div>
</template>

<style scoped>
.custom-scrollbar::-webkit-scrollbar { width: 3px; }
.custom-scrollbar::-webkit-scrollbar-thumb { background: #22d3ee; }
</style>