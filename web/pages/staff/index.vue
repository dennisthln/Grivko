<script setup lang="ts">
import { apiFetch } from '~/services/api'
import { useAuthStore } from '~/stores/auth'

type Employee = {
  id: string; firstName: string; lastName: string; employeeNumber: string; phone: string | null
  jobTitle: string | null; status: 'Active' | 'Inactive' | 'OnLeave'; weeklyTargetHours: number; employmentStartDate: string
  employmentEndDate: string | null; workScheduleType: 'Daily' | 'Weekly' | 'Monthly'; workScheduleHours: number
  locationName: string | null
}
const auth = useAuthStore()
const employees = ref<Employee[]>([])
const loading = ref(true)
const error = ref('')
const search = ref('')
const statusFilter = ref('')
const savingId = ref<string | null>(null)
const actionError = ref('')
const canManage = computed(() => Boolean(auth.me?.permissions.includes('employees.manage') || auth.me?.roles.some(role => role.toLowerCase() === 'owner / administrator')))
const statusOptions = [
  { value: '', label: 'Alle Status' },
  { value: 'Active', label: 'Aktiv' },
  { value: 'OnLeave', label: 'Beurlaubt' },
  { value: 'Inactive', label: 'Inaktiv' },
]
const statusInfo = (status: Employee['status']) => status === 'Active'
  ? { label: 'Aktiv', className: 'active' }
  : status === 'OnLeave' ? { label: 'Beurlaubt', className: 'leave' } : { label: 'Inaktiv', className: 'inactive' }
const nextStatus = (status: Employee['status']): Employee['status'] => status === 'Active' ? 'OnLeave' : status === 'OnLeave' ? 'Inactive' : 'Active'
const nextStatusLabel = (status: Employee['status']) => status === 'Active' ? 'Beurlauben' : status === 'OnLeave' ? 'Inaktiv setzen' : 'Aktivieren'

async function load() {
  loading.value = true
  error.value = ''
  const params = new URLSearchParams()
  if (search.value.trim()) params.set('search', search.value.trim())
  if (statusFilter.value) params.set('status', statusFilter.value)
  const query = params.toString()
  try {
    employees.value = await apiFetch<Employee[]>(`/employees${query ? `?${query}` : ''}`)
  } catch (e: any) {
    error.value = e.message || 'Mitarbeitende konnten nicht geladen werden.'
  } finally { loading.value = false }
}
let searchTimer: ReturnType<typeof setTimeout> | undefined
watch([search, statusFilter], () => {
  if (searchTimer) clearTimeout(searchTimer)
  searchTimer = setTimeout(load, 250)
})
onMounted(async () => { try { await auth.loadMe() } catch {} await load() })
onBeforeUnmount(() => { if (searchTimer) clearTimeout(searchTimer) })

async function changeStatus(employee: Employee) {
  if (!canManage.value || savingId.value) return
  savingId.value = employee.id; actionError.value = ''
  try {
    await apiFetch(`/employees/${employee.id}`, { method: 'PATCH', body: { status: nextStatus(employee.status) } })
    await load()
  } catch (e: any) { actionError.value = e.message || 'Status konnte nicht geändert werden.' }
  finally { savingId.value = null }
}
</script>

