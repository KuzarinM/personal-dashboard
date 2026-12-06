<script setup>
import { ref, onMounted, onUnmounted } from 'vue'

const props = defineProps({
  title: String,
  initialX: { type: Number, default: 100 },
  initialY: { type: Number, default: 100 },
  widthClass: { type: String, default: 'w-80' }
})

const emit = defineEmits(['close'])

const clampX = (x) => {
  if (typeof window === 'undefined') return x
  return Math.max(8, Math.min(x, Math.max(8, window.innerWidth - 320)))
}
const clampY = (y) => {
  if (typeof window === 'undefined') return y
  return Math.max(8, Math.min(y, Math.max(8, window.innerHeight - 120)))
}

const position = ref({ x: clampX(props.initialX), y: clampY(props.initialY) })
const isDragging = ref(false)
const dragOffset = ref({ x: 0, y: 0 })
const zIndex = ref(50)

const startDrag = (e) => {
  const clientX = e.touches ? e.touches[0].clientX : e.clientX
  const clientY = e.touches ? e.touches[0].clientY : e.clientY
  isDragging.value = true
  dragOffset.value = { x: clientX - position.value.x, y: clientY - position.value.y }
  window.addEventListener('mousemove', onDrag)
  window.addEventListener('mouseup', stopDrag)
  window.addEventListener('touchmove', onDrag, { passive: false })
  window.addEventListener('touchend', stopDrag)
}

const onDrag = (e) => {
  if (!isDragging.value) return
  if (e.cancelable) e.preventDefault()
  const clientX = e.touches ? e.touches[0].clientX : e.clientX
  const clientY = e.touches ? e.touches[0].clientY : e.clientY
  position.value = {
    x: Math.max(4, Math.min(clientX - dragOffset.value.x, window.innerWidth - 100)),
    y: Math.max(4, Math.min(clientY - dragOffset.value.y, window.innerHeight - 60))
  }
}

const stopDrag = () => {
  isDragging.value = false
  window.removeEventListener('mousemove', onDrag)
  window.removeEventListener('mouseup', stopDrag)
  window.removeEventListener('touchmove', onDrag)
  window.removeEventListener('touchend', stopDrag)
}

const handleResize = () => {
  position.value = { x: clampX(position.value.x), y: clampY(position.value.y) }
}

onMounted(() => window.addEventListener('resize', handleResize))
onUnmounted(() => {
  stopDrag()
  window.removeEventListener('resize', handleResize)
})
</script>

<template>
  <div
    class="fixed bg-zinc-950 border border-emerald-500/30 shadow-[0_0_50px_rgba(0,0,0,0.5)] rounded-sm overflow-hidden flex flex-col px-1 max-w-[calc(100vw-16px)]"
    :class="widthClass"
    :style="{ top: position.y + 'px', left: position.x + 'px', zIndex: zIndex }"
  >
    <div
      @mousedown="startDrag"
      @touchstart="startDrag"
      class="flex justify-between items-center p-2 border-b border-zinc-900 bg-zinc-900 cursor-move select-none active:bg-zinc-800 hover:text-emerald-400 transition-colors"
    >
      <span class="text-[10px] font-mono font-bold tracking-widest flex items-center gap-2 truncate">
        <span class="w-2 h-2 bg-emerald-500 rounded-full flex-shrink-0"></span>
        {{ title }}
      </span>
      <button @mousedown.stop @touchstart.stop @click="$emit('close')" class="text-zinc-600 hover:text-red-500 font-mono text-xs px-1 outline-none">×</button>
    </div>

    <div class="bg-zinc-950 max-h-[65vh] overflow-y-auto custom-scrollbar">
      <slot></slot>
    </div>
  </div>
</template>

<style scoped>
.custom-scrollbar::-webkit-scrollbar { width: 4px; }
.custom-scrollbar::-webkit-scrollbar-track { background: transparent; }
.custom-scrollbar::-webkit-scrollbar-thumb { background: #3f3f46; border-radius: 2px; }
</style>