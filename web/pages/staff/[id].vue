<script setup lang="ts">
import { apiFetch, ApiError } from '~/services/api'
import { useAuthStore } from '~/stores/auth'
import { HubConnectionBuilder, LogLevel, type HubConnection } from '@microsoft/signalr'

const route = useRoute()
const auth = useAuthStore()
const employee = ref<any | null>(null)
const loading = ref(true)
const error = ref('')
const cards = ref<any[]>([])
const devices = ref<any[]>([])
const assignment = ref<any | null>(null)
const assignmentDeviceId = ref('')
const assignmentError = ref('')
const assignmentLoading = ref(false)
const timeReport = ref<any | null>(null)
const editingEmployment = ref(false); const savingEmployment = ref(false); const employmentError = ref('')
const editingProfile = ref(false); const savingProfile = ref(false); const profileError = ref('')
const deleting = ref(false); const deleteConfirmation = ref(''); const deleteError = ref(''); const showDeleteDialog = ref(false)
const canManageEmployees = computed(() => Boolean(auth.me?.permissions.includes('employees.manage') || auth.me?.roles.some(role => role.toLowerCase() === 'owner / administrator')))
const profileForm = reactive({ firstName: '', lastName: '', employeeNumber: '', phone: '', jobTitle: '', qualifications: '', internalNotes: '' })
const employmentForm = reactive({ employmentStartDate: '', employmentEndDate: '', weeklyTargetHours: 40, workScheduleType: 1, workScheduleHours: 40, workingDaysMask: 31 })
const weekdays = ['Mo', 'Di', 'Mi', 'Do', 'Fr', 'Sa', 'So']
const hub = ref<HubConnection | null>(null)
const now = ref(Date.now())
let countdownTimer: ReturnType<typeof setInterval> | undefined
const remainingSeconds = computed(() => assignment.value?.expiresAt ? Math.max(0, Math.ceil((new Date(assignment.value.expiresAt).getTime() - now.value) / 1000)) : 0)

async function load() {
  loading.value = true
  error.value = ''
  try {
    const [profile, employeeCards, clockDevices, report] = await Promise.all([
      apiFetch<any>(`/employees/${route.params.id}`),
      apiFetch<any[]>(`/time-clock/cards?employeeId=${route.params.id}`),
      apiFetch<any[]>('/time-clock/devices'),
      apiFetch<any>(`/attendance/report/details?employeeId=${route.params.id}`),
    ])
    employee.value = profile; cards.value = employeeCards; devices.value = clockDevices; timeReport.value = report
    Object.assign(profileForm, { firstName: profile.firstName || '', lastName: profile.lastName || '', employeeNumber: profile.employeeNumber || '', phone: profile.phone || '', jobTitle: profile.jobTitle || '', qualifications: profile.qualifications || '', internalNotes: profile.internalNotes || '' })
    Object.assign(employmentForm, { employmentStartDate: profile.employmentStartDate || '', employmentEndDate: profile.employmentEndDate || '', weeklyTargetHours: profile.weeklyTargetHours ?? 40, workScheduleType: profile.workScheduleType ?? 1, workScheduleHours: profile.workScheduleHours ?? profile.weeklyTargetHours ?? 40, workingDaysMask: profile.workingDaysMask ?? 31 })
    if (devices.value.length === 1) assignmentDeviceId.value = devices.value[0].deviceId || ''
  } catch (e: any) {
    error.value = e instanceof ApiError && e.status === 404
      ? 'Mitarbeitende Person wurde nicht gefunden.'
      : e.message
  } finally {
    loading.value = false
  }
}
async function saveProfile() { savingProfile.value = true; profileError.value = ''; try { employee.value = await apiFetch(`/employees/${route.params.id}`, { method: 'PATCH', body: { firstName: profileForm.firstName.trim(), lastName: profileForm.lastName.trim(), employeeNumber: profileForm.employeeNumber.trim(), phone: profileForm.phone.trim() || null, jobTitle: profileForm.jobTitle.trim() || null, qualifications: profileForm.qualifications.trim() || null, internalNotes: profileForm.internalNotes.trim() || null } }); editingProfile.value = false } catch (e: any) { profileError.value = e.message || 'Stammdaten konnten nicht gespeichert werden.' } finally { savingProfile.value = false } }
async function deleteEmployee() { if (deleteConfirmation.value !== 'MITARBEITER LÖSCHEN') { deleteError.value = 'Bitte die Bestätigung exakt eingeben.'; return }; deleting.value = true; deleteError.value = ''; try { await apiFetch(`/employees/${route.params.id}`, { method: 'DELETE', body: { confirmation: deleteConfirmation.value } }); await navigateTo('/staff') } catch (e: any) { deleteError.value = e.message || 'Mitarbeiter konnte nicht gelöscht werden.' } finally { deleting.value = false } }
function isWorkingDay(index: number) { return Boolean(employmentForm.workingDaysMask & (1 << index)) }
function toggleWorkingDay(index: number) { employmentForm.workingDaysMask ^= 1 << index }
const scheduleUnit = computed(() => employmentForm.workScheduleType === 0 ? 'Stunden pro Arbeitstag' : employmentForm.workScheduleType === 2 ? 'Stunden pro Monat' : 'Stunden pro Woche')
async function saveEmployment() { savingEmployment.value = true; employmentError.value = ''; try { employee.value = await apiFetch(`/employees/${route.params.id}`, { method: 'PATCH', body: { employmentStartDate: employmentForm.employmentStartDate, employmentEndDate: employmentForm.employmentEndDate || null, weeklyTargetHours: Number(employmentForm.weeklyTargetHours), workScheduleType: Number(employmentForm.workScheduleType), workScheduleHours: Number(employmentForm.workScheduleHours), workingDaysMask: Number(employmentForm.workingDaysMask) } }); editingEmployment.value = false } catch (e: any) { employmentError.value = e.message || 'Beschäftigungsdaten konnten nicht gespeichert werden.' } finally { savingEmployment.value = false } }