<template>
  <BackofficeFrame>
    <header class="page-head">
      <div><span class="kicker">Personalverwaltung</span><h1>Mitarbeitende</h1><p>Personal- und Beschäftigungsdaten im Überblick.</p></div>
      <NuxtLink v-if="canManage" to="/staff/new" class="primary">＋ Mitarbeitende anlegen</NuxtLink>
    </header>
    <section class="toolbar" aria-label="Mitarbeitende filtern">
      <label class="search"><span class="sr-only">Name oder Personalnummer suchen</span><input v-model="search" type="search" placeholder="Name oder Personalnummer suchen…"></label>
      <label><span class="sr-only">Status filtern</span><select v-model="statusFilter"><option v-for="option in statusOptions" :key="option.value" :value="option.value">{{ option.label }}</option></select></label>
      <button class="outline" type="button" :disabled="loading" @click="load">{{ loading ? 'Lädt…' : '↻ Aktualisieren' }}</button>
    </section>
    <p v-if="actionError" class="notice error" role="alert">{{ actionError }}</p>
    <p v-if="error" class="notice error" role="alert">{{ error }} <button type="button" @click="load">Erneut versuchen</button></p>
    <section class="panel" aria-label="Personalübersicht">
      <div class="table-scroll">
        <table>
          <thead><tr><th>Mitarbeitende</th><th>Status</th><th>Funktion</th><th>Standort</th><th>Beschäftigung</th><th>Wochenziel</th><th><span class="sr-only">Aktionen</span></th></tr></thead>
          <tbody>
            <tr v-if="loading"><td colspan="7" class="empty">Mitarbeitende werden geladen…</td></tr>
            <tr v-else-if="!employees.length"><td colspan="7" class="empty">{{ search || statusFilter ? 'Keine passenden Mitarbeitenden gefunden.' : 'Noch keine Mitarbeitenden angelegt.' }}</td></tr>
            <tr v-for="employee in employees" v-else :key="employee.id">
              <td><span class="identity"><i>{{ employee.firstName?.[0] }}{{ employee.lastName?.[0] }}</i><span><b>{{ employee.firstName }} {{ employee.lastName }}</b><small>{{ employee.employeeNumber }}<template v-if="employee.phone"> · {{ employee.phone }}</template></small></span></span></td>
              <td><span class="badge" :class="statusInfo(employee.status).className">{{ statusInfo(employee.status).label }}</span></td>
              <td>{{ employee.jobTitle || '—' }}</td><td>{{ employee.locationName || 'Kein Standort' }}</td>
              <td>{{ employee.employmentStartDate || '—' }}<small v-if="employee.employmentEndDate" class="subline">bis {{ employee.employmentEndDate }}</small></td>
              <td>{{ employee.weeklyTargetHours }} h</td>
              <td><div class="actions"><NuxtLink :to="`/staff/${employee.id}`" class="action-link">Akte öffnen</NuxtLink><button v-if="canManage" type="button" class="status-action" :disabled="savingId === employee.id" @click="changeStatus(employee)">{{ savingId === employee.id ? 'Speichert…' : nextStatusLabel(employee.status) }}</button></div></td>
            </tr>
          </tbody>
        </table>
      </div>
      <div class="mobile-list">
        <p v-if="loading" class="empty">Mitarbeitende werden geladen…</p>
        <p v-else-if="!employees.length" class="empty">{{ search || statusFilter ? 'Keine passenden Mitarbeitenden gefunden.' : 'Noch keine Mitarbeitenden angelegt.' }}</p>
        <article v-for="employee in employees" :key="employee.id" class="employee-card">
          <div class="card-head"><span class="identity"><i>{{ employee.firstName?.[0] }}{{ employee.lastName?.[0] }}</i><span><b>{{ employee.firstName }} {{ employee.lastName }}</b><small>{{ employee.employeeNumber }}</small></span></span><span class="badge" :class="statusInfo(employee.status).className">{{ statusInfo(employee.status).label }}</span></div>
          <dl><div><dt>Funktion</dt><dd>{{ employee.jobTitle || '—' }}</dd></div><div><dt>Standort</dt><dd>{{ employee.locationName || 'Kein Standort' }}</dd></div><div><dt>Telefon</dt><dd>{{ employee.phone || '—' }}</dd></div><div><dt>Eintritt</dt><dd>{{ employee.employmentStartDate || '—' }}</dd></div><div><dt>Wochenziel</dt><dd>{{ employee.weeklyTargetHours }} h</dd></div></dl>
          <div class="card-actions"><NuxtLink :to="`/staff/${employee.id}`" class="primary secondary">Akte öffnen</NuxtLink><button v-if="canManage" type="button" class="outline" :disabled="savingId === employee.id" @click="changeStatus(employee)">{{ savingId === employee.id ? 'Speichert…' : nextStatusLabel(employee.status) }}</button></div>
        </article>
      </div>
    </section>
  </BackofficeFrame>
</template>

