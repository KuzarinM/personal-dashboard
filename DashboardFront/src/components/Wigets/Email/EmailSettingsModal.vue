<script setup>
import { ref, watch } from 'vue'
import { request } from '@/api'

const props = defineProps({ isOpen: Boolean, dashboardId: Number })
const emit = defineEmits(['close', 'refresh'])

const config = ref({
  protocol: 'IMAP',
  host: 'imap.gmail.com',
  port: 993,
  useSsl: true,
  useStartTls: false,
  username: '',
  password: '',
  hasPassword: false,
  mailbox: 'INBOX',
  allowSelfSigned: false,
  excludeSenderRegex: '',
  excludeSubjectRegex: '',
  linkTemplate: '',
  pop3FetchLimit: 15,
  pop3SeenRetentionDays: 30
})
const isSaving = ref(false)

watch(() => props.isOpen, (val) => {
  if (val) loadConfig()
})

const onProtocolChange = () => {
  if (config.value.protocol === 'POP3') {
    if (config.value.useStartTls) {
      if ([993, 995].includes(config.value.port)) config.value.port = 110
    } else if (config.value.port === 993) {
      config.value.port = 995
    }
  } else if (config.value.protocol === 'IMAP') {
    config.value.useStartTls = false
    if ([995, 110].includes(config.value.port)) {
      config.value.port = 993
    }
  }
}

const onSslChange = () => {
  if (config.value.useSsl && config.value.protocol === 'POP3') {
    config.value.useStartTls = false
    if (config.value.port === 110) config.value.port = 995
  }
}

const onStartTlsChange = () => {
  if (config.value.useStartTls) {
    config.value.useSsl = false
    if (config.value.port === 995) config.value.port = 110
  }
}

const loadConfig = async () => {
  try {
    const data = await request(`/integrations/${props.dashboardId}/email/settings`)
    if (data) {
      config.value = {
        ...config.value,
        ...data,
        password: '' // Никогда не подставляем старый пароль, только флаг hasPassword
      }
    }
  } catch (e) {
    console.warn('Failed to load email settings')
  }
}

const save = async () => {
  isSaving.value = true
  try {
    const payload = { ...config.value }
    delete payload.hasPassword
    await request(`/integrations/${props.dashboardId}/email/settings`, {
      method: 'PUT',
      body: JSON.stringify(payload)
    })
    emit('refresh')
    emit('close')
  } catch (e) {
    alert(e.message)
  } finally {
    isSaving.value = false
  }
}
</script>