async function startAssignment() {
  assignmentLoading.value = true; assignmentError.value = ''
  try {
    assignment.value = await apiFetch(`/admin/employees/${route.params.id}/rfid-assignment/start`, { method: 'POST', body: { deviceId: assignmentDeviceId.value || null } })
  } catch (e: any) { assignmentError.value = e.message } finally { assignmentLoading.value = false }
}
async function refreshAssignment() {
  if (!assignment.value?.id) return
  try { assignment.value = await apiFetch(`/admin/rfid-assignment/${assignment.value.id}`); if (assignment.value.status !== 'Waiting') await load() } catch { /* reconnect/poll will retry */ }
}
async function cancelAssignment() {
  if (!assignment.value?.id) return
  await apiFetch(`/admin/rfid-assignment/${assignment.value.id}`, { method: 'DELETE' }); await refreshAssignment()
}
async function revokeCard(card: any) {
  if (!confirm('Diesen RFID-Chip wirklich vollständig löschen? Er kann danach neu zugewiesen werden.')) return
  await apiFetch(`/time-clock/cards/${card.id}`, { method: 'DELETE' }); await load()
}
async function connectHub() {
  if (!import.meta.client) return
  const config = useRuntimeConfig(); const token = localStorage.getItem('workshop.accessToken')
  if (!token) return
  const connection = new HubConnectionBuilder().withUrl(String(config.public.apiBase).replace(/\/api\/v1\/?$/, '/hubs/workshop'), { accessTokenFactory: () => localStorage.getItem('workshop.accessToken') || '' }).configureLogging(LogLevel.Error).withAutomaticReconnect().build()
  connection.on('rfidAssignmentChanged', (event: any) => { if (event.sessionId === assignment.value?.id) refreshAssignment() })
  try { await connection.start(); hub.value = connection } catch { /* GET recovery remains authoritative */ }
}
onMounted(async () => { try { await auth.loadMe() } catch {} await load(); countdownTimer = setInterval(() => { now.value = Date.now(); if (assignment.value?.status === 'Waiting' && remainingSeconds.value === 0) refreshAssignment() }, 1000); connectHub() })
onBeforeUnmount(() => { if (countdownTimer) clearInterval(countdownTimer); hub.value?.stop() })
</script>

