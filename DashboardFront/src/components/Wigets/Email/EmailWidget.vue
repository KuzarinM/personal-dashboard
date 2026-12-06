<script setup>
import { ref, onMounted, onUnmounted } from 'vue'
import { request } from '@/api'
import { useSignalR } from '@/composables/useSignalR'
import EmailSettingsModal from '@/components/Wigets/Email/EmailSettingsModal.vue'

const props = defineProps({ dashboardId: Number })
const emit = defineEmits(['error-change'])
const { on, off } = useSignalR()

const emails = ref([])
const status = ref('loading')
const loading = ref(false)
const isSettingsOpen = ref(false)
const imapHost = ref('')
const linkTemplate = ref('')

const formatDate = (dateValue) => {
  if (!dateValue) return ''
  const date = new Date(dateValue)
  const now = new Date()
  if (isNaN(date.getTime())) return '...'
  if (date.toDateString() === now.toDateString()) {
    return date.toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' })
  }
  return date.toLocaleDateString([], { day: 'numeric', month: 'short' })
}

const cleanMessageId = (rawId) => {
  if (!rawId) return ''
  return rawId.trim().replace(/^<|>$/g, '')
}

const getMailLink = (mail) => {
  if (mail.link) return mail.link

  const rawMsgId = mail.messageId || ''
  const strippedMsgId = cleanMessageId(rawMsgId)

  if (linkTemplate.value && linkTemplate.value.trim()) {
    return linkTemplate.value
      .replace(/\{messageId\}/g, encodeURIComponent(strippedMsgId))
      .replace(/\{subject\}/g, encodeURIComponent(mail.subject || ''))
      .replace(/\{from\}/g, encodeURIComponent(mail.from || ''))
  }

  const host = imapHost.value.toLowerCase()
  if (!strippedMsgId) return '#'

  if (host.includes('gmail.com')) {
    return `https://mail.google.com/mail/u/0/#search/rfc822msgid:${encodeURIComponent(strippedMsgId)}`
  }
  if (host.includes('outlook') || host.includes('office365')) {
    return `https://outlook.live.com/mail/0/deeplink/search?q=${encodeURIComponent(strippedMsgId)}`
  }
  if (host.includes('yandex')) {
    return `https://mail.yandex.ru/#search?request=${encodeURIComponent(strippedMsgId)}`
  }
  if (host.includes('mail.ru')) return 'https://e.mail.ru/inbox/'

  return '#'
}

const markAsSeen = async (mail) => {
  emails.value = emails.value.filter(m => m.id !== mail.id)
  if (emails.value.length === 0) status.value = 'empty'

  try {
    await request(`/integrations/${props.dashboardId}/email/seen`, {
      method: 'POST',
      body: JSON.stringify({ uid: mail.id })
    })
  } catch (e) {
    console.error('Failed to mark seen', e)
    fetchEmails()
  }
}

const fetchEmails = async () => {
  if (loading.value) return
  loading.value = true
  try {
    const info = await request(`/integrations/${props.dashboardId}/email/client-info`, { skipAuthRedirect: true })
    imapHost.value = info?.host || ''
    linkTemplate.value = info?.linkTemplate || ''

    const data = await request(`/integrations/${props.dashboardId}/email/messages`, { skipAuthRedirect: true })

    if (data.notConfigured) {
      status.value = 'no_config'
      return
    }
    if (data.error) throw new Error(data.error)

    emails.value = data
    status.value = data.length > 0 ? 'active' : 'empty'
    emit('error-change', false)
  } catch (e) {
    status.value = 'error'
    emit('error-change', true)
  } finally {
    loading.value = false
  }
}

const handleUpdate = () => fetchEmails()
onMounted(() => {
  fetchEmails()
  on('email', handleUpdate)
})
onUnmounted(() => {
  off('email', handleUpdate)
})
</script>

<template>
  <div class="space-y-3 relative group/widget">
    <EmailSettingsModal
      :is-open="isSettingsOpen"
      :dashboard-id="dashboardId"
      @close="isSettingsOpen = false"
      @refresh="fetchEmails"
    />

    <div
      class="flex items-center justify-between text-[10px] font-mono font-bold uppercase tracking-widest border-b pb-1"
      :class="status === 'error' ? 'text-red-500 border-red-500/20' : 'text-emerald-500 border-emerald-500/20'"
    >
      <span class="flex items-center gap-2">
        <span class="text-lg leading-none">✉</span> MAIL_RELAY
      </span>

      <div class="flex items-center gap-2">
        <span v-if="status === 'active'" class="bg-emerald-500/20 text-emerald-400 px-1.5 rounded">{{ emails.length }}</span>
        <span v-if="status === 'error'" class="text-red-500 animate-pulse">OFFLINE</span>
        <button @click="isSettingsOpen = true" class="text-zinc-600 hover:text-emerald-400 md:opacity-0 md:group-hover/widget:opacity-100 transition">⚙</button>
      </div>
    </div>

    <div v-if="status === 'loading'" class="text-zinc-600 text-[10px] font-mono italic animate-pulse">SYNCING_MAIL...</div>
    <div v-else-if="status === 'no_config'" class="py-2 text-center">
      <button @click="isSettingsOpen = true" class="text-[10px] font-mono border border-zinc-700 text-zinc-500 hover:text-emerald-400 hover:border-emerald-500 px-3 py-1 rounded transition border-dashed">
        [+] CONFIGURE MAIL
      </button>
    </div>
    <div v-else-if="status === 'empty'" class="text-zinc-500 text-[10px] font-mono italic py-2">INBOX_ZERO</div>

    <div v-else-if="status === 'active'" class="flex flex-col gap-2 max-h-[400px] overflow-y-auto pr-1 custom-scrollbar">
      <a
        v-for="mail in emails"
        :key="mail.id"
        :href="getMailLink(mail)"
        :target="getMailLink(mail) === '#' ? undefined : '_blank'"
        class="bg-zinc-900/50 border border-zinc-800 p-2.5 rounded-sm flex flex-col gap-1.5 hover:border-emerald-500/50 hover:bg-zinc-900 transition group/mail relative overflow-hidden"
      >
        <div class="flex justify-between items-start gap-2 relative z-10">
          <span class="text-emerald-100 font-bold text-xs truncate group-hover/mail:text-emerald-400 transition">
            {{ mail.from }}
          </span>
          <div class="flex items-center gap-1.5 flex-shrink-0">
            <span class="text-[9px] text-zinc-600 font-mono">{{ formatDate(mail.date) }}</span>
            <button
              v-if="mail.protocol === 'POP3'"
              @click.prevent.stop="markAsSeen(mail)"
              class="text-[10px] bg-zinc-950 border border-zinc-700 text-zinc-400 hover:text-emerald-400 hover:border-emerald-500 px-1.5 rounded transition"
              title="Mark as read (hide)"
            >
              ✓
            </button>
          </div>
        </div>
        <span class="text-[10px] text-zinc-400 leading-relaxed line-clamp-2 relative z-10">
          {{ mail.subject || '(No Subject)' }}
        </span>
      </a>
    </div>
  </div>
</template>

<style scoped>
.custom-scrollbar::-webkit-scrollbar { width: 3px; }
.custom-scrollbar::-webkit-scrollbar-thumb { background: #10b981; }
</style>