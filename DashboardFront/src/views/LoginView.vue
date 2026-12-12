<script setup>
import { ref, onMounted } from 'vue'
import { useRouter, useRoute } from 'vue-router'
import { request } from '@/api'

const username = ref('')
const password = ref('')
const error = ref('')
const isLoading = ref(false)
const authentikEnabled = ref(false)
const router = useRouter()
const route = useRoute()

const handleLogin = async () => {
  isLoading.value = true
  error.value = ''

  try {
    const data = await request('/auth/login', {
      method: 'POST',
      body: JSON.stringify({ username: username.value, password: password.value })
    })

    localStorage.setItem('jwt_token', data.token)
    localStorage.setItem('username', data.username)
    localStorage.setItem('is_admin', data.isAdmin)

    const redirectPath = route.query.redirect || '/'
    router.push(redirectPath)
  } catch (e) {
    error.value = 'ACCESS DENIED: Invalid credentials'
  } finally {
    isLoading.value = false
  }
}

const loginWithAuthentik = () => {
  const redirectPath = typeof route.query.redirect === 'string' ? route.query.redirect : '/'
  window.location.href = `/api/auth/authentik/login?returnUrl=${encodeURIComponent(redirectPath)}`
}

onMounted(async () => {
  if (route.query.sso_error) {
    error.value = String(route.query.sso_error)
  }

  if (route.query.sso_code) {
    isLoading.value = true
    try {
      const data = await request('/auth/sso-exchange', {
        method: 'POST',
        body: JSON.stringify({ code: String(route.query.sso_code) }),
        skipAuthRedirect: true
      })
      localStorage.setItem('jwt_token', data.token)
      localStorage.setItem('username', data.username)
      localStorage.setItem('is_admin', data.isAdmin)

      const target = typeof route.query.redirect === 'string' ? route.query.redirect : '/'
      router.replace(target)
      return
    } catch (e) {
      error.value = e.message || 'SSO login failed'
    } finally {
      isLoading.value = false
    }
  }

  try {
    const res = await request('/auth/providers', { skipAuthRedirect: true })
    authentikEnabled.value = !!res.authentikEnabled
  } catch {}
})
</script>

<template>
  <div class="min-h-screen flex items-center justify-center bg-zinc-950 text-zinc-300 font-mono relative overflow-hidden">
    <div class="absolute inset-0 opacity-5 pointer-events-none" style="background-image: linear-gradient(0deg, transparent 24%, rgba(16, 185, 129, .3) 25%, rgba(16, 185, 129, .3) 26%, transparent 27%, transparent 74%, rgba(16, 185, 129, .3) 75%, rgba(16, 185, 129, .3) 76%, transparent 77%, transparent), linear-gradient(90deg, transparent 24%, rgba(255, 255, 255, .3) 25%, rgba(255, 255, 255, .3) 26%, transparent 27%, transparent 74%, rgba(255, 255, 255, .3) 75%, rgba(255, 255, 255, .3) 76%, transparent 77%, transparent); background-size: 50px 50px;"></div>

    <div class="w-full max-w-md p-8 border border-zinc-800 bg-zinc-900/50 backdrop-blur-sm rounded shadow-[0_0_50px_rgba(16,185,129,0.05)]">
      <h1 class="text-2xl font-bold text-emerald-500 mb-6 tracking-widest flex items-center gap-2">
        <span class="animate-pulse">_</span>AUTH_GATEWAY
      </h1>

      <form @submit.prevent="handleLogin" class="space-y-4">
        <div>
          <label class="block text-xs text-zinc-500 mb-1 uppercase">Identity</label>
          <input v-model="username" type="text" class="w-full bg-zinc-950 border border-zinc-800 p-3 text-emerald-100 focus:border-emerald-500/50 outline-none transition" autofocus placeholder="username">
        </div>

        <div>
          <label class="block text-xs text-zinc-500 mb-1 uppercase">Secret</label>
          <input v-model="password" type="password" class="w-full bg-zinc-950 border border-zinc-800 p-3 text-emerald-100 focus:border-emerald-500/50 outline-none transition" placeholder="password">
        </div>

        <div v-if="error" class="text-red-500 text-xs border border-red-900/30 bg-red-900/10 p-2 break-words">
          {{ error }}
        </div>

        <button
          type="submit"
          :disabled="isLoading"
          class="w-full bg-emerald-900/20 border border-emerald-500/30 text-emerald-400 py-3 hover:bg-emerald-500 hover:text-zinc-950 transition font-bold tracking-wider flex justify-center"
        >
          <span v-if="isLoading" class="animate-spin mr-2">/</span>
          {{ isLoading ? 'VERIFYING...' : 'ENTER SYSTEM' }}
        </button>

        <!-- Кнопка входа через Authentik -->
        <button
          v-if="authentikEnabled"
          type="button"
          :disabled="isLoading"
          @click="loginWithAuthentik"
          class="w-full bg-amber-900/20 border border-amber-500/40 text-amber-400 py-3 hover:bg-amber-500 hover:text-zinc-950 transition font-bold tracking-wider flex items-center justify-center gap-2"
        >
          <span>🔐</span> ВОЙТИ ЧЕРЕЗ AUTHENTIK
        </button>

        <div class="text-center pt-4 border-t border-zinc-800 mt-4">
          <span class="text-xs text-zinc-600 mr-2">New user?</span>
          <router-link to="/register" class="text-xs text-emerald-500 hover:text-emerald-300 transition hover:underline underline-offset-4">
            CREATE IDENTITY >>
          </router-link>
        </div>
      </form>
    </div>
  </div>
</template>