<template>
  <BackofficeFrame>
    <div class="page-head">
      <div>
        <NuxtLink to="/staff" class="back">← Mitarbeitende</NuxtLink>
        <span class="kicker">Personalverwaltung</span>
        <h1 v-if="employee">{{ employee.firstName }} {{ employee.lastName }}</h1>
        <h1 v-else>Mitarbeiterprofil</h1>
        <p>Stammdaten, Beschäftigung und Zeiterfassung.</p>
      </div>
    </div>

    <div v-if="loading" class="state">Mitarbeiterprofil wird geladen…</div>
    <div v-else-if="error" class="error">{{ error }}</div>
    <template v-else-if="employee">
      <section class="profile-grid">
        <article class="card identity-card">
          <div class="avatar">{{ employee.firstName?.[0] }}{{ employee.lastName?.[0] }}</div>
          <div>
            <h2>{{ employee.firstName }} {{ employee.lastName }}</h2>
            <p>{{ employee.jobTitle || 'Mitarbeitende Person' }}</p>
            <span class="badge" :class="employee.status === 0 ? 'active' : 'inactive'">
              {{ employee.status === 0 ? 'Aktiv' : 'Inaktiv' }}
            </span>
          </div>
          <button v-if="canManageEmployees" type="button" class="edit-link identity-edit" @click="editingProfile = !editingProfile">{{ editingProfile ? 'Abbrechen' : 'Stammdaten bearbeiten' }}</button>
        </article>

        <article v-if="editingProfile" class="card profile-edit-card">
          <div class="section-head"><h2>Stammdaten bearbeiten</h2><span class="admin-note">Admin</span></div>
          <form class="profile-form" @submit.prevent="saveProfile"><label>Vorname<input v-model="profileForm.firstName" required></label><label>Nachname<input v-model="profileForm.lastName" required></label><label>Personalnummer<input v-model="profileForm.employeeNumber" required></label><label>Telefon<input v-model="profileForm.phone" type="tel"></label><label>Jobtitel<input v-model="profileForm.jobTitle"></label><label>Qualifikationen<textarea v-model="profileForm.qualifications" rows="2"></textarea></label><label class="full-width">Interne Notizen<textarea v-model="profileForm.internalNotes" rows="3"></textarea></label><p v-if="profileError" class="error inline">{{ profileError }}</p><div class="employment-actions full-width"><button type="button" class="cancel-button" @click="editingProfile = false">Abbrechen</button><button class="primary" :disabled="savingProfile">{{ savingProfile ? 'Speichert…' : 'Stammdaten speichern' }}</button></div></form>
        </article>

        <article class="card employment-card">
          <div class="section-head"><h2>Beschäftigung</h2><button v-if="!editingEmployment" type="button" class="edit-link" @click="editingEmployment = true">Bearbeiten</button></div>
          <dl v-if="!editingEmployment">
            <div><dt>Personalnummer</dt><dd>{{ employee.employeeNumber || '—' }}</dd></div>
            <div><dt>Wochenstunden</dt><dd>{{ employee.weeklyTargetHours ?? '—' }} h</dd></div>
            <div><dt>Telefon</dt><dd>{{ employee.phone || '—' }}</dd></div>
            <div><dt>Eintritt</dt><dd>{{ employee.employmentStartDate || '—' }}</dd></div>
          </dl>
          <form v-else class="employment-form" @submit.prevent="saveEmployment"><label>Eintritt<input v-model="employmentForm.employmentStartDate" type="date" required></label><label>Austritt <span>(optional)</span><input v-model="employmentForm.employmentEndDate" type="date"></label><label>Arbeitszeitmodell<select v-model.number="employmentForm.workScheduleType"><option :value="0">Täglich</option><option :value="1">Wöchentlich</option><option :value="2">Monatlich</option></select></label><label>{{ scheduleUnit }}<input v-model.number="employmentForm.workScheduleHours" type="number" min="0" max="200" step="0.25" required></label><label>Wochenstunden (Kompatibilität)<input v-model.number="employmentForm.weeklyTargetHours" type="number" min="0" max="60" step="0.5" required></label><div class="working-days"><span>Arbeitstage</span><div><button v-for="(day, index) in weekdays" :key="day" type="button" :class="{ active: isWorkingDay(index) }" @click="toggleWorkingDay(index)">{{ day }}</button></div></div><p v-if="employmentError" class="error inline">{{ employmentError }}</p><div class="employment-actions"><button type="button" class="cancel-button" @click="editingEmployment = false">Abbrechen</button><button class="primary" :disabled="savingEmployment">{{ savingEmployment ? 'Speichert…' : 'Speichern' }}</button></div></form>
        </article>
      </section>

      <section class="card">
        <h2>Zeiterfassung</h2>
        <div v-if="timeReport" class="time-summary"><div><small>Netto im Zeitraum</small><strong>{{ Math.floor((timeReport.employees?.[0]?.netSeconds || 0) / 3600) }}:{{ Math.floor(((timeReport.employees?.[0]?.netSeconds || 0) % 3600) / 60).toString().padStart(2, '0') }} h</strong></div><div><small>Arbeitstage</small><strong>{{ timeReport.employees?.[0]?.days || 0 }}</strong></div><div><small>Einträge</small><strong>{{ timeReport.entries?.length || 0 }}</strong></div></div>
        <div v-if="timeReport?.entries?.length" class="time-list"><div v-for="entry in timeReport.entries.slice(-12).reverse()" :key="entry.id" class="time-row"><span>{{ new Date(entry.startedAt).toLocaleDateString('de-DE') }}</span><strong>{{ new Date(entry.startedAt).toLocaleTimeString('de-DE', { hour: '2-digit', minute: '2-digit' }) }} – {{ entry.endedAt ? new Date(entry.endedAt).toLocaleTimeString('de-DE', { hour: '2-digit', minute: '2-digit' }) : 'offen' }}</strong><small>{{ Math.floor(entry.netSeconds / 3600) }}:{{ Math.floor((entry.netSeconds % 3600) / 60).toString().padStart(2, '0') }} h netto</small></div></div>
        <p v-else class="muted">Für diesen Zeitraum sind noch keine Arbeitszeiten erfasst.</p>
        <NuxtLink to="/attendance" class="primary">Anwesenheit öffnen</NuxtLink>
      </section>
      <section class="card rfid-card">
        <div class="section-head"><div><h2>RFID-Zugang</h2><p class="muted">Chip direkt am ausgewählten Terminal zuweisen.</p></div><span v-if="cards.some(card => card.isActive)" class="badge active">Chip aktiv</span></div>
        <div v-if="cards.length" class="assigned-cards"><div v-for="card in cards" :key="card.id" class="assigned-card"><span><strong>{{ card.label || 'RFID-Chip' }}</strong><small>UID geschützt gespeichert</small></span><button class="danger-link" @click="revokeCard(card)">Chip löschen</button></div></div>
        <p v-else class="muted">Noch kein Chip zugewiesen.</p>
        <div class="assignment-controls">
          <select v-model="assignmentDeviceId" :disabled="!!assignment && assignment.status === 'Waiting'" aria-label="Terminal auswählen"><option value="">{{ devices.length === 1 ? (devices[0]?.name || 'Standardterminal') : 'Terminal auswählen…' }}</option><option v-for="device in devices" :key="device.id" :value="device.deviceId">{{ device.name }}{{ device.deviceId ? ` · ${device.deviceId}` : '' }}</option></select>
          <button v-if="!assignment || assignment.status !== 'Waiting'" class="primary" :disabled="assignmentLoading || !devices.length" @click="startAssignment">{{ assignmentLoading ? 'Wird gestartet…' : 'Chip zuweisen' }}</button>
          <button v-else class="cancel-button" @click="cancelAssignment">Abbrechen</button>
        </div>
        <div v-if="assignment?.status === 'Waiting'" class="assignment-waiting" role="status"><strong>Chip am Terminal scannen</strong><span>Noch {{ remainingSeconds }} Sekunden · {{ assignment.deviceName }}</span></div>
        <div v-else-if="assignment?.status === 'Assigned'" class="assignment-success" role="status">Chip wurde erfolgreich zugewiesen.</div>
        <div v-else-if="assignment?.status === 'Expired'" class="assignment-message">Die Zuweisung ist abgelaufen.</div>
        <p v-if="assignmentError" class="error inline">{{ assignmentError }}</p>
      </section>
      <section v-if="canManageEmployees" class="card danger-zone">
        <div><span class="kicker danger-kicker">Administratorbereich</span><h2>Mitarbeiter entfernen</h2><p>Das endgültige Löschen ist nur möglich, wenn noch keine Arbeitszeiten, Aufträge oder sonstige Nachweise verknüpft sind. Bei vorhandener Historie wird die Löschung aus Schutz der Nachweispflichten abgelehnt — dann bitte deaktivieren.</p></div>
        <button type="button" class="danger-button" @click="showDeleteDialog = true; deleteConfirmation = ''; deleteError = ''">Mitarbeiter löschen</button>
      </section>
    </template>
    <div v-if="showDeleteDialog" class="modal-backdrop" role="dialog" aria-modal="true" @click.self="showDeleteDialog = false"><section class="modal delete-modal"><button class="modal-close" aria-label="Schließen" @click="showDeleteDialog = false">×</button><span class="kicker danger-kicker">Unwiderrufliche Aktion</span><h2>Mitarbeiter wirklich löschen?</h2><p>Dadurch werden das Mitarbeiterprofil, der Login-Zugang, Rollenmitgliedschaften und RFID-Zuordnungen entfernt. Arbeitszeiten, Aufträge und andere Nachweise werden niemals stillschweigend gelöscht. Wenn Historie vorhanden ist, blockiert der Server die Löschung und du musst den Mitarbeiter deaktivieren.</p><p class="warning-box">Diese Aktion kann nicht rückgängig gemacht werden. Bitte nur ausführen, wenn die Person irrtümlich angelegt wurde oder noch keine produktiven Daten besitzt.</p><label>Zur Bestätigung <strong>MITARBEITER LÖSCHEN</strong> eingeben<input v-model="deleteConfirmation" autocomplete="off" placeholder="MITARBEITER LÖSCHEN"></label><p v-if="deleteError" class="error inline">{{ deleteError }}</p><div class="modal-actions"><button type="button" class="cancel" @click="showDeleteDialog = false">Abbrechen</button><button type="button" class="danger-button" :disabled="deleting || deleteConfirmation !== 'MITARBEITER LÖSCHEN'" @click="deleteEmployee">{{ deleting ? 'Wird gelöscht…' : 'Endgültig löschen' }}</button></div></section></div>
  </BackofficeFrame>
