<script setup>
import { ref, watch, computed } from 'vue'
import { request } from '@/api'

const props = defineProps({
  isOpen: Boolean,
  dashboardId: Number,
  extraTabId: { type: String, default: '' },
  extraTabLabel: { type: String, default: '' },
  initialTab: { type: String, default: '' }
})
const emit = defineEmits(['close', 'refresh'])

const activeTab = ref('connection')
const isLoading = ref(false)
const isSaving = ref(false)
const isSyncingDicts = ref(false)
const statusMsg = ref('')

const form = ref({
  baseUrl: '',
  apiToken: '',
  hasToken: false,
  pollIntervalSec: 60,
  yellowStaleHours: 48,
  currentRedmineUserId: null,
  currentRedmineUsername: null,
  lastDictionarySyncUtc: null
})

const sources = ref([])
const builderOpenIdx = ref(null)
const builder = ref({
  projectIdentifier: '',
  assignedTo: 'me',
  statusMode: 'open',
  excludeSubtasks: false,
  extraParams: ''
})

const statuses = ref([])
const projects = ref([])

const zoneOptions = [
  { val: 'Green', label: 'GREEN (В работу)', cls: 'bg-emerald-900/40 border-emerald-500 text-emerald-400' },
  { val: 'Yellow', label: 'YELLOW (Ожидание/Ревью)', cls: 'bg-amber-900/40 border-amber-500 text-amber-400' },
  { val: 'Gray', label: 'GRAY (Игнор)', cls: 'bg-zinc-800 border-zinc-600 text-zinc-400' }
]

watch(() => props.isOpen, (val) => {
  if (val) {
    statusMsg.value = ''
    builderOpenIdx.value = null
    activeTab.value = props.initialTab || (props.extraTabId || 'connection')
    loadSettings()
  }
})

const loadSettings = async () => {
  isLoading.value = true
  try {
    const data = await request(`/redmine/${props.dashboardId}/settings`)
    form.value = {
      baseUrl: data.baseUrl || '',
      apiToken: '',
      hasToken: !!data.hasToken,
      pollIntervalSec: data.pollIntervalSec || 60,
      yellowStaleHours: data.yellowStaleHours || 48,
      currentRedmineUserId: data.currentRedmineUserId,
      currentRedmineUsername: data.currentRedmineUsername,
      lastDictionarySyncUtc: data.lastDictionarySyncUtc
    }
    sources.value = (data.sources || []).map(s => ({ ...s }))
    statuses.value = (data.statuses || []).map(s => ({ ...s }))
    projects.value = data.projects || []
  } catch (e) {
    statusMsg.value = `ERROR: ${e.message}`
  } finally {
    isLoading.value = false
  }
}

const saveConnection = async () => {
  isSaving.value = true
  statusMsg.value = ''
  try {
    await request(`/redmine/${props.dashboardId}/settings`, {
      method: 'PUT',
      body: JSON.stringify({
        baseUrl: form.value.baseUrl,
        apiToken: form.value.apiToken || null,
        pollIntervalSec: Number(form.value.pollIntervalSec) || 60,
        yellowStaleHours: Number(form.value.yellowStaleHours) || 48,
        timezoneOffsetMin: new Date().getTimezoneOffset()
      })
    })
    form.value.apiToken = ''
    await loadSettings()
    statusMsg.value = 'CONNECTION SAVED'
    emit('refresh')
  } catch (e) {
    statusMsg.value = `ERROR: ${e.message}`
  } finally {
    isSaving.value = false
  }
}

const syncDictionaries = async () => {
  isSyncingDicts.value = true
  statusMsg.value = ''
  try {
    const res = await request(`/redmine/${props.dashboardId}/sync-dictionaries`, { method: 'POST' })
    await loadSettings()
    statusMsg.value = `SYNCED: ${res.username} (#${res.userId}) | Statuses: ${res.statuses}, Projects: ${res.projects}`
    emit('refresh')
  } catch (e) {
    statusMsg.value = `ERROR: ${e.message}`
  } finally {
    isSyncingDicts.value = false
  }
}

