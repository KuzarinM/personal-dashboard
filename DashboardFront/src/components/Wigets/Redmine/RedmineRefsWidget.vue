<script setup>
import { ref, onMounted, onUnmounted } from 'vue'
import { request } from '@/api'
import { useSignalR } from '@/composables/useSignalR'
import RedmineSettingsModal from './RedmineSettingsModal.vue'

const props = defineProps({
  dashboardId: Number,
  allowEdit: { type: Boolean, default: true }
})

const { on, off } = useSignalR()
const activeTab = ref('statuses') // 'statuses' | 'projects' | 'sources'
const state = ref({ isConfigured: false, statuses: [], projects: [], sources: [] })
const isSettingsOpen = ref(false)
const syncing = ref(false)

const fetchState = async () => {
  if (!props.dashboardId) return
  try {
    state.value = await request(`/redmine/${props.dashboardId}/state`, { skipAuthRedirect: true })
  } catch {}
}

const setZoneQuick = async (statusObj, zone) => {
  if (!props.allowEdit) return
  statusObj.zone = zone
  try {
    await request(`/redmine/${props.dashboardId}/status-zones`, {
      method: 'PUT',
      body: JSON.stringify({ statuses: state.value.statuses })
    })
  } catch (e) {
    alert(e.message)
    fetchState()
  }
}

const forceSync = async () => {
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

onMounted(() => {
  fetchState()
  on('redmine', fetchState)
})
onUnmounted(() => {
  off('redmine', fetchState)
})
</script>

<template>
  <div class="space-y-3 relative group/widget font-mono">
    <RedmineSettingsModal
      :is-open="isSettingsOpen"
      :dashboard-id="dashboardId"
      @close="isSettingsOpen = false"
      @refresh="fetchState"
    />

    <div class="flex items-center justify-between text-[10px] font-bold text-violet-400 uppercase tracking-widest border-b border-violet-500/20 pb-1">
      <span>🗂️ REDMINE_REFS</span>
      <div class="flex items-center gap-2">
        <button @click="forceSync" :disabled="syncing" class="text-zinc-500 hover:text-violet-300" title="Force Sync">
          <span :class="{ 'animate-spin inline-block': syncing }">⚡</span>
        </button>
        <button @click="isSettingsOpen = true" class="text-zinc-600 hover:text-violet-400 md:opacity-0 md:group-hover/widget:opacity-100 transition">⚙</button>
      </div>
    </div>

    <div v-if="!state.isConfigured" class="py-2 text-center">
      <button @click="isSettingsOpen = true" class="text-[10px] border border-dashed border-zinc-700 text-zinc-500 hover:text-violet-400 px-3 py-1 rounded">
        [+] CONFIGURE REDMINE
      </button>
    </div>

    <template v-else>
      <div class="flex border-b border-zinc-800 text-[9px]">
        <button @click="activeTab = 'statuses'" class="flex-1 py-1.5 transition"
          :class="activeTab === 'statuses' ? 'text-violet-300 border-b border-violet-500 font-bold' : 'text-zinc-500'">
          СТАТУСЫ ({{ state.statuses.length }})
        </button>
        <button @click="activeTab = 'projects'" class="flex-1 py-1.5 transition"
          :class="activeTab === 'projects' ? 'text-violet-300 border-b border-violet-500 font-bold' : 'text-zinc-500'">
          ПРОЕКТЫ ({{ state.projects.length }})
        </button>
        <button @click="activeTab = 'sources'" class="flex-1 py-1.5 transition"
          :class="activeTab === 'sources' ? 'text-violet-300 border-b border-violet-500 font-bold' : 'text-zinc-500'">
          ИСТОЧНИКИ ({{ state.sources.length }})
        </button>
      </div>

      <!-- STATUSES -->
      <div v-if="activeTab === 'statuses'" class="space-y-1 max-h-64 overflow-y-auto custom-scrollbar pr-1">
        <div v-for="st in state.statuses" :key="st.redmineStatusId"
          class="flex items-center justify-between gap-2 p-1.5 bg-zinc-900/40 border border-zinc-800 rounded text-[10px]">
          <span class="truncate text-zinc-300" :title="st.statusName">{{ st.statusName }}</span>
          <div class="flex gap-1 flex-shrink-0">
            <button @click="setZoneQuick(st, 'Green')" class="px-1.5 py-0.5 rounded border text-[8px]"
              :class="st.zone === 'Green' ? 'bg-emerald-500/30 border-emerald-500 text-emerald-300' : 'border-zinc-800 text-zinc-600'">G</button>
            <button @click="setZoneQuick(st, 'Yellow')" class="px-1.5 py-0.5 rounded border text-[8px]"
              :class="st.zone === 'Yellow' ? 'bg-amber-500/30 border-amber-500 text-amber-300' : 'border-zinc-800 text-zinc-600'">Y</button>
            <button @click="setZoneQuick(st, 'Gray')" class="px-1.5 py-0.5 rounded border text-[8px]"
              :class="st.zone === 'Gray' ? 'bg-zinc-700 border-zinc-500 text-zinc-200' : 'border-zinc-800 text-zinc-600'">X</button>
          </div>
        </div>
      </div>

      <!-- PROJECTS -->
      <div v-else-if="activeTab === 'projects'" class="space-y-1 max-h-64 overflow-y-auto custom-scrollbar pr-1">
        <div v-for="p in state.projects" :key="p.redmineProjectId"
          class="flex items-center justify-between p-1.5 bg-zinc-900/40 border border-zinc-800 rounded text-[10px]">
          <span class="text-zinc-200 truncate">{{ p.name }}</span>
          <span class="text-zinc-500 text-[9px] ml-2 flex-shrink-0">{{ p.identifier }}</span>
        </div>
      </div>

      <!-- SOURCES -->
      <div v-else class="space-y-1.5 max-h-64 overflow-y-auto custom-scrollbar pr-1">
        <div v-for="src in state.sources" :key="src.id"
          class="p-2 bg-zinc-900/40 border border-zinc-800 rounded text-[10px] space-y-0.5">
          <div class="flex justify-between items-center">
            <span class="font-bold" :class="src.isEnabled ? 'text-zinc-200' : 'text-zinc-600'">{{ src.name }}</span>
            <span class="text-[8px]" :class="src.lastError ? 'text-red-400' : 'text-emerald-400'">
              {{ src.lastError ? 'ERR' : (src.isEnabled ? 'ON' : 'OFF') }}
            </span>
          </div>
          <div class="text-[9px] text-zinc-500 truncate">{{ src.queryParams }}</div>
          <div v-if="src.lastError" class="text-[9px] text-red-400 break-words">{{ src.lastError }}</div>
        </div>
      </div>
    </template>
  </div>
</template>

<style scoped>
.custom-scrollbar::-webkit-scrollbar { width: 3px; }
.custom-scrollbar::-webkit-scrollbar-thumb { background: #a78bfa; }
</style>