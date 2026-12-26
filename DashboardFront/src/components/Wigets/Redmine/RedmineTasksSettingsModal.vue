<script setup>
import { ref, watch } from 'vue'
import { request } from '@/api'
import RedmineSettingsModal from './RedmineSettingsModal.vue'

const props = defineProps({
  isOpen: Boolean,
  dashboardId: Number,
  widgetPrefs: Object
})
const emit = defineEmits(['close', 'refresh', 'prefs-saved'])

const form = ref({
  tasksDefaultGreenOpen: true,
  tasksDefaultYellowOpen: false,
  tasksDefaultShowParents: false
})
const isSaving = ref(false)
const saveMsg = ref('')

watch(() => props.isOpen, (val) => {
  if (val && props.widgetPrefs) {
    saveMsg.value = ''
    form.value = {
      tasksDefaultGreenOpen: props.widgetPrefs.tasksDefaultGreenOpen ?? true,
      tasksDefaultYellowOpen: props.widgetPrefs.tasksDefaultYellowOpen ?? false,
      tasksDefaultShowParents: props.widgetPrefs.tasksDefaultShowParents ?? false
    }
  }
})

const savePrefs = async () => {
  isSaving.value = true
  saveMsg.value = ''
  try {
    const base = props.widgetPrefs || {}
    const payload = {
      tasksDefaultGreenOpen: form.value.tasksDefaultGreenOpen,
      tasksDefaultYellowOpen: form.value.tasksDefaultYellowOpen,
      tasksDefaultShowParents: form.value.tasksDefaultShowParents,
      hoursDefaultZones: base.hoursDefaultZones || ['Green'],
      hoursDefaultShowParents: base.hoursDefaultShowParents ?? false,
      hoursOverrunByMeOnly: base.hoursOverrunByMeOnly ?? false
    }
    const res = await request(`/redmine/${props.dashboardId}/widget-prefs`, {
      method: 'PUT',
      body: JSON.stringify(payload)
    })
    emit('prefs-saved', res.widgetPrefs || payload)
    saveMsg.value = 'SAVED'
  } catch (e) {
    saveMsg.value = `ERROR: ${e.message}`
  } finally {
    isSaving.value = false
  }
}
</script>

<template>
  <RedmineSettingsModal
    :is-open="isOpen"
    :dashboard-id="dashboardId"
    extra-tab-id="widget_tasks"
    extra-tab-label="TASKS WIDGET"
    initial-tab="widget_tasks"
    @close="$emit('close')"
    @refresh="$emit('refresh')"
  >
    <template #widget-tab>
      <div class="space-y-4">
        <div class="text-[10px] text-zinc-500 border-l-2 border-rose-500/30 pl-2">
          Настройки вида по умолчанию для виджета <b>REDMINE_TASKS</b> (применяются при загрузке дашборда).
        </div>

        <div class="space-y-2.5">
          <label class="flex items-center justify-between p-3 bg-zinc-900/40 border border-zinc-800 rounded cursor-pointer hover:border-emerald-500/40 transition">
            <div>
              <div class="text-xs font-bold text-emerald-400">🟢 Зелёная зона открыта по умолчанию</div>
              <div class="text-[10px] text-zinc-500">Если выключено — список зелёной зоны свёрнут при входе</div>
            </div>
            <input type="checkbox" v-model="form.tasksDefaultGreenOpen" class="accent-emerald-500 w-4 h-4 cursor-pointer">
          </label>

          <label class="flex items-center justify-between p-3 bg-zinc-900/40 border border-zinc-800 rounded cursor-pointer hover:border-amber-500/40 transition">
            <div>
              <div class="text-xs font-bold text-amber-400">🟡 Жёлтая зона открыта по умолчанию</div>
              <div class="text-[10px] text-zinc-500">Рекомендуется выключить, чтобы свёрнутой оставалась только сводка</div>
            </div>
            <input type="checkbox" v-model="form.tasksDefaultYellowOpen" class="accent-amber-500 w-4 h-4 cursor-pointer">
          </label>

          <label class="flex items-center justify-between p-3 bg-zinc-900/40 border border-zinc-800 rounded cursor-pointer hover:border-rose-500/40 transition">
            <div>
              <div class="text-xs font-bold text-zinc-200">Показывать родительские задачи по умолчанию</div>
              <div class="text-[10px] text-zinc-500">Включает фильтр PARENTS при загрузке</div>
            </div>
            <input type="checkbox" v-model="form.tasksDefaultShowParents" class="accent-rose-500 w-4 h-4 cursor-pointer">
          </label>
        </div>

        <div v-if="saveMsg" class="p-2 border text-[11px] rounded"
          :class="saveMsg.startsWith('ERROR') ? 'border-red-500/40 bg-red-900/20 text-red-400' : 'border-emerald-500/40 bg-emerald-900/20 text-emerald-400'">
          {{ saveMsg }}
        </div>

        <div class="flex justify-end pt-2">
          <button @click="savePrefs" :disabled="isSaving"
            class="px-5 py-2 bg-rose-900/20 border border-rose-500/50 text-rose-400 hover:bg-rose-500 hover:text-black transition text-xs font-bold rounded-sm">
            {{ isSaving ? 'SAVING...' : 'SAVE WIDGET SETTINGS' }}
          </button>
        </div>
      </div>
    </template>
  </RedmineSettingsModal>
</template>