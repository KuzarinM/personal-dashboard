<script setup>
import { ref, watch } from 'vue'
import { request } from '@/api'

const props = defineProps({ isOpen: Boolean, dashboardId: Number })
const emit = defineEmits(['close', 'refresh'])

const activeTab = ref('masking') // 'masking' | 'connection'
const step = ref('phone')
const phone = ref('')
const code = ref('')
const password = ref('')
const error = ref('')
const isSaving = ref(false)

// Masking State
const isConfigured = ref(false)
const aliases = ref([])
const recentChats = ref([])
const isLoadingSettings = ref(false)
const isSavingMasking = ref(false)

watch(() => props.isOpen, (val) => {
  if (val) {
    step.value = 'phone'
    error.value = ''
    phone.value = ''
    code.value = ''
    password.value = ''
    loadSettings()
  }
})

const loadSettings = async () => {
  isLoadingSettings.value = true
  try {
    const data = await request(`/integrations/${props.dashboardId}/telegram/settings`)
    isConfigured.value = !!data.isConfigured
    aliases.value = (data.aliases || []).map(a => ({
      originalName: a.originalName || '',
      aliasName: a.aliasName || '',
      hideText: !!a.hideText
    }))
    recentChats.value = data.recentChats || []
    activeTab.value = isConfigured.value ? 'masking' : 'connection'
  } catch (e) {
    activeTab.value = 'connection'
  } finally {
    isLoadingSettings.value = false
  }
}

const addMaskRule = (chatName = '') => {
  aliases.value.push({
    originalName: chatName,
    aliasName: '',
    hideText: false
  })
}

const removeMaskRule = (idx) => {
  aliases.value.splice(idx, 1)
}

const saveMasking = async () => {
  isSavingMasking.value = true
  error.value = ''
  try {
    await request(`/integrations/${props.dashboardId}/telegram/settings`, {
      method: 'PUT',
      body: JSON.stringify({ aliases: aliases.value })
    })
    emit('refresh')
    emit('close')
  } catch (e) {
    error.value = e.message
  } finally {
    isSavingMasking.value = false
  }
}

const sendPhone = async () => {
  isSaving.value = true
  error.value = ''
  try {
    const res = await request(`/integrations/${props.dashboardId}/telegram/login-start`, {
      method: 'POST',
      body: JSON.stringify({ phone: phone.value })
    })
    if (res.status === 'CODE_SENT') step.value = 'code'
    else error.value = res.status
  } catch (e) {
    error.value = e.message
  } finally {
    isSaving.value = false
  }
}

const sendCode = async () => {
  isSaving.value = true
  error.value = ''
  try {
    const res = await request(`/integrations/${props.dashboardId}/telegram/login-complete`, {
      method: 'POST',
      body: JSON.stringify({ phone: phone.value, code: code.value, password: password.value })
    })
    if (res.status === 'SUCCESS') {
      step.value = 'success'
      isConfigured.value = true
      emit('refresh')
    } else if (res.status === 'PASSWORD_NEEDED') {
      step.value = 'password'
    } else {
      error.value = res.status
    }
  } catch (e) {
    error.value = e.message
  } finally {
    isSaving.value = false
  }
}
</script>

