<script setup>
import { ref, computed, watch, onMounted, onUnmounted } from 'vue'
import { useRouter } from 'vue-router'
import { request } from '@/api'
import { widgetRegistry } from '@/config/widgets'
import { useSignalR } from '@/composables/useSignalR'
import { useOfflineSync } from '@/composables/useOfflineSync'

// --- LAYOUT COMPONENTS ---
import TheHeader from '@/components/dashboard/TheHeader.vue'
import TheSidebar from '@/components/dashboard/TheSidebar.vue'
import TimeStatusWidget from '@/components/dashboard/TimeStatusWidget.vue'
import NetworkWidget from '@/components/dashboard/NetworkWidget.vue'
import FloatingWindow from '@/components/common/FloatingWindow.vue'

// --- WIDGETS ---
import NotesWidget from '@/components/Notes/NotesWidget.vue'
import ServiceCard from '@/components/References/ServiceCard.vue'
import AlarmOverlay from '@/components/Wigets/Reminder/AlarmOverlay.vue'

// --- MODALS ---
import DashboardManagerModal from '@/components/common/DashboardManagerModal.vue'
import SettingsModal from '@/components/common/SettingsModal.vue'
import MenuEditorModal from '@/components/common/MenuEditorModal.vue'

const props = defineProps(['dashboardId'])
const router = useRouter()

const { start, stop, on, off, isConnected } = useSignalR()
const {
  isOffline,
  pendingCount,
  isFlushing,
  flushOutbox,
  saveCache,
  loadCache
} = useOfflineSync()

// ==========================================
// STATE
// ==========================================
const myDashboards = ref([])
const dashboardData = ref({
  id: 0,
  title: 'LOADING...',
  isPublic: false,
  categories: [],
  schedule: {},
  notes: [],
  manualEvents: [],
  calendars: [],
  activeIntegrations: [],
  urgency: null,
  widgetLayout: null,
  headerLayout: null,
  myRole: 'Viewer',
  teamMembers: []
})

const isLoading = ref(true)
const hasLoadedOnce = ref(false)
const isDashManagerOpen = ref(false)
const isSettingsOpen = ref(false)
const isMenuEditorOpen = ref(false)
const searchQuery = ref('')

const floatingWidgets = ref(new Set())
const getInitialX = () => (typeof window !== 'undefined') ? Math.max(8, window.innerWidth / 2 - 160) : 100

const notesWidgetRef = ref(null)
const isAuthenticated = !!localStorage.getItem('jwt_token')
const isLocalUser = ref(false)
const telegramError = ref(false)
const activeAlarm = ref(null)

// ==========================================
// ROLES & COMPUTED
// ==========================================
const canEditSettings = computed(() => dashboardData.value.myRole === 'Owner')
const canEditContent = computed(() => ['Owner', 'Editor'].includes(dashboardData.value.myRole))

const filteredCategories = computed(() => {
  if (!searchQuery.value) return dashboardData.value.categories || []
  const query = searchQuery.value.toLowerCase()
  return dashboardData.value.categories.map(cat => {
    if (cat.title.toLowerCase().includes(query)) return cat
    const items = cat.items.filter(item =>
      item.name.toLowerCase().includes(query) ||
      (item.description && item.description.toLowerCase().includes(query)) ||
      (item.desc && item.desc.toLowerCase().includes(query))
    )
    return { ...cat, items }
  }).filter(c => c.items.length > 0)
})

// ==========================================
// ACTIONS & SMART UPDATES
// ==========================================
const handleRefreshLayout = async () => {
  console.log('[Dashboard] Layout updated remotely')
  await loadData(true)
}

const handleRefreshContent = async () => {
  console.log('[Dashboard] Content structure updated')
  await loadData(true)
}

const handleReconnectSync = async () => {
  console.log('[Dashboard] Reconnect background refresh')
  await loadData(true)
  loadDashboardList()
}

const handleRefreshNotes = async () => {
  try {
    const notes = await request(`/content/${dashboardData.value.id}/notes`, { skipAuthRedirect: true })
    dashboardData.value.notes = notes
    saveCache(`dash_${dashboardData.value.id}`, dashboardData.value)
  } catch (e) {
    console.error(e)
  }
}

const handleAlarm = (data) => {
  if (!data || !data.message) return
  const isScreenEnabled = localStorage.getItem('reminders_overlay') !== 'false'
  if (isScreenEnabled) {
    activeAlarm.value = data
  }

  try {
    const ctx = new (window.AudioContext || window.webkitAudioContext)()
    const osc = ctx.createOscillator()
    const gain = ctx.createGain()
    osc.connect(gain)
    gain.connect(ctx.destination)
    osc.type = 'square'
    osc.frequency.setValueAtTime(880, ctx.currentTime)
    gain.gain.setValueAtTime(0.1, ctx.currentTime)
    osc.start()
    osc.stop(ctx.currentTime + 0.5)
  } catch {}
}

