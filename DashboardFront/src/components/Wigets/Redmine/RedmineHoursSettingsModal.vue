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
  hoursDefaultZones: ['Green'],
  hoursDefaultShowParents: false,
  hoursOverrunByMeOnly: false
})
const isSaving = ref(false)
const saveMsg = ref('')

watch(() => props.isOpen, (val) => {
  if (val && props.widgetPrefs) {
    saveMsg.value = ''
    form.value = {
      hoursDefaultZones: [...(props.widgetPrefs.hoursDefaultZones || ['Green'])],
      hoursDefaultShowParents: props.widgetPrefs.hoursDefaultShowParents ?? false,
      hoursOverrunByMeOnly: props.widgetPrefs.hoursOverrunByMeOnly ?? false
    }
  }
})

const toggleZone = (zone) => {
  const idx = form.value.hoursDefaultZones.indexOf(zone)
  if (idx !== -1) {
    if (form.value.hoursDefaultZones.length === 1) return // хотя бы 1 зона должна оставаться
    form.value.hoursDefaultZones.splice(idx, 1)
  } else {
    form.value.hoursDefaultZones.push(zone)
  }
}

const savePrefs = async () => {
  isSaving.value = true
  saveMsg.value = ''
  try {
    const base = props.widgetPrefs || {}
    const payload = {
      tasksDefaultGreenOpen: base.tasksDefaultGreenOpen ?? true,
      tasksDefaultYellowOpen: base.tasksDefaultYellowOpen ?? false,
      tasksDefaultShowParents: base.tasksDefaultShowParents ?? false,
      hoursDefaultZones: form.value.hoursDefaultZones,
      hoursDefaultShowParents: form.value.hoursDefaultShowParents,
      hoursOverrunByMeOnly: form.value.hoursOverrunByMeOnly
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
    extra-tab-id="widget_hours"
    extra-tab-label="HOURS WIDGET"
    initial-tab="widget_hours"
    @close="$emit('close')"
    @refresh="$emit('refresh')"
  >
    <template #widget-tab>
      <div class="space-y-5">
        <div class="text-[10px] text-zinc-500 border-l-2 border-cyan-500/30 pl-2">
          Настройки расчёта часов и фильтрации по умолчанию для виджета <b>REDMINE_HOURS</b>.
        </div>

        <!-- Режим расчёта перерасхода -->
        <div class="space-y-2">
          <label class="block text-[9px] text-zinc-500 uppercase">Режим расчёта перерасхода / остатка</label>
          <div class="grid grid-cols-1 sm:grid-cols-2 gap-2">
            <button
              @click="form.hoursOverrunByMeOnly = false"
              class="p-3 text-left border rounded transition"
              :class="!form.hoursOverrunByMeOnly ? 'bg-cyan-950/30 border-cyan-500 text-cyan-200' : 'bg-zinc-900/40 border-zinc-800 text-zinc-400'"
            >
              <div class="font-bold text-xs">По общим списаниям (Всего)</div>
              <div class="text-[9px] text-zinc-500 mt-0.5">Перерасход, если все списания (<code>spent_hours</code>) &gt; оценки</div>
            </button>

            <button
              @click="form.hoursOverrunByMeOnly = true"
              class="p-3 text-left border rounded transition"
              :class="form.hoursOverrunByMeOnly ? 'bg-cyan-950/30 border-cyan-500 text-cyan-200' : 'bg-zinc-900/40 border-zinc-800 text-zinc-400'"
            >
              <div class="font-bold text-xs">Только по моим часам (Я)</div>
              <div class="text-[9px] text-zinc-500 mt-0.5">Перерасход, только если <b>мои</b> часы (<code>user_id=me</code>) &gt; оценки</div>
            </button>
          </div>
        </div>

        <!-- Зоны по умолчанию -->
        <div class="space-y-2">
          <label class="block text-[9px] text-zinc-500 uppercase">Зоны по умолчанию</label>
          <div class="flex gap-2">
            <button
              v-for="z in ['Green', 'Yellow', 'Gray']"
              :key="z"
              @click="toggleZone(z)"
              class="flex-1 py-2 text-xs font-bold border rounded transition"
              :class="form.hoursDefaultZones.includes(z)
                ? (z === 'Green' ? 'bg-emerald-900/30 border-emerald-500 text-emerald-300' : z === 'Yellow' ? 'bg-amber-900/30 border-amber-500 text-amber-300' : 'bg-zinc-800 border-zinc-500 text-zinc-200')
                : 'bg-zinc-950 border-zinc-800 text-zinc-600'"
            >
              {{ z.toUpperCase() }}
            </button>
          </div>
        </div>

        <label class="flex items-center justify-between p-3 bg-zinc-900/40 border border-zinc-800 rounded cursor-pointer hover:border-cyan-500/40 transition">
          <div>
            <div class="text-xs font-bold text-zinc-200">Показывать родительские задачи по умолчанию</div>
            <div class="text-[10px] text-zinc-500">Включает фильтр PARENTS при загрузке</div>
          </div>
          <input type="checkbox" v-model="form.hoursDefaultShowParents" class="accent-cyan-500 w-4 h-4 cursor-pointer">
        </label>

        <div v-if="saveMsg" class="p-2 border text-[11px] rounded"
          :class="saveMsg.startsWith('ERROR') ? 'border-red-500/40 bg-red-900/20 text-red-400' : 'border-emerald-500/40 bg-emerald-900/20 text-emerald-400'">
          {{ saveMsg }}
        </div>

        <div class="flex justify-end pt-2">
          <button @click="savePrefs" :disabled="isSaving"
            class="px-5 py-2 bg-cyan-900/20 border border-cyan-500/50 text-cyan-400 hover:bg-cyan-500 hover:text-black transition text-xs font-bold rounded-sm">
            {{ isSaving ? 'SAVING...' : 'SAVE WIDGET SETTINGS' }}
          </button>
        </div>
      </div>
    </template>
  </RedmineSettingsModal>
</template>