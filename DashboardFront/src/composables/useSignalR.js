import { ref } from 'vue'
import { HubConnectionBuilder, HubConnectionState, LogLevel } from '@microsoft/signalr'
import { setSignalRState, flushOutbox } from '@/composables/useOfflineSync'

const connection = ref(null)
const isConnected = ref(false)
const listeners = new Map() // Map<string, Set<Function>>
let currentDashboardId = null
let retryTimer = null

export function useSignalR() {
  const start = async (dashboardId) => {
    const targetDashId = dashboardId?.toString()
    if (
      connection.value &&
      currentDashboardId === targetDashId &&
      (connection.value.state === HubConnectionState.Connected ||
       connection.value.state === HubConnectionState.Connecting ||
       connection.value.state === HubConnectionState.Reconnecting)
    ) {
      return
    }

    if (connection.value) {
      await stop()
    }

    clearTimeout(retryTimer)
    currentDashboardId = targetDashId

    const hub = new HubConnectionBuilder()
      .withUrl('/api/hub/notifications', {
        accessTokenFactory: () => localStorage.getItem('jwt_token') || ''
      })
      .withAutomaticReconnect([0, 2000, 5000, 10000, 30000])
      .configureLogging(LogLevel.Warning)
      .build()

    connection.value = hub

    hub.on('InvalidateData', (target) => {
      console.log(`[SignalR] Update Signal: ${target}`)
      triggerListeners(target)
    })

    hub.on('ReceiveReminder', (data) => {
      if (data && data.message) {
        triggerListeners('alarm', data)
      }
    })

    hub.onreconnecting(() => {
      console.log('[SignalR] Connection lost. Reconnecting...')
      isConnected.value = false
      setSignalRState(false, true)
    })

    hub.onreconnected(async (connectionId) => {
      console.log(`[SignalR] Reconnected! ID: ${connectionId}`)
      isConnected.value = true
      setSignalRState(true, true)

      try {
        await hub.invoke('JoinDashboard', targetDashId)
      } catch (e) {
        console.warn('[SignalR] Failed to re-join group:', e)
      }

      // Сначала сбрасываем оффлайн-очередь, затем тихо обновляем виджеты (БЕЗ 'alarm'!)
      await flushOutbox()
      refreshDataTargetsOnReconnect()
    })

    hub.onclose(() => {
      console.log('[SignalR] Connection permanently closed.')
      isConnected.value = false
      setSignalRState(false, true)

      if (currentDashboardId === targetDashId) {
        clearTimeout(retryTimer)
        retryTimer = setTimeout(() => {
          if (currentDashboardId === targetDashId) {
            start(dashboardId)
          }
        }, 5000)
      }
    })

    try {
      await hub.start()
      await hub.invoke('JoinDashboard', targetDashId)
      isConnected.value = true
      setSignalRState(true, true)
      console.log(`[SignalR] Connected to Dash #${targetDashId}`)
      await flushOutbox()
    } catch (e) {
      console.error('[SignalR] Connection Failed:', e)
      isConnected.value = false
      setSignalRState(false, true)

      clearTimeout(retryTimer)
      retryTimer = setTimeout(() => {
        if (currentDashboardId === targetDashId) {
          start(dashboardId)
        }
      }, 5000)
    }
  }

  const stop = async () => {
    clearTimeout(retryTimer)
    currentDashboardId = null
    if (connection.value) {
      const old = connection.value
      connection.value = null
      try { await old.stop() } catch {}
    }
    isConnected.value = false
    setSignalRState(false, false)
  }

  const refreshDataTargetsOnReconnect = () => {
    // Обновляем данные виджетов и дашборда единым тихим сигналом — НЕ трогаем 'alarm' и не дублируем loadData
    const safeTargets = [
      'reconnect_dashboard',
      'telegram',
      'email',
      'monitoring',
      'userstatus',
      'calendar',
      'dnd_character',
      'dnd_catalog',
      'redmine',
      'timetracking'
    ]
    safeTargets.forEach(t => triggerListeners(t))
  }

  const triggerListeners = (event, data = null) => {
    if (listeners.has(event)) {
      listeners.get(event).forEach(cb => cb(data))
    }
    if (listeners.has('*')) {
      listeners.get('*').forEach(cb => cb(event, data))
    }
  }

  const on = (event, callback) => {
    if (!listeners.has(event)) listeners.set(event, new Set())
    listeners.get(event).add(callback)
  }

  const off = (event, callback) => {
    if (listeners.has(event)) {
      listeners.get(event).delete(callback)
    }
  }

  return { start, stop, on, off, isConnected }
}