const loadData = async (silent = false) => {
  const id = props.dashboardId || 1
  if (!silent && !hasLoadedOnce.value) {
    isLoading.value = true
  }

  try {
    const data = await request(`/dashboards/${id}`)
    data.manualEvents = data.manualEvents || []
    data.calendars = data.calendars || []
    data.teamMembers = data.teamMembers || []

    dashboardData.value = data
    hasLoadedOnce.value = true
    saveCache(`dash_${id}`, data)

    // Безопасно: start(id) не переподключается, если уже подключен к этому id
    await start(id)

    try {
      const who = await request('/whoami', { skipAuthRedirect: true })
      isLocalUser.value = who.isLocal
      saveCache('whoami', who)
    } catch {}
  } catch (e) {
    if (e.message === 'Unauthorized') return

    // Автономный фолбек на локальный кэш при обрыве связи
    if (e.isNetworkError) {
      if (!hasLoadedOnce.value) {
        const cached = loadCache(`dash_${id}`)
        if (cached) {
          dashboardData.value = cached
          hasLoadedOnce.value = true
          const cachedWho = loadCache('whoami')
          if (cachedWho) isLocalUser.value = cachedWho.isLocal
        }
      }
      await start(id)
    } else if (e.message.includes('404')) {
      alert('Dashboard not found')
    }
  } finally {
    isLoading.value = false
  }
}

const toggleFloating = (id) => {
  if (floatingWidgets.value.has(id)) floatingWidgets.value.delete(id)
  else floatingWidgets.value.add(id)
}

const handleGlobalKeydown = (e) => {
  if (!e.altKey) return
  const widgetId = Object.keys(widgetRegistry).find(id => widgetRegistry[id].shortcut === e.code)
  if (widgetId) {
    e.preventDefault()
    let isAllowed = false
    if (!dashboardData.value.headerLayout) {
      if (['calculator', 'telegram', 'userstatus'].includes(widgetId)) isAllowed = true
    } else {
      try {
        const layout = JSON.parse(dashboardData.value.headerLayout)
        const conf = layout.find(w => w.id === widgetId)
        if (conf && conf.enabled) isAllowed = true
      } catch {}
    }
    if (isAllowed) toggleFloating(widgetId)
  }
}

const logout = () => {
  localStorage.removeItem('jwt_token')
  router.push('/login')
}

const handleWidgetRefresh = () => loadData(true)

const loadDashboardList = async () => {
  if (!isAuthenticated) return
  try {
    const list = await request('/dashboards/list', { skipAuthRedirect: true })
    myDashboards.value = list
    saveCache('dash_list', list)
  } catch {
    const cachedList = loadCache('dash_list')
    if (cachedList) myDashboards.value = cachedList
  }
}

const handlePreview = (url) => {
  if (notesWidgetRef.value) {
    notesWidgetRef.value.openPreview(url)
  }
}

const handleAlarmDismiss = () => {
  activeAlarm.value = null
}

// ==========================================
// LIFECYCLE
// ==========================================
watch(() => props.dashboardId, (newId, oldId) => {
  if (newId !== oldId) {
    hasLoadedOnce.value = false
  }
  loadData(false)
}, { immediate: true })

onMounted(() => {
  loadDashboardList()
  window.addEventListener('keydown', handleGlobalKeydown)

  on('layout', handleRefreshLayout)
  on('content', handleRefreshContent)
  on('notes', handleRefreshNotes)
  on('alarm', handleAlarm)
  on('reconnect_dashboard', handleReconnectSync)
})

onUnmounted(() => {
  window.removeEventListener('keydown', handleGlobalKeydown)

  off('layout', handleRefreshLayout)
  off('content', handleRefreshContent)
  off('notes', handleRefreshNotes)
  off('alarm', handleAlarm)
  off('reconnect_dashboard', handleReconnectSync)
  stop()
})
</script>