const addSource = () => {
  sources.value.push({
    id: null,
    name: 'Мои задачи',
    queryParams: 'assigned_to_id=me&status_id=open',
    projectIdentifier: '',
    isEnabled: true
  })
}

const removeSource = (idx) => {
  sources.value.splice(idx, 1)
  if (builderOpenIdx.value === idx) builderOpenIdx.value = null
}

const openBuilder = (idx) => {
  if (builderOpenIdx.value === idx) {
    builderOpenIdx.value = null
    return
  }
  const src = sources.value[idx]
  const params = new URLSearchParams((src.queryParams || '').replace(/^\?/, ''))
  builder.value = {
    projectIdentifier: src.projectIdentifier || params.get('project_id') || '',
    assignedTo: params.get('assigned_to_id') === 'me' ? 'me' : 'any',
    statusMode: params.get('status_id') || 'open',
    excludeSubtasks: params.get('child_id') === '!*',
    extraParams: ''
  }
  builderOpenIdx.value = idx
}

const applyBuilderToSource = (idx) => {
  const src = sources.value[idx]
  const parts = []
  if (builder.value.assignedTo === 'me') parts.push('assigned_to_id=me')
  if (builder.value.statusMode && builder.value.statusMode !== '*') {
    parts.push(`status_id=${encodeURIComponent(builder.value.statusMode)}`)
  } else if (builder.value.statusMode === '*') {
    parts.push('status_id=*')
  }
  if (builder.value.excludeSubtasks) parts.push('child_id=!*')
  if (builder.value.extraParams.trim()) {
    parts.push(builder.value.extraParams.trim().replace(/^&+/, ''))
  }
  src.projectIdentifier = builder.value.projectIdentifier || ''
  src.queryParams = parts.join('&')
  builderOpenIdx.value = null
}

const saveSources = async () => {
  isSaving.value = true
  statusMsg.value = ''
  try {
    await request(`/redmine/${props.dashboardId}/sources`, {
      method: 'PUT',
      body: JSON.stringify({ sources: sources.value })
    })
    await loadSettings()
    statusMsg.value = 'SOURCES SAVED'
    emit('refresh')
  } catch (e) {
    statusMsg.value = `ERROR: ${e.message}`
  } finally {
    isSaving.value = false
  }
}

const saveZones = async () => {
  isSaving.value = true
  statusMsg.value = ''
  try {
    await request(`/redmine/${props.dashboardId}/status-zones`, {
      method: 'PUT',
      body: JSON.stringify({ statuses: statuses.value })
    })
    statusMsg.value = 'ZONES UPDATED'
    emit('refresh')
  } catch (e) {
    statusMsg.value = `ERROR: ${e.message}`
  } finally {
    isSaving.value = false
  }
}

const unmappedCount = computed(() => statuses.value.filter(s => !s.isClosed && s.zone === 'Gray').length)
</script>