<template>
  <div v-if="isOpen" class="fixed inset-0 z-50 flex items-center justify-center p-4">
    <div class="absolute inset-0 bg-black/90 backdrop-blur-sm" @click="$emit('close')"></div>

    <div class="relative bg-zinc-950 border border-emerald-500/30 w-full max-w-lg flex flex-col rounded shadow-[0_0_50px_rgba(0,0,0,0.5)] font-sans overflow-hidden max-h-[90vh]">
      <div class="p-3 border-b border-zinc-800 bg-zinc-900/50 flex justify-between items-center">
        <h2 class="text-emerald-500 font-mono font-bold tracking-widest text-sm uppercase">
          <span class="animate-pulse mr-2">●</span>MAIL_PROTOCOL_CONFIG
        </h2>
        <button @click="$emit('close')" class="text-zinc-500 hover:text-red-400 text-xs font-mono transition">[ESC]</button>
      </div>

      <div class="p-6 space-y-5 overflow-y-auto custom-scrollbar flex-1">
        <!-- Protocol + Host + Port -->
        <div class="grid grid-cols-12 gap-3">
          <div class="col-span-4 space-y-1">
            <label class="label-cyber">Protocol</label>
            <select v-model="config.protocol" @change="onProtocolChange" class="input-cyber cursor-pointer">
              <option value="IMAP">IMAP</option>
              <option value="POP3">POP3</option>
            </select>
          </div>
          <div class="col-span-5 space-y-1">
            <label class="label-cyber">Host</label>
            <input v-model="config.host" class="input-cyber" placeholder="imap.gmail.com">
          </div>
          <div class="col-span-3 space-y-1">
            <label class="label-cyber">Port</label>
            <input v-model.number="config.port" type="number" class="input-cyber" placeholder="993">
          </div>
        </div>

        <!-- Credentials -->
        <div class="grid grid-cols-1 sm:grid-cols-2 gap-3">
          <div class="space-y-1">
            <label class="label-cyber">Identity (Email)</label>
            <input v-model="config.username" class="input-cyber" placeholder="user@example.com">
          </div>
          <div class="space-y-1">
            <label class="label-cyber">
              Access Secret
              <span v-if="config.hasPassword" class="text-emerald-500/70">(SAVED)</span>
            </label>
            <input
              v-model="config.password"
              type="password"
              class="input-cyber"
              :placeholder="config.hasPassword ? '•••••••• (leave blank to keep)' : 'App password'"
            >
          </div>
        </div>

        <!-- SSL / StartTLS / Self-Signed -->
        <div class="grid gap-3" :class="config.protocol === 'POP3' ? 'grid-cols-2 sm:grid-cols-3' : 'grid-cols-2'">
          <div class="flex items-center gap-3 bg-zinc-900/40 p-2 border border-zinc-800 rounded group hover:border-emerald-500/30 transition">
            <input type="checkbox" v-model="config.useSsl" @change="onSslChange" id="ssl" class="accent-emerald-500 w-4 h-4 cursor-pointer">
            <label for="ssl" class="text-[10px] text-zinc-400 font-mono cursor-pointer uppercase select-none">Use SSL/TLS</label>
          </div>
          <div v-if="config.protocol === 'POP3'" class="flex items-center gap-3 bg-zinc-900/40 p-2 border border-zinc-800 rounded group hover:border-amber-500/30 transition">
            <input type="checkbox" v-model="config.useStartTls" @change="onStartTlsChange" id="starttls" class="accent-amber-500 w-4 h-4 cursor-pointer">
            <label for="starttls" class="text-[10px] text-zinc-400 font-mono cursor-pointer uppercase select-none">Use StartTLS</label>
          </div>
          <div class="flex items-center gap-3 bg-zinc-900/40 p-2 border border-zinc-800 rounded group hover:border-red-500/30 transition">
            <input type="checkbox" v-model="config.allowSelfSigned" id="selfsigned" class="accent-red-500 w-4 h-4 cursor-pointer">
            <label for="selfsigned" class="text-[10px] text-zinc-400 font-mono cursor-pointer uppercase select-none">Allow Unsafe</label>
          </div>
        </div>  

        <!-- Protocol Specific Settings -->
        <div class="grid grid-cols-2 gap-3">
          <div v-if="config.protocol === 'IMAP'" class="space-y-1">
            <label class="label-cyber">Mailbox Folder</label>
            <input v-model="config.mailbox" class="input-cyber" placeholder="INBOX">
          </div>
          <div class="space-y-1">
            <label class="label-cyber">Fetch Depth (N Emails)</label>
            <input v-model.number="config.pop3FetchLimit" type="number" min="1" max="100" class="input-cyber">
          </div>
          <div v-if="config.protocol === 'POP3'" class="space-y-1">
            <label class="label-cyber">Seen UID Retention (Days)</label>
            <input v-model.number="config.pop3SeenRetentionDays" type="number" min="1" max="365" class="input-cyber">
          </div>
        </div>

        <!-- Regex Filters -->
        <div class="space-y-3 border-t border-zinc-800 pt-4">
          <div class="text-[10px] text-emerald-500 font-mono uppercase font-bold">Exclude Filters (Regex, Case-Insensitive)</div>
          <div class="space-y-1">
            <label class="label-cyber">Ignore Sender Regex</label>
            <input v-model="config.excludeSenderRegex" class="input-cyber" placeholder="noreply|promo@|digest">
          </div>
          <div class="space-y-1">
            <label class="label-cyber">Ignore Subject Regex</label>
            <input v-model="config.excludeSubjectRegex" class="input-cyber" placeholder="(newsletter|weekly report|реклама)">
          </div>
        </div>

        <!-- Link Template -->
        <div class="space-y-1 border-t border-zinc-800 pt-4">
          <label class="label-cyber">Webmail Link Template (Optional)</label>
          <input
            v-model="config.linkTemplate"
            class="input-cyber"
            placeholder="https://webmail.site/?_task=mail&_action=search&_q={messageId}"
          >
          <p class="text-[9px] text-zinc-600 font-mono">
            Placeholders: <code>{messageId}</code>, <code>{subject}</code>, <code>{from}</code>. Leave empty for Gmail/Outlook/Yandex auto-detection.
          </p>
        </div>
      </div>

      <div class="p-4 border-t border-zinc-800 bg-zinc-900/30 flex justify-end gap-3">
        <button @click="$emit('close')" class="px-4 py-2 text-zinc-500 hover:text-zinc-300 font-mono text-xs transition">CANCEL</button>
        <button @click="save" :disabled="isSaving" class="btn-save">
          <span v-if="isSaving" class="animate-spin">/</span>
          {{ isSaving ? 'INITIALIZING...' : 'ESTABLISH LINK' }}
        </button>
      </div>
    </div>
  </div>
</template>

<style scoped>
.label-cyber { @apply block text-[10px] text-zinc-500 font-mono uppercase tracking-wider; }
.input-cyber { @apply w-full bg-zinc-950 border border-zinc-800 p-2.5 text-xs font-mono text-emerald-100 focus:border-emerald-500/50 focus:ring-1 focus:ring-emerald-500/20 outline-none transition-all placeholder:text-zinc-700; }
.btn-save { @apply px-6 py-2 bg-emerald-900/20 border border-emerald-500/50 text-emerald-400 font-mono text-xs hover:bg-emerald-500 hover:text-black transition-all flex items-center gap-2 active:scale-95; }
.custom-scrollbar::-webkit-scrollbar { width: 4px; }
.custom-scrollbar::-webkit-scrollbar-thumb { background: #3f3f46; border-radius: 2px; }
input::-webkit-outer-spin-button, input::-webkit-inner-spin-button { -webkit-appearance: none; margin: 0; }
input[type=number] { -moz-appearance: textfield; }
</style>