<template>
  <div class="min-h-screen p-3 sm:p-4 md:p-8 max-w-[1800px] mx-auto font-sans text-zinc-300">
    <!-- MODALS -->
    <DashboardManagerModal
      :is-open="isDashManagerOpen"
      :current-id="dashboardData.id"
      :dashboards="myDashboards"
      @close="isDashManagerOpen = false"
      @refresh="loadDashboardList"
    />
    <SettingsModal
      :is-open="isSettingsOpen"
      :dashboard-id="dashboardData.id"
      :config="dashboardData"
      @close="isSettingsOpen = false"
      @refresh="loadData(true)"
    />
    <MenuEditorModal
      :is-open="isMenuEditorOpen"
      :dashboard-id="dashboardData.id"
      :initial-categories="dashboardData.categories"
      @close="isMenuEditorOpen = false"
      @refresh="loadData(true)"
    />

    <!-- ALARM OVERLAY -->
    <Teleport to="body">
      <AlarmOverlay :is-open="!!activeAlarm" :message="activeAlarm?.message" @dismiss="handleAlarmDismiss" />
    </Teleport>

    <!-- FLOATING WIDGETS -->
    <FloatingWindow
      v-for="id in floatingWidgets"
      :key="id"
      :title="widgetRegistry[id].name"
      :width-class="id === 'dndcatalog' ? 'w-[440px]' : 'w-80'"
      :initial-x="getInitialX()"
      :initial-y="100"
      @close="floatingWidgets.delete(id)"
    >
      <component
        :is="widgetRegistry[id].comp"
        :dashboard-id="dashboardData.id"
        :allow-edit="canEditContent || (['dndsheet', 'dndcatalog'].includes(id) && dashboardData.isPublic)"
        @error-change="v => telegramError = v"
        @refresh="handleWidgetRefresh"
        :events-grouped="{}"
        :urgency-settings="dashboardData.urgency"
        :manual-events="dashboardData.manualEvents"
        :calendars="dashboardData.calendars"
        :team-members="dashboardData.teamMembers"
      />
    </FloatingWindow>

    <!-- HEADER -->
    <TheHeader
      :title="dashboardData.title"
      :is-public="dashboardData.isPublic"
      :floating-widgets="floatingWidgets"
      :header-layout="dashboardData.headerLayout"
      :show-settings="canEditSettings"
      :socket-connected="isConnected"
      :is-offline="isOffline"
      :pending-count="pendingCount"
      :is-flushing="isFlushing"
      @open-nav="isDashManagerOpen = true"
      @open-links="isMenuEditorOpen = true"
      @open-settings="isSettingsOpen = true"
      @toggle-floating="toggleFloating"
      @force-sync="flushOutbox"
      @logout="logout"
    />

    <!-- MAIN GRID -->
    <div v-if="isLoading && !hasLoadedOnce" class="text-center mt-20 text-emerald-500 font-mono animate-pulse">
      INITIALIZING NEURAL LINK...
    </div>

    <div v-else class="grid grid-cols-1 lg:grid-cols-4 gap-6 min-h-[calc(100vh-140px)]">
      <!-- LEFT COLUMN -->
      <main class="lg:col-span-3 flex flex-col gap-6 h-full overflow-hidden">
        <div class="grid grid-cols-1 md:grid-cols-5 gap-6 flex-shrink-0 min-h-[140px]">
          <TimeStatusWidget
            class="md:col-span-3"
            :dashboard-id="dashboardData.id"
            :schedule="dashboardData.schedule"
            :active-integrations="dashboardData.activeIntegrations"
          />
          <NetworkWidget class="md:col-span-2" />
        </div>

        <NotesWidget
          ref="notesWidgetRef"
          class="flex-1 shadow-2xl min-h-[600px] h-full"
          :dashboard-id="dashboardData.id"
          :initial-notes="dashboardData.notes"
          :allow-edit="canEditContent"
        >
          <template #links-content>
            <div class="overflow-y-auto h-full pr-2 custom-scrollbar pb-10">
              <div class="sticky top-0 z-10 bg-zinc-900/90 backdrop-blur pb-4 pt-2 mb-2 border-b border-zinc-800 flex gap-2">
                <div class="relative flex-1 flex items-center bg-zinc-950 border border-zinc-700 rounded-sm px-3 focus-within:border-emerald-500 transition">
                  <span class="text-emerald-500 font-mono mr-2">></span>
                  <input v-model="searchQuery" type="text" placeholder="FILTER_SERVICES..." class="w-full bg-transparent text-emerald-100 py-2 text-xs focus:outline-none font-mono uppercase placeholder:text-zinc-700">
                </div>
                <button v-if="canEditContent" @click="isMenuEditorOpen = true" class="bg-zinc-950 border border-zinc-700 rounded-sm px-3 text-zinc-500 hover:text-emerald-400 hover:border-emerald-500 transition">⚙</button>
              </div>

              <div v-for="(cat, idx) in filteredCategories" :key="idx" class="mb-8">
                <h2 class="text-xs font-bold text-zinc-500 mb-3 font-mono uppercase tracking-widest border-l-2 border-emerald-500/50 pl-3">{{ cat.title }}</h2>
                <div class="grid grid-cols-1 md:grid-cols-2 xl:grid-cols-3 gap-3">
                  <ServiceCard v-for="item in cat.items" :key="item.name" :item="item" :is-local-user="isLocalUser" @open-preview="handlePreview" />
                </div>
              </div>
            </div>
          </template>
        </NotesWidget>
      </main>

      <!-- RIGHT SIDEBAR -->
      <TheSidebar
        :dashboard-id="dashboardData.id"
        :widget-layout="dashboardData.widgetLayout"
        :active-integrations="dashboardData.activeIntegrations"
        :urgency="dashboardData.urgency"
        :manual-events="dashboardData.manualEvents"
        :calendars="dashboardData.calendars"
        :team-members="dashboardData.teamMembers"
        @refresh="handleWidgetRefresh"
        @error-change="v => telegramError = v"
      />
    </div>
  </div>
</template>

<style scoped>
.custom-scrollbar::-webkit-scrollbar { width: 4px; background: transparent; }
.custom-scrollbar::-webkit-scrollbar-thumb { background: #3f3f46; border-radius: 2px; }
.custom-scrollbar::-webkit-scrollbar-thumb:hover { background: #10b981; }
</style>