<template>
  <div v-if="isOpen" class="fixed inset-0 z-50 flex items-center justify-center p-4">
    <div class="absolute inset-0 bg-black/90 backdrop-blur-sm" @click="$emit('close')"></div>
    <div class="relative bg-zinc-950 border border-sky-500/30 w-full max-w-lg flex flex-col rounded shadow font-sans overflow-hidden max-h-[85vh]">
      <div class="p-3 border-b border-zinc-800 bg-zinc-900/50 flex justify-between items-center">
        <h2 class="text-sky-500 font-mono font-bold tracking-widest text-sm">TELEGRAM_UPLINK</h2>
        <button @click="$emit('close')" class="text-zinc-500 hover:text-red-400 text-xs font-mono">[ESC]</button>
      </div>

      <!-- Tabs -->
      <div class="flex border-b border-zinc-800 font-mono text-[10px]">
        <button
          @click="activeTab = 'masking'"
          class="flex-1 py-2.5 text-center transition"
          :class="activeTab === 'masking' ? 'text-sky-400 bg-zinc-900 border-b-2 border-sky-500 font-bold' : 'text-zinc-500 hover:text-zinc-300'"
        >
          CHAT MASKING
        </button>
        <button
          @click="activeTab = 'connection'"
          class="flex-1 py-2.5 text-center transition"
          :class="activeTab === 'connection' ? 'text-sky-400 bg-zinc-900 border-b-2 border-sky-500 font-bold' : 'text-zinc-500 hover:text-zinc-300'"
        >
          CONNECTION {{ isConfigured ? '(ACTIVE)' : '' }}
        </button>
      </div>

      <div class="p-6 overflow-y-auto custom-scrollbar flex-1">
        <!-- TAB 1: MASKING -->
        <div v-if="activeTab === 'masking'" class="space-y-4">
          <div v-if="isLoadingSettings" class="text-center text-sky-400 text-xs font-mono animate-pulse py-6">
            LOADING_RULES...
          </div>
          <template v-else>
            <div v-if="recentChats.length > 0" class="space-y-1.5">
              <div class="text-[9px] text-zinc-500 font-mono uppercase">Quick Pick from Recent Chats</div>
              <div class="flex flex-wrap gap-1.5">
                <button
                  v-for="chat in recentChats"
                  :key="chat"
                  @click="addMaskRule(chat)"
                  class="text-[10px] font-mono bg-zinc-900 border border-zinc-800 hover:border-sky-500/50 text-zinc-300 hover:text-sky-300 px-2 py-0.5 rounded transition"
                >
                  + {{ chat }}
                </button>
              </div>
            </div>

            <div class="space-y-2">
              <div class="flex justify-between items-center">
                <span class="text-[10px] text-zinc-500 font-mono uppercase">Masking Rules (Exact Name, Case-Insensitive)</span>
                <button @click="addMaskRule('')" class="text-[10px] text-sky-400 font-mono hover:underline">[+] ADD RULE</button>
              </div>

              <div v-if="aliases.length === 0" class="text-center py-4 text-zinc-600 font-mono text-xs border border-dashed border-zinc-800">
                NO MASKING RULES
              </div>

              <div
                v-for="(rule, idx) in aliases"
                :key="idx"
                class="bg-zinc-900/40 border border-zinc-800 p-3 rounded space-y-2 relative"
              >
                <button @click="removeMaskRule(idx)" class="absolute top-2 right-2 text-zinc-600 hover:text-red-500 text-xs">×</button>
                <div class="grid grid-cols-1 sm:grid-cols-2 gap-2 pr-4">
                  <div>
                    <label class="block text-[8px] text-zinc-500 font-mono uppercase mb-0.5">Original Chat Name</label>
                    <input v-model="rule.originalName" class="input-cyber text-zinc-200" placeholder="e.g. Secret Chat">
                  </div>
                  <div>
                    <label class="block text-[8px] text-zinc-500 font-mono uppercase mb-0.5">Replace Name With (Optional)</label>
                    <input v-model="rule.aliasName" class="input-cyber text-sky-300" placeholder="Leave empty to keep name">
                  </div>
                </div>
                <label class="flex items-center gap-2 cursor-pointer text-[10px] font-mono text-zinc-400 select-none">
                  <input type="checkbox" v-model="rule.hideText" class="accent-sky-500">
                  <span>Mask message preview text as <code class="text-amber-400">[Hidden]</code></span>
                </label>
              </div>
            </div>

            <button @click="saveMasking" :disabled="isSavingMasking" class="btn-cyber mt-2">
              {{ isSavingMasking ? 'SAVING...' : 'SAVE MASKING' }}
            </button>
          </template>
        </div>

        <!-- TAB 2: CONNECTION -->
        <div v-else class="space-y-4">
          <div v-if="isConfigured && step === 'phone'" class="text-[10px] font-mono text-emerald-400 bg-emerald-900/15 border border-emerald-500/30 p-2 rounded">
            ✓ Session is currently active. Re-login below only if you want to switch account or refresh session.
          </div>

          <div v-if="step === 'phone'">
            <label class="text-[9px] text-zinc-500 font-mono uppercase">Phone Number</label>
            <input v-model="phone" class="input-cyber text-sky-100 text-center" placeholder="+1234567890">
            <button @click="sendPhone" :disabled="isSaving" class="btn-cyber mt-4">{{ isSaving ? '...' : 'SEND CODE' }}</button>
          </div>
          <div v-else-if="step === 'code'">
            <label class="text-[9px] text-zinc-500 font-mono uppercase">Code</label>
            <input v-model="code" class="input-cyber text-sky-100 text-center tracking-[0.5em]" placeholder="12345">
            <button @click="sendCode" :disabled="isSaving" class="btn-cyber mt-4">{{ isSaving ? '...' : 'LOGIN' }}</button>
          </div>
          <div v-else-if="step === 'password'">
            <label class="text-[9px] text-amber-500 font-mono uppercase">2FA Password</label>
            <input v-model="password" type="password" class="input-cyber text-sky-100 text-center" placeholder="Password">
            <button @click="sendCode" :disabled="isSaving" class="btn-cyber mt-4 bg-amber-900/20 text-amber-400 border-amber-500/50">{{ isSaving ? '...' : 'UNLOCK' }}</button>
          </div>
          <div v-else-if="step === 'success'" class="text-center py-4">
            <div class="text-3xl mb-2">✅</div>
            <div class="text-emerald-500 font-mono text-xs">CONNECTION ESTABLISHED</div>
          </div>
        </div>

        <div v-if="error" class="mt-4 text-[9px] text-red-400 bg-red-900/20 p-2 text-center border border-red-500/20 font-mono">{{ error }}</div>
      </div>
    </div>
  </div>
</template>

<style scoped>
.input-cyber { @apply w-full bg-zinc-950 border border-zinc-800 p-2 text-xs font-mono outline-none focus:border-sky-500 transition; }
.btn-cyber { @apply w-full py-2 bg-sky-900/20 border border-sky-500/50 text-sky-400 hover:bg-sky-500 hover:text-black transition font-mono text-xs; }
.custom-scrollbar::-webkit-scrollbar { width: 4px; }
.custom-scrollbar::-webkit-scrollbar-thumb { background: #3f3f46; border-radius: 2px; }
</style>