</template>

<style scoped lang="scss">
.page-head{margin-bottom:24px}.back{display:block;color:#146f73;font-size:11px;font-weight:800;margin-bottom:18px}.kicker{display:block;font-size:10px;letter-spacing:.13em;text-transform:uppercase;color:#96a2a8;font-weight:850}.page-head h1{font-size:26px;margin:8px 0 7px;letter-spacing:-.04em}.page-head p{margin:0;color:#7c8990;font-size:12px}.profile-grid{display:grid;grid-template-columns:1fr 1fr;gap:16px;margin-bottom:16px}.card{background:#fff;border:1px solid #e6ebed;border-radius:10px;padding:22px;margin-bottom:16px}.card h2{font-size:14px;margin:0 0 16px}.identity-card{display:flex;align-items:center;gap:16px}.avatar{width:56px;height:56px;border-radius:50%;display:grid;place-items:center;background:#e0eeee;color:#146f73;font-weight:850;font-size:16px}.identity-card h2{margin:0 0 5px;font-size:17px}.identity-card p{margin:0 0 10px;color:#7c8990;font-size:11px}.badge{display:inline-block;padding:5px 8px;border-radius:5px;font-size:9px;font-style:normal;font-weight:800}.badge.active{background:#e5f3eb;color:#43865f}.badge.inactive{background:#f1f2f3;color:#7d898e}dl{display:grid;gap:12px;margin:0}dl div{display:flex;justify-content:space-between;gap:12px;border-bottom:1px solid #eef1f2;padding-bottom:10px}dt{color:#89969b;font-size:10px}dd{margin:0;color:#44555d;font-size:11px;font-weight:700}.muted{color:#7c8990;font-size:11px;margin:0 0 16px}.primary{display:inline-block;background:#146f73;color:#fff;border:0;border-radius:7px;padding:11px 14px;font-size:11px;font-weight:800;cursor:pointer}.state,.error{background:#fff;border:1px solid #e6ebed;border-radius:10px;padding:38px;color:#8c999f;font-size:12px}.error{color:#b45743}.section-head,.assignment-controls,.assigned-card{display:flex;align-items:center;justify-content:space-between;gap:12px}.section-head h2{margin-bottom:5px}.assigned-cards{display:grid;gap:8px;margin-bottom:16px}.assigned-card{padding:11px 12px;background:#f6faf9;border-radius:8px}.assigned-card small{display:block;color:#819096;font-size:10px;margin-top:4px}.assignment-controls{justify-content:flex-start;margin-top:14px}.assignment-controls select{min-width:220px;padding:10px;border:1px solid #dce4e5;border-radius:7px;background:#fff}.cancel-button,.danger-link{border:0;background:none;color:#b45743;font-weight:800;font-size:11px;cursor:pointer}.assignment-waiting,.assignment-success,.assignment-message{margin-top:16px;padding:13px;border-radius:8px;font-size:11px}.assignment-waiting{display:grid;gap:4px;background:#fff5dc;color:#765617}.assignment-waiting span{font-size:10px}.assignment-success{background:#e5f3eb;color:#43865f}.assignment-message{background:#f1f2f3;color:#6b777c}.inline{padding:10px;margin-top:12px}@media(max-width:700px){.profile-grid{grid-template-columns:1fr}.assignment-controls{align-items:stretch;flex-direction:column}.assignment-controls select{width:100%}}
.employment-card .section-head{margin-bottom:16px}.employment-card .section-head h2{margin:0}.edit-link{border:0;background:none;color:#146f73;font-size:10px;font-weight:800;cursor:pointer}.employment-form{display:grid;grid-template-columns:1fr 1fr;gap:12px}.employment-form label{display:grid;gap:6px;color:#607079;font-size:10px;font-weight:800}.employment-form label span{font-weight:500;color:#9ba5a9}.employment-form input,.employment-form select{border:1px solid #dfe6e8;border-radius:6px;padding:10px;font:inherit;font-size:11px;background:#fff}.working-days{grid-column:1/-1;display:grid;gap:7px;color:#607079;font-size:10px;font-weight:800}.working-days>div{display:flex;gap:6px}.working-days button{border:1px solid #dfe6e8;border-radius:6px;background:#fff;color:#7f8d94;padding:8px 10px;font-size:10px;font-weight:800;cursor:pointer}.working-days button.active{border-color:#9bc4c4;background:#e4f1f1;color:#146f73}.employment-actions{display:flex;justify-content:flex-end;align-items:center;gap:12px;grid-column:1/-1}.employment-form .inline{grid-column:1/-1}@media(max-width:700px){.employment-form{grid-template-columns:1fr}}
.identity-card{position:relative}.identity-edit{margin-left:auto}.profile-edit-card{grid-column:1/-1}.admin-note{color:#146f73;font-size:10px;font-weight:800}.profile-form{display:grid;grid-template-columns:1fr 1fr;gap:12px}.profile-form label{display:grid;gap:6px;color:#607079;font-size:10px;font-weight:800}.profile-form input,.profile-form textarea{border:1px solid #dfe6e8;border-radius:6px;padding:10px;font:inherit;font-size:11px;resize:vertical}.full-width{grid-column:1/-1}.danger-zone{display:flex;justify-content:space-between;align-items:center;gap:18px;border-color:#f0d4cd;background:#fffaf8}.danger-zone h2{margin:7px 0 6px}.danger-zone p{max-width:760px;margin:0;color:#8c6259;font-size:11px;line-height:1.5}.danger-kicker{color:#b45743}.danger-button{border:1px solid #bd5b4d;border-radius:7px;background:#bd5b4d;color:#fff;padding:11px 14px;font-size:11px;font-weight:800;cursor:pointer;white-space:nowrap}.danger-button:disabled{opacity:.55;cursor:not-allowed}.delete-modal{max-width:540px}.delete-modal h2{margin:8px 0 12px}.delete-modal p{color:#687980;font-size:11px;line-height:1.55}.warning-box{padding:12px;border:1px solid #efc6bd;border-radius:7px;background:#fff1ee;color:#9e5144!important}.delete-modal label{display:grid;gap:7px;margin-top:16px;color:#607079;font-size:10px;font-weight:800}.delete-modal label strong{color:#b45743}.delete-modal input{border:1px solid #dfe6e8;border-radius:6px;padding:11px;font:inherit;font-size:11px}.delete-modal .error{border:0;background:none;padding:0;margin:10px 0}.delete-modal .modal-actions{margin-top:22px}@media(max-width:700px){.profile-form{grid-template-columns:1fr}.danger-zone{align-items:flex-start;flex-direction:column}.danger-button{width:100%}.identity-card{align-items:flex-start}.identity-edit{margin-left:0}}
.modal-backdrop{position:fixed;inset:0;z-index:100;display:grid;place-items:center;padding:20px;background:rgba(19,38,44,.52)}.modal{position:relative;width:min(100%,540px);max-height:calc(100vh - 40px);overflow:auto;border-radius:14px;background:#fff;padding:26px;box-shadow:0 24px 70px rgba(20,50,60,.3)}.modal-close{position:absolute;right:16px;top:12px;border:0;background:none;color:#8a969a;font-size:25px;cursor:pointer}.modal-actions{display:flex;justify-content:flex-end;gap:12px;align-items:center}.modal-backdrop label input{width:100%;box-sizing:border-box}
</style>