<style scoped lang="scss">
.page-head{display:flex;justify-content:space-between;align-items:end;gap:18px;margin-bottom:24px}.kicker{font-size:10px;letter-spacing:.13em;text-transform:uppercase;color:#96a2a8;font-weight:850}.page-head h1{font-size:26px;margin:8px 0 7px;letter-spacing:-.04em}.page-head p{margin:0;color:#7c8990;font-size:12px}.primary{display:inline-flex;align-items:center;justify-content:center;min-height:44px;background:#146f73;color:#fff;border:0;border-radius:7px;padding:10px 15px;font-size:12px;font-weight:800;text-decoration:none;cursor:pointer}.toolbar{display:flex;gap:10px;margin-bottom:16px}.toolbar .search{flex:1}.toolbar input,.toolbar select,.outline{width:100%;min-height:44px;background:#fff;border:1px solid #dfe6e8;border-radius:7px;padding:10px 12px;color:#4e5c64;font:inherit;font-size:12px}.outline{width:auto;font-weight:750;cursor:pointer}.outline:disabled,.status-action:disabled{opacity:.55;cursor:wait}.panel{background:#fff;border:1px solid #e6ebed;border-radius:10px;overflow:hidden}.table-scroll{overflow-x:auto}table{width:100%;border-collapse:collapse;text-align:left;min-width:880px}th{background:#fbfcfc;color:#89969b;font-size:10px;letter-spacing:.08em;text-transform:uppercase;padding:14px 16px}td{border-top:1px solid #eef1f2;padding:14px 16px;color:#53636a;font-size:12px;vertical-align:middle}td small,.identity small,.subline{display:block;color:#89969b;font-size:11px;margin-top:4px}.identity{display:flex;align-items:center;gap:10px;min-width:190px}.identity i{flex:none;width:38px;height:38px;border-radius:50%;background:#e0eeee;color:#146f73;display:grid;place-items:center;font-size:12px;font-style:normal;font-weight:850}.identity b{color:#34464e;font-size:12px}.badge{display:inline-flex;align-items:center;min-height:25px;padding:4px 9px;border-radius:6px;font-size:11px;font-style:normal;font-weight:800;white-space:nowrap}.badge.active{background:#e5f3eb;color:#357653}.badge.leave{background:#fff2d6;color:#805d15}.badge.inactive{background:#f1f2f3;color:#69767c}.actions{display:flex;align-items:center;gap:10px}.action-link,.status-action{display:inline-flex;align-items:center;min-height:40px;color:#146f73;font-size:11px;font-weight:800;text-decoration:none;white-space:nowrap}.status-action{border:0;background:transparent;padding:0;color:#9a5c47;cursor:pointer}.empty{text-align:center;padding:30px;color:#87949a;font-size:12px}.notice{padding:12px 14px;border-radius:8px;margin:0 0 12px;font-size:12px}.notice.error{background:#fff1ee;color:#a64e40}.notice button{border:0;background:none;color:inherit;text-decoration:underline;font-weight:800;cursor:pointer}.mobile-list{display:none}.employee-card dl{display:grid;grid-template-columns:1fr 1fr;gap:12px;margin:18px 0}.employee-card dl div{min-width:0}.employee-card dt{color:#829096;font-size:10px;margin-bottom:4px}.employee-card dd{margin:0;color:#394b53;font-size:12px;font-weight:700;overflow-wrap:anywhere}.card-head{display:flex;align-items:center;justify-content:space-between;gap:8px}.card-actions{display:flex;gap:9px}.secondary{flex:1}.sr-only{position:absolute;width:1px;height:1px;padding:0;margin:-1px;overflow:hidden;clip:rect(0,0,0,0);white-space:nowrap;border:0}@media(max-width:850px){.table-scroll{display:none}.mobile-list{display:grid;gap:12px;padding:12px}.employee-card{border:1px solid #e6ebed;border-radius:9px;padding:15px}.employee-card .empty{padding:20px}}@media(max-width:600px){.page-head{align-items:flex-start;flex-direction:column}.toolbar{display:grid;grid-template-columns:1fr 1fr}.toolbar .search{grid-column:1/-1}.toolbar>label select,.toolbar>.outline{min-width:0}.mobile-list{padding:9px}.employee-card dl{gap:13px 10px}}
</style>