<template>
  <div v-if="isOpen" class="fixed inset-0 z-50 flex items-center justify-center p-4">
    <div class="absolute inset-0 bg-black/90 backdrop-blur-sm" @click="$emit('close')"></div>
    <div class="relative bg-zinc-950 border border-rose-500/30 w-full max-w-3xl flex flex-col rounded shadow-[0_0_50px_rgba(0,0,0,0.6)] font-mono overflow-hidden max-h-[88vh]">

      <!-- Header -->
      <div class="p-3 border-b border-zinc-800 bg-zinc-900/50 flex justify-between items-center">
        <h2 class="text-rose-400 font-bold tracking-widest text-sm flex items-center gap-2">
          <span class="animate-pulse">●</span> REDMINE_CONFIG (READ-ONLY)
        </h2>
        <button @click="$emit('close')" class="text-zinc-500 hover:text-red-400 text-xs">[ESC]</button>
      </div>

      <!-- Tabs -->
      <div class="flex border-b border-zinc-800 text-[10px] bg-zinc-950 overflow-x-auto">
        <button v-if="extraTabId" @click="activeTab = extraTabId" class="flex-1 py-2.5 px-2 transition border-b-2 whitespace-nowrap"
          :class="activeTab === extraTabId ? 'text-rose-400 border-rose-500 bg-zinc-900/60 font-bold' : 'text-zinc-500 border-transparent hover:text-zinc-300'">
          {{ extraTabLabel || 'WIDGET' }}
        </button>
        <button @click="activeTab = 'connection'" class="flex-1 py-2.5 px-2 transition border-b-2 whitespace-nowrap"
          :class="activeTab === 'connection' ? 'text-rose-400 border-rose-500 bg-zinc-900/60 font-bold' : 'text-zinc-500 border-transparent hover:text-zinc-300'">
          GLOBAL: CONNECTION
        </button>
        <button @click="activeTab = 'sources'" class="flex-1 py-2.5 px-2 transition border-b-2 whitespace-nowrap"
          :class="activeTab === 'sources' ? 'text-rose-400 border-rose-500 bg-zinc-900/60 font-bold' : 'text-zinc-500 border-transparent hover:text-zinc-300'">
          SOURCES ({{ sources.length }})
        </button>
        <button @click="activeTab = 'zones'" class="flex-1 py-2.5 px-2 transition border-b-2 whitespace-nowrap"
          :class="activeTab === 'zones' ? 'text-rose-400 border-rose-500 bg-zinc-900/60 font-bold' : 'text-zinc-500 border-transparent hover:text-zinc-300'">
          STATUS ZONES <span v-if="unmappedCount > 0" class="text-amber-400">({{ unmappedCount }})</span>
        </button>
      </div>

      <!-- Body -->
      <div class="p-6 space-y-5 overflow-y-auto custom-scrollbar flex-1 text-xs">
        <slot v-if="extraTabId && activeTab === extraTabId" name="widget-tab" />

        <div v-else-if="isLoading" class="text-center py-8 text-rose-400 animate-pulse">LOADING CONFIG...</div>

        <!-- TAB: CONNECTION -->
        <template v-else-if="activeTab === 'connection'">
          <div class="space-y-4">
            <div>
              <label class="label-rm">Redmine Base URL</label>
              <input v-model="form.baseUrl" class="input-rm" placeholder="https://redmine.company.com">
            </div>
            <div>
              <label class="label-rm">
                API Access Key (Read-Only)
                <span v-if="form.hasToken" class="text-emerald-400 ml-1">(SAVED)</span>
              </label>
              <input v-model="form.apiToken" type="password" class="input-rm"
                :placeholder="form.hasToken ? '•••••••• (оставьте пустым, чтобы сохранить текущий)' : 'Вставьте API-ключ из профиля Redmine'">
            </div>
            <div class="grid grid-cols-2 gap-4">
              <div>
                <label class="label-rm">Poll Interval (sec, min 15)</label>
                <input v-model.number="form.pollIntervalSec" type="number" min="15" class="input-rm">
              </div>
              <div>
                <label class="label-rm">Yellow Stale Threshold (Hours)</label>
                <input v-model.number="form.yellowStaleHours" type="number" min="1" class="input-rm">
              </div>
            </div>

            <div v-if="form.currentRedmineUsername" class="bg-emerald-950/20 border border-emerald-500/30 p-2.5 rounded text-[11px] text-emerald-300 flex justify-between">
              <span>IDENTITY: <b>{{ form.currentRedmineUsername }}</b> (ID: {{ form.currentRedmineUserId }})</span>
              <span class="text-zinc-500" v-if="form.lastDictionarySyncUtc">
                Dicts: {{ new Date(form.lastDictionarySyncUtc).toLocaleTimeString() }}
              </span>
            </div>

            <div class="flex flex-wrap gap-3 pt-2">
              <button @click="saveConnection" :disabled="isSaving" class="btn-rm">
                {{ isSaving ? 'SAVING...' : 'SAVE CONNECTION' }}
              </button>
              <button @click="syncDictionaries" :disabled="isSyncingDicts" class="px-4 py-2 bg-zinc-900 border border-zinc-700 text-zinc-300 hover:border-rose-400 hover:text-rose-300 transition text-xs rounded-sm">
                {{ isSyncingDicts ? 'SYNCING...' : 'TEST & SYNC DICTIONARIES' }}
              </button>
            </div>
          </div>
        </template>

        <!-- TAB: SOURCES -->
        <template v-else-if="activeTab === 'sources'">
          <div class="text-[10px] text-zinc-500 border-l-2 border-rose-500/30 pl-2">
            Можно указать query-строку (напр. <code>assigned_to_id=me&amp;status_id=open</code>), вставить полный URL списка задач из браузера Redmine, или собрать фильтр конструктором.
          </div>

          <div class="space-y-3">
            <div v-for="(src, idx) in sources" :key="idx" class="bg-zinc-900/40 border border-zinc-800 p-3 rounded space-y-2">
              <div class="flex items-center gap-2">
                <input type="checkbox" v-model="src.isEnabled" class="accent-rose-500 cursor-pointer">
                <input v-model="src.name" class="flex-1 bg-zinc-950 border border-zinc-800 px-2 py-1 text-xs text-zinc-200 focus:border-rose-500 outline-none" placeholder="Название источника">
                <button @click="openBuilder(idx)" class="text-[10px] px-2 py-1 border border-zinc-700 text-zinc-400 hover:text-rose-300 hover:border-rose-500/40 rounded">
                  {{ builderOpenIdx === idx ? 'HIDE BUILDER' : '🛠 BUILDER' }}
                </button>
                <button @click="removeSource(idx)" class="text-zinc-600 hover:text-red-500 px-2 font-bold">×</button>
              </div>

              <div class="grid grid-cols-1 sm:grid-cols-3 gap-2">
                <div>
                  <label class="label-rm text-[8px]">Project Slug/ID (opt)</label>
                  <input v-model="src.projectIdentifier" class="input-rm py-1" placeholder="all projects">
                </div>
                <div class="sm:col-span-2">
                  <label class="label-rm text-[8px]">Query Params or Full Redmine URL</label>
                  <input v-model="src.queryParams" class="input-rm py-1 text-rose-300" placeholder="assigned_to_id=me&status_id=open">
                </div>
              </div>

              <div v-if="builderOpenIdx === idx" class="bg-zinc-950 border border-zinc-800 p-3 rounded space-y-3 mt-2">
                <div class="grid grid-cols-1 sm:grid-cols-3 gap-2">
                  <div>
                    <label class="label-rm text-[8px]">Project</label>
                    <select v-model="builder.projectIdentifier" class="input-rm py-1 cursor-pointer">
                      <option value="">All Projects</option>
                      <option v-for="p in projects" :key="p.redmineProjectId" :value="p.identifier || p.redmineProjectId">
                        {{ p.name }}
                      </option>
                    </select>
                  </div>
                  <div>
                    <label class="label-rm text-[8px]">Assignee</label>
                    <select v-model="builder.assignedTo" class="input-rm py-1 cursor-pointer">
                      <option value="me">Assigned to Me (me)</option>
                      <option value="any">Any Assignee</option>
                    </select>
                  </div>
                  <div>
                    <label class="label-rm text-[8px]">Status</label>
                    <select v-model="builder.statusMode" class="input-rm py-1 cursor-pointer">
                      <option value="open">Open</option>
                      <option value="closed">Closed</option>
                      <option value="*">All (*)</option>
                      <option v-for="st in statuses" :key="st.redmineStatusId" :value="String(st.redmineStatusId)">
                        {{ st.statusName }}
                      </option>
                    </select>
                  </div>
                </div>
                <div class="flex flex-wrap items-center justify-between gap-2">
                  <label class="flex items-center gap-2 text-[10px] text-zinc-400 cursor-pointer">
                    <input type="checkbox" v-model="builder.excludeSubtasks" class="accent-rose-500">
                    <span>Exclude parent tasks at API level (<code>child_id=!*</code>)</span>
                  </label>
                  <button @click="applyBuilderToSource(idx)" class="px-3 py-1 bg-rose-900/30 border border-rose-500/40 text-rose-300 text-[10px] rounded hover:bg-rose-500 hover:text-black transition">
                    APPLY TO SOURCE
                  </button>
                </div>
              </div>
            </div>

            <button @click="addSource" class="w-full py-2 border border-dashed border-zinc-800 text-zinc-500 hover:text-rose-400 hover:border-rose-500/40 transition text-xs">
              [+] ADD SOURCE
            </button>
          </div>

          <div class="flex justify-end pt-2">
            <button @click="saveSources" :disabled="isSaving" class="btn-rm">
              {{ isSaving ? 'SAVING...' : 'SAVE SOURCES' }}
            </button>
          </div>
        </template>

        <!-- TAB: ZONES -->
        <template v-else-if="activeTab === 'zones'">
          <div v-if="statuses.length === 0" class="text-center py-8 text-zinc-500 border border-dashed border-zinc-800">
            Справочник статусов пуст. На вкладке GLOBAL: CONNECTION нажмите <b>TEST &amp; SYNC DICTIONARIES</b>.
          </div>
          <div v-else class="space-y-2">
            <div v-for="st in statuses" :key="st.redmineStatusId"
              class="flex flex-col sm:flex-row sm:items-center justify-between gap-2 bg-zinc-900/40 border border-zinc-800 p-2.5 rounded">
              <div class="flex items-center gap-2">
                <span class="text-zinc-500 text-[10px]">#{{ st.redmineStatusId }}</span>
                <span class="font-bold text-zinc-200">{{ st.statusName }}</span>
                <span v-if="st.isClosed" class="text-[9px] bg-zinc-800 text-zinc-500 px-1 rounded">CLOSED</span>
              </div>
              <div class="flex gap-1">
                <button
                  v-for="opt in zoneOptions"
                  :key="opt.val"
                  @click="st.zone = opt.val"
                  class="px-2 py-1 text-[10px] border rounded transition"
                  :class="st.zone === opt.val ? opt.cls : 'bg-zinc-950 border-zinc-800 text-zinc-600 hover:text-zinc-300'"
                >
                  {{ opt.val.toUpperCase() }}
                </button>
              </div>
            </div>

            <div class="flex justify-end pt-3">
              <button @click="saveZones" :disabled="isSaving" class="btn-rm">
                {{ isSaving ? 'SAVING...' : 'SAVE ZONE MAPPING' }}
              </button>
            </div>
          </div>
        </template>

        <div v-if="statusMsg && (!extraTabId || activeTab !== extraTabId)" class="p-2 border text-[11px] rounded"
          :class="statusMsg.startsWith('ERROR') ? 'border-red-500/40 bg-red-900/20 text-red-400' : 'border-emerald-500/40 bg-emerald-900/20 text-emerald-400'">
          {{ statusMsg }}
        </div>
      </div>
    </div>
  </div>
</template>

<style scoped>
.label-rm { @apply block text-[9px] text-zinc-500 uppercase mb-1; }
.input-rm { @apply w-full bg-zinc-950 border border-zinc-800 p-2 text-xs text-zinc-200 outline-none focus:border-rose-500 transition; }
.btn-rm { @apply px-5 py-2 bg-rose-900/20 border border-rose-500/50 text-rose-400 hover:bg-rose-500 hover:text-black transition text-xs font-bold rounded-sm; }
.custom-scrollbar::-webkit-scrollbar { width: 4px; }
.custom-scrollbar::-webkit-scrollbar-thumb { background: #3f3f46; border-radius: 2px; }
</style>