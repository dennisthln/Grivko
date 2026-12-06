<script setup lang="ts">
import { DatePicker } from 'v-calendar'
import 'v-calendar/style.css'

const props = defineProps<{ from: string; to: string }>()
const emit = defineEmits<{ 'update:from': [value: string]; 'update:to': [value: string]; apply: [] }>()
const open = ref(false)
const parseDate = (value: string) => value ? new Date(`${value}T12:00:00`) : new Date()
const dateKey = (value: Date) => `${value.getFullYear()}-${String(value.getMonth() + 1).padStart(2, '0')}-${String(value.getDate()).padStart(2, '0')}`
const calendarRange = ref({ start: parseDate(props.from), end: parseDate(props.to) })
const formatDate = (value: string) => value ? new Date(`${value}T12:00:00`).toLocaleDateString('de-DE', { day: '2-digit', month: 'short', year: 'numeric' }) : 'Zeitraum wählen'
const todayKey = () => dateKey(new Date())
const monthStart = () => { const value = new Date(); return dateKey(new Date(value.getFullYear(), value.getMonth(), 1)) }
const thisMonday = () => { const value = new Date(); const day = value.getDay() || 7; value.setDate(value.getDate() - day + 1); return dateKey(value) }
const previousMonday = () => { const value = new Date(); const day = value.getDay() || 7; value.setDate(value.getDate() - day - 6); return dateKey(value) }
function setRange(from: string, to: string) { calendarRange.value = { start: parseDate(from), end: parseDate(to) }; open.value = false }
function apply() { if (calendarRange.value.start && calendarRange.value.end) { emit('update:from', dateKey(calendarRange.value.start)); emit('update:to', dateKey(calendarRange.value.end)); emit('apply'); open.value = false } }
watch(calendarRange, value => { if (value?.start && value?.end) apply() }, { deep: true })
watch(() => [props.from, props.to], ([from, to]) => { if (from && to && (dateKey(calendarRange.value.start) !== from || dateKey(calendarRange.value.end) !== to)) calendarRange.value = { start: parseDate(from), end: parseDate(to) } })
function closeOnOutside() { open.value = false }
onMounted(() => document.addEventListener('click', closeOnOutside))
onBeforeUnmount(() => document.removeEventListener('click', closeOnOutside))
</script>

<template>
  <div class="range-picker" @click.stop>
    <button type="button" class="range-trigger" :aria-expanded="open" @click="open = !open"><span class="range-icon"><UiIcon name="calendar" :size="14" :stroke-width="2.2" /></span><span><small>Zeitraum</small><strong>{{ formatDate(from) }} – {{ formatDate(to) }}</strong></span><span class="range-chevron">⌄</span></button>
    <div v-if="open" class="range-popover">
      <div class="popover-head"><div><span class="eyebrow">Zeitraum auswählen</span><h3>Arbeitszeit anzeigen</h3></div><button type="button" class="close" aria-label="Schließen" @click="open = false">×</button></div>
      <DatePicker v-model.range="calendarRange" mode="date" locale="de-DE" :columns="1" is-required />
      <div class="quick-ranges"><span>Schnellauswahl</span><button type="button" @click="setRange(monthStart(), todayKey())">Dieser Monat</button><button type="button" @click="setRange(thisMonday(), todayKey())">Diese Woche</button><button type="button" @click="setRange(previousMonday(), thisMonday())">Letzte Woche</button></div>
      <div class="popover-footer"><span>{{ formatDate(from) }} – {{ formatDate(to) }}</span><button type="button" class="apply" @click="apply">Zeitraum anwenden</button></div>
    </div>
  </div>
</template>

<style scoped lang="scss">
.range-picker{position:relative;min-width:235px}.range-trigger{display:flex;align-items:center;gap:8px;width:100%;height:40px;padding:0 10px;border:1px solid #dce5e7;border-radius:8px;background:#fff;color:#1d3038;text-align:left;cursor:pointer}.range-trigger:hover{border-color:#94bdbd;box-shadow:0 4px 12px rgba(20,111,115,.08)}.range-icon{display:grid;place-items:center;width:24px;height:24px;border-radius:6px;background:#e6f1f1;color:#146f73;font-size:11px}.range-trigger span:nth-child(2){min-width:0;flex:1}.range-trigger small,.range-trigger strong{display:block}.range-trigger small{margin-bottom:2px;color:#93a0a6;font-size:7px;font-weight:800;letter-spacing:.1em;text-transform:uppercase}.range-trigger strong{overflow:hidden;color:#344850;font-size:10px;text-overflow:ellipsis;white-space:nowrap}.range-chevron{color:#7d8c92;font-size:15px}.range-popover{position:absolute;z-index:20;top:calc(100% + 6px);right:0;width:min(370px,calc(100vw - 24px));padding:12px;border:1px solid #e1e9ea;border-radius:11px;background:#fff;box-shadow:0 16px 35px rgba(28,49,56,.15)}.popover-head{display:flex;justify-content:space-between;gap:12px;align-items:start;margin-bottom:7px}.eyebrow{display:block;color:#98a4aa;font-size:8px;font-weight:850;letter-spacing:.13em;text-transform:uppercase}.popover-head h3{margin:4px 0 0;color:#1d3038;font-size:14px;letter-spacing:-.03em}.close{border:0;background:none;color:#8a999e;font-size:19px;line-height:1;cursor:pointer}.quick-ranges{display:flex;flex-wrap:wrap;gap:5px;margin-top:8px;padding-top:8px;border-top:1px solid #eef2f3}.quick-ranges span{width:100%;margin-bottom:0;color:#98a4aa;font-size:8px;font-weight:800;letter-spacing:.1em;text-transform:uppercase}.quick-ranges button{padding:6px 8px;border:1px solid #dce5e7;border-radius:5px;background:#f9fbfb;color:#4f646b;font-size:9px;font-weight:750;cursor:pointer}.quick-ranges button:hover{border-color:#9cc6c7;background:#eaf4f4;color:#146f73}.popover-footer{display:flex;align-items:center;justify-content:space-between;gap:8px;margin-top:9px;padding-top:8px;border-top:1px solid #eef2f3;color:#849297;font-size:9px}.apply{border:0;border-radius:6px;background:#146f73;color:#fff;padding:7px 9px;font-size:9px;font-weight:800;cursor:pointer}:deep(.vc-container){border:0;width:100%;font-family:inherit}:deep(.vc-header){padding:6px 4px 5px}:deep(.vc-title){color:#1d3038;font-size:11px}:deep(.vc-weekday){color:#94a2a8;font-size:8px}:deep(.vc-day-content){width:27px;height:27px;font-size:9px}:deep(.vc-day-layer){padding:1px 0}:deep(.vc-arrows-container){padding:0 3px}:deep(.vc-highlight){background:#dceeee}:deep(.vc-highlight-content){color:#146f73}@media(max-width:720px){.range-picker{width:100%}.range-popover{left:0;right:auto;width:min(350px,calc(100vw - 24px))}.popover-footer{align-items:stretch;flex-direction:column}.apply{width:100%}}
</style>
