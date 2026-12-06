// src/api.js
import router from './router'
import { markBackendUp, markBackendDown, registerSyncRequest } from '@/composables/useOfflineSync'

const BASE_URL = '/api'

export const request = async (endpoint, options = {}) => {
  const token = localStorage.getItem('jwt_token')

  const headers = {
    'Content-Type': 'application/json',
    ...options.headers
  }

  if (token) {
    headers['Authorization'] = `Bearer ${token}`
  }

  const config = {
    ...options,
    headers
  }

  try {
    const response = await fetch(`${BASE_URL}${endpoint}`, config)

    // Ошибки шлюза (502/503/504)
    if ([502, 503, 504].includes(response.status)) {
      markBackendDown()
      const err = new Error(`Service Unavailable (${response.status})`)
      err.isNetworkError = true
      throw err
    }

    // Если Vite dev-proxy или reverse-proxy не смог связаться с бэкендом, он часто отдаёт 500 без JSON
    if (response.status === 500) {
      const text = await response.text().catch(() => '')
      let parsed = null
      try { parsed = text ? JSON.parse(text) : null } catch {}

      if (!parsed || (!parsed.error && !parsed.message && !parsed.title)) {
        markBackendDown()
        const err = new Error('Proxy/Backend unreachable (500)')
        err.isNetworkError = true
        throw err
      }

      markBackendUp()
      throw new Error(parsed.message || parsed.error || parsed.title || 'Error 500')
    }

    if (response.status === 401) {
      markBackendUp()
      if (token) {
        localStorage.removeItem('jwt_token')
      }
      if (!options.skipAuthRedirect && router.currentRoute.value.name !== 'login') {
        router.push({ name: 'login', query: { redirect: router.currentRoute.value.fullPath } })
      }
      throw new Error('Unauthorized')
    }

    markBackendUp()

    if (!response.ok) {
      const errorData = await response.json().catch(() => ({}))
      throw new Error(errorData.message || errorData.error || `Error ${response.status}`)
    }

    if (response.status === 204) return true
    return await response.json()
  } catch (e) {
    if (e instanceof TypeError || e.name === 'TypeError' || e.name === 'AbortError') {
      markBackendDown()
      e.isNetworkError = true
    }
    throw e
  }
}

registerSyncRequest(request)