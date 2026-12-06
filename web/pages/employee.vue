<script setup lang="ts">
import { apiFetch } from '~/services/api'
import { useAuthStore } from '~/stores/auth'

type Attendance = { startedAt: string | null; endedAt: string | null; status: number | null; type?: string | number | null; grossSeconds: number; breakSeconds: number; netSeconds: number; breaks: Array<{ startedAt: string; endedAt: string | null }> }
type Task = { id: string; title: string; description: string | null; status: string; dueAt: string | null; estimatedMinutes: number; workOrderId: string | null }
type EmployeeOperation = { id: string; title: string; description: string | null; status: string; estimatedMinutes: number; assignedToMe: boolean }
type EmployeeWorkOrder = { id: string; orderNumber: string; title: string; status: string; priority: string; customerId: string; customerName: string | null; customerEmail: string | null; customerPhone: string | null; vehicleId: string; vehicle: string | null; description: string | null; customerComplaint: string | null; diagnosis: string | null; operations: EmployeeOperation[] }

const auth = useAuthStore()
const attendance = ref<Attendance | null>(null)
const tasks = ref<Task[]>([])
const workOrders = ref<EmployeeWorkOrder[]>([])
const currentSession = ref<any | null>(null)
const loading = ref(true)
const busy = ref(false)
const error = ref('')
const now = ref(Date.now())
const expandedOrders = ref<string[]>([])

const isClockedIn = computed(() => Boolean(attendance.value && !attendance.value.endedAt))
const isUebl = computed(() => attendance.value?.type === 'Uebl' || attendance.value?.type === 1)
const openBreak = computed(() => attendance.value?.breaks?.some(item => !item.endedAt) ?? false)
const elapsedSeconds = computed(() => {
  if (!attendance.value?.startedAt) return 0
  return Math.max(0, Math.floor((now.value - new Date(attendance.value.startedAt).getTime()) / 1000) - attendance.value.breakSeconds)
})

function formatDuration(seconds: number) {
  const hours = Math.floor(seconds / 3600).toString().padStart(2, '0')
  const minutes = Math.floor((seconds % 3600) / 60).toString().padStart(2, '0')
  const rest = Math.floor(seconds % 60).toString().padStart(2, '0')
  return `${hours}:${minutes}:${rest}`
}

async function load() {
  loading.value = true
  try {
    const [current, ownTasks, ownWorkOrders, session] = await Promise.all([
      apiFetch<Attendance | null>('/attendance/current'),
      apiFetch<Task[]>('/tasks?assignedToMe=true'),
      apiFetch<EmployeeWorkOrder[]>('/work-orders/me'),
      apiFetch<any | null>('/work-sessions/current'),
    ])
    attendance.value = current
    tasks.value = ownTasks.filter(task => !['Completed', 'Cancelled'].includes(task.status)).slice(0, 8)
    workOrders.value = ownWorkOrders
    currentSession.value = session
  } catch (e: any) { error.value = e.message || 'Daten konnten nicht geladen werden.' } finally { loading.value = false }
}

async function attendanceAction(path: string, type?: 'Regular' | 'Uebl') {
  busy.value = true; error.value = ''
  try { await apiFetch(path, { method: 'POST', body: type ? { type } : {} }); await load() } catch (e: any) { error.value = e.message || 'Aktion konnte nicht ausgeführt werden.' } finally { busy.value = false }
}

async function startWork(order: EmployeeWorkOrder, operation?: EmployeeOperation) {
  busy.value = true; error.value = ''
  try { await apiFetch('/work-sessions/start', { method: 'POST', body: { workOrderId: order.id, operationId: operation?.id || null, taskId: null, billable: true, description: operation?.title || order.title } }); await load() } catch (e: any) { error.value = e.message || 'Arbeitszeit konnte nicht gestartet werden.' } finally { busy.value = false }
}

async function stopWork() {
  if (!currentSession.value) return
  busy.value = true; error.value = ''
  try { await apiFetch(`/work-sessions/${currentSession.value.id}/stop`, { method: 'POST' }); await load() } catch (e: any) { error.value = e.message || 'Arbeitszeit konnte nicht beendet werden.' } finally { busy.value = false }
}

async function completeTask(task: Task) {
  busy.value = true; error.value = ''
  try { await apiFetch(`/tasks/${task.id}/status`, { method: 'POST', body: { status: 'Completed' } }); await load() } catch (e: any) { error.value = e.message || 'Aufgabe konnte nicht aktualisiert werden.' } finally { busy.value = false }
}

function toggleOrder(orderId: string) {
  expandedOrders.value = expandedOrders.value.includes(orderId) ? expandedOrders.value.filter(id => id !== orderId) : [...expandedOrders.value, orderId]
}

const clock = setInterval(() => { now.value = Date.now() }, 1000)
onBeforeUnmount(() => clearInterval(clock))
onMounted(load)
</script>

<template><BackofficeFrame>
  <main class="employee-page">
    <section class="employee-content">
      <div class="welcome"><p class="eyebrow">Mitarbeiterbereich</p><h1>Hallo {{ auth.me?.displayName?.split(' ')[0] || 'Team' }}.</h1><p>Hier findest du deine Arbeitszeit und deine Aufgaben.</p></div>
      <p v-if="error" class="error">{{ error }}</p>
      <section class="attendance-card">
        <div><p class="eyebrow">Arbeitszeit</p><h2>{{ isClockedIn ? (isUebl ? 'ÜBL läuft' : 'Eingestempelt') : 'Nicht eingestempelt' }}</h2><p v-if="attendance?.startedAt">Seit {{ new Date(attendance.startedAt).toLocaleTimeString('de-DE', { hour: '2-digit', minute: '2-digit' }) }} Uhr · {{ isUebl ? 'Überbetriebliche Ausbildung' : 'Werkstatt' }}</p></div>
        <strong class="timer">{{ formatDuration(isClockedIn ? elapsedSeconds : 0) }}</strong>
        <div class="actions">
          <template v-if="!isClockedIn">
            <button class="primary" :disabled="busy" @click="attendanceAction('/attendance/clock-in', 'Regular')">Arbeitszeit starten</button>
            <button class="secondary" :disabled="busy || !!currentSession" @click="attendanceAction('/attendance/clock-in', 'Uebl')">ÜBL starten</button>
          </template>
          <template v-else>
            <button class="secondary" :disabled="busy" @click="attendanceAction(openBreak ? '/attendance/breaks/end' : '/attendance/breaks/start')">{{ openBreak ? 'Pause beenden' : 'Pause starten' }}</button>
            <button class="danger" :disabled="busy || openBreak" @click="attendanceAction('/attendance/clock-out')">{{ isUebl ? 'ÜBL beenden' : 'Ausstempeln' }}</button>
          </template>
        </div>
      </section>
      <section class="tasks-card work-orders-card"><div class="section-heading"><div><p class="eyebrow">Werkstatt</p><h2>Meine Aufträge</h2></div><span>{{ workOrders.length }}</span></div><p v-if="loading">Aufträge werden geladen…</p><p v-else-if="!workOrders.length" class="empty">Dir sind aktuell keine Werkstattaufträge zugewiesen.</p><div v-else class="assigned-orders"><article v-for="workOrder in workOrders" :key="workOrder.id" class="assigned-order"><div class="order-heading"><div><strong>{{ workOrder.orderNumber }} · {{ workOrder.title }}</strong><p>{{ workOrder.customerName || 'Ohne Kunde' }} · {{ workOrder.vehicle || 'Ohne Fahrzeug' }}</p></div><span class="order-status">{{ workOrder.status }}</span></div><div v-for="operation in workOrder.operations" :key="operation.id" class="assigned-operation"><div><strong>{{ operation.title }}</strong><small>{{ operation.estimatedMinutes }} Minuten · {{ operation.assignedToMe ? 'Dir zugewiesen' : 'Auftrag zugewiesen' }}</small></div><button v-if="currentSession?.operationId !== operation.id && !currentSession" class="secondary small-button" :disabled="busy || !operation.assignedToMe" @click="startWork(workOrder, operation)">Zeit starten</button><button v-else-if="currentSession?.operationId === operation.id" class="danger small-button" :disabled="busy" @click="stopWork">Zeit stoppen</button></div><button v-if="!workOrder.operations.length && !currentSession" class="primary start-order" :disabled="busy" @click="startWork(workOrder)">Auftragszeit starten</button></article></div></section><section class="tasks-card"><div class="section-heading"><div><p class="eyebrow">Meine Aufgaben</p><h2>To-dos</h2></div><span>{{ tasks.length }}</span></div><p v-if="loading">Aufgaben werden geladen…</p><p v-else-if="!tasks.length" class="empty">Du hast aktuell keine offenen Aufgaben.</p><ul v-else><li v-for="task in tasks" :key="task.id"><div><strong>{{ task.title }}</strong><p>{{ task.description || 'Keine Beschreibung' }}</p><small v-if="task.workOrderId">Teil eines Werkstattauftrags</small></div><time v-if="task.dueAt">{{ new Date(task.dueAt).toLocaleDateString('de-DE') }}</time><button class="complete-task" :disabled="busy" @click="completeTask(task)">Erledigt</button></li></ul></section>
      <section v-if="workOrders.length" class="tasks-card order-details-card"><div class="section-heading"><div><p class="eyebrow">Auftragskontext</p><h2>Kunden- und Arbeitsinformationen</h2></div></div><div class="employee-order-detail" v-for="workOrder in workOrders" :key="`detail-${workOrder.id}`"><div class="detail-heading"><strong>{{ workOrder.orderNumber }} · {{ workOrder.title }}</strong><span>{{ workOrder.vehicle || 'Kein Fahrzeug' }}</span></div><div class="detail-grid"><div><small>Kunde</small><strong>{{ workOrder.customerName || 'Ohne Kunde' }}</strong><a v-if="workOrder.customerPhone" :href="`tel:${workOrder.customerPhone}`">☎ {{ workOrder.customerPhone }}</a><a v-if="workOrder.customerEmail" :href="`mailto:${workOrder.customerEmail}`">✉ {{ workOrder.customerEmail }}</a></div><div><small>Beanstandung</small><p>{{ workOrder.customerComplaint || 'Keine Beanstandung hinterlegt.' }}</p></div><div><small>Arbeitsumfang</small><p>{{ workOrder.description || 'Keine zusätzliche Beschreibung.' }}</p></div><div v-if="workOrder.diagnosis"><small>Diagnose / Befund</small><p>{{ workOrder.diagnosis }}</p></div></div><div class="detail-operations"><div v-for="operation in workOrder.operations" :key="`detail-operation-${operation.id}`"><strong>{{ operation.title }}</strong><span>{{ operation.description || 'Keine Zusatzinformation' }}</span></div></div></div></section>
    </section>
  </main>
</BackofficeFrame></template>

<style scoped lang="scss">
.employee-page{min-height:100vh;background:#f6f8f9;color:#20303a}.employee-header{height:70px;padding:0 clamp(20px,5vw,72px);display:flex;align-items:center;justify-content:space-between;background:#fff;border-bottom:1px solid #e5eaec}.employee-header>div,.header-actions{display:flex;align-items:center;gap:14px}.brand-mark{display:grid;place-items:center;width:30px;height:30px;border-radius:9px;background:#146f73;color:#fff;font-weight:800}.brand-name{font-size:20px;font-weight:800}.brand-name span{color:#a2adb5;font-weight:500}.header-actions{font-size:13px;color:#6d7b84}.logout-button{border:0;background:none;color:#146f73;cursor:pointer}.employee-content{width:min(920px,calc(100% - 40px));margin:48px auto}.eyebrow{margin:0 0 7px;text-transform:uppercase;letter-spacing:.12em;font-size:11px;font-weight:800;color:#75838c}.welcome h1{margin:0;font-size:34px}.welcome>p:last-child{color:#71808a}.attendance-card,.tasks-card{margin-top:28px;padding:28px;border:1px solid #e1e7e9;border-radius:16px;background:#fff;box-shadow:0 12px 30px #25323b08}.attendance-card{display:grid;grid-template-columns:1fr auto;gap:20px;align-items:center}.attendance-card h2,.tasks-card h2{margin:0 0 6px}.attendance-card p:not(.eyebrow){margin:0;color:#71808a}.timer{font-size:34px;font-variant-numeric:tabular-nums;color:#146f73}.actions{grid-column:1/-1;display:flex;gap:10px}.actions button{border:0;border-radius:8px;padding:12px 18px;font-weight:700;cursor:pointer}.actions button:disabled{opacity:.5;cursor:not-allowed}.primary{background:#146f73;color:#fff}.secondary{background:#e5f1f0;color:#146f73}.danger{background:#fae9e5;color:#a94d3b}.section-heading{display:flex;align-items:center;justify-content:space-between}.section-heading>span{display:grid;place-items:center;width:32px;height:32px;border-radius:50%;background:#edf4f3;color:#146f73;font-weight:800}.tasks-card ul{list-style:none;padding:0;margin:20px 0 0}.tasks-card li{display:flex;justify-content:space-between;gap:20px;padding:16px 0;border-top:1px solid #edf0f1}.tasks-card li p{margin:5px 0 0;color:#71808a;font-size:13px}.tasks-card time{color:#71808a;font-size:13px;white-space:nowrap}.assigned-orders{display:grid;gap:12px;margin-top:18px}.assigned-order{border:1px solid #e6edef;border-radius:11px;padding:16px}.order-heading{display:flex;justify-content:space-between;gap:15px}.order-heading p{margin:5px 0 0;color:#71808a;font-size:12px}.order-status{font-size:10px;color:#146f73;background:#e5f1f0;border-radius:20px;padding:6px 9px;white-space:nowrap;height:max-content}.assigned-operation{display:flex;align-items:center;justify-content:space-between;gap:15px;border-top:1px solid #edf0f1;margin-top:13px;padding-top:13px}.assigned-operation small{display:block;color:#89969c;font-size:11px;margin-top:4px}.small-button{border:0;border-radius:7px;padding:9px 11px;font-size:10px;font-weight:800;white-space:nowrap}.start-order{border:0;border-radius:7px;padding:10px 12px;margin-top:14px;font-weight:800}.empty,.error{padding:14px;border-radius:8px}.empty{background:#f7f9fa;color:#71808a}.error{background:#fff0ed;color:#a94d3b}@media(max-width:600px){.employee-header{padding:0 20px}.header-actions>span{display:none}.employee-content{margin:30px auto}.attendance-card{grid-template-columns:1fr}.timer{font-size:29px}.actions{flex-wrap:wrap}.actions button{flex:1}.order-heading,.assigned-operation{align-items:flex-start;flex-direction:column}.small-button{width:100%}}
.complete-task{border:0;border-radius:7px;padding:9px 11px;background:#e5f1e9;color:#28734f;font-size:10px;font-weight:800;white-space:nowrap;cursor:pointer}.complete-task:disabled{opacity:.55;cursor:not-allowed}.tasks-card li small{display:block;margin-top:6px;color:#146f73;font-size:10px}.order-details-card{padding-bottom:20px}.employee-order-detail{padding:18px 0;border-top:1px solid #edf0f1}.detail-heading{display:flex;justify-content:space-between;gap:15px}.detail-heading>span{color:#71808a;font-size:11px}.detail-grid{display:grid;grid-template-columns:repeat(2,1fr);gap:16px;margin-top:16px}.detail-grid small{display:block;margin-bottom:6px;color:#75838c;font-size:10px;font-weight:800;text-transform:uppercase;letter-spacing:.08em}.detail-grid p{margin:0;color:#566770;font-size:12px;line-height:1.45}.detail-grid a{display:block;margin-top:6px;color:#146f73;font-size:11px;text-decoration:none}.detail-operations{display:grid;gap:8px;margin-top:16px}.detail-operations>div{display:flex;justify-content:space-between;gap:15px;padding:10px 12px;background:#f7faf9;border-radius:8px}.detail-operations span{color:#71808a;font-size:11px;text-align:right}@media(max-width:600px){.detail-grid{grid-template-columns:1fr}.detail-heading,.detail-operations>div{align-items:flex-start;flex-direction:column}.detail-operations span{text-align:left}}
</style>
