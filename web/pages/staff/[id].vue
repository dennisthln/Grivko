<script setup lang="ts">
import { apiFetch, ApiError } from '~/services/api'
import { useAuthStore } from '~/stores/auth'
import { HubConnectionBuilder, LogLevel, type HubConnection } from '@microsoft/signalr'

type Employee = {
  id: string; userId: string; loginEmail?: string | null; firstName: string; lastName: string; employeeNumber: string; phone: string | null
  jobTitle: string | null; status: 'Active' | 'Inactive' | 'OnLeave'; weeklyTargetHours: number; employmentStartDate: string
  employmentEndDate: string | null; workScheduleType: 'Daily' | 'Weekly' | 'Monthly'; workScheduleHours: number
  workingDaysMask: number; qualifications: string | null; internalNotes: string | null
  locationId: string | null; locationName: string | null
}
type Location = { id: string; name: string }
const route = useRoute()
const auth = useAuthStore()
const employee = ref<Employee | null>(null)
const locations = ref<Location[]>([])
const loading = ref(true)
const error = ref('')
const canManage = computed(() => Boolean(auth.me?.permissions.includes('employees.manage') || auth.me?.roles.some(role => role.toLowerCase() === 'owner / administrator')))
const isSelf = computed(() => Boolean(employee.value && auth.me?.userId === employee.value.userId))
const canViewLoginAccess = computed(() => canManage.value || isSelf.value)
const loginEmail = computed(() => isSelf.value ? auth.me?.email || '' : employee.value?.loginEmail || '')
const loginEditing = ref(false)
const savingLogin = ref(false)
const loginError = ref('')
const loginSuccess = ref('')
const loginForm = reactive({ email: '', currentPassword: '' })
const personalEditing = ref(false)
const employmentEditing = ref(false)
const savingPersonal = ref(false)
const savingEmployment = ref(false)
const personalError = ref('')
const employmentError = ref('')
const personalSuccess = ref('')
const employmentSuccess = ref('')
const cards = ref<any[]>([])
const devices = ref<any[]>([])
const assignment = ref<any | null>(null)
const assignmentDeviceId = ref('')
const assignmentError = ref('')
const assignmentLoading = ref(false)
const cardLoading = ref(false)
const cardError = ref('')
const timeReport = ref<any | null>(null)
const timeReportError = ref('')
const deleting = ref(false)
const deleteConfirmation = ref('')
const deleteError = ref('')
const showDeleteDialog = ref(false)
const hub = ref<HubConnection | null>(null)
const now = ref(Date.now())
let countdownTimer: ReturnType<typeof setInterval> | undefined
const remainingSeconds = computed(() => assignment.value?.expiresAt ? Math.max(0, Math.ceil((new Date(assignment.value.expiresAt).getTime() - now.value) / 1000)) : 0)
const weekdays = ['Mo', 'Di', 'Mi', 'Do', 'Fr', 'Sa', 'So']
const personalForm = reactive({ firstName: '', lastName: '', phone: '', jobTitle: '' })
const employmentForm = reactive({ employeeNumber: '', locationId: '', qualifications: '', internalNotes: '', employmentStartDate: '', employmentEndDate: '', status: 'Active' as Employee['status'], weeklyTargetHours: 40, workScheduleType: 'Weekly' as Employee['workScheduleType'], workScheduleHours: 40, workingDaysMask: 31 })
const statusInfo = (status: Employee['status']) => status === 'Active' ? { label: 'Aktiv', className: 'active' } : status === 'OnLeave' ? { label: 'Beurlaubt', className: 'leave' } : { label: 'Inaktiv', className: 'inactive' }
const scheduleUnit = computed(() => employmentForm.workScheduleType === 'Daily' ? 'Stunden pro Arbeitstag' : employmentForm.workScheduleType === 'Monthly' ? 'Stunden pro Monat' : 'Stunden pro Woche')
const scheduleLabel = (type: Employee['workScheduleType']) => type === 'Daily' ? 'Täglich' : type === 'Monthly' ? 'Monatlich' : 'Wöchentlich'
const workingDayNames = (mask: number) => weekdays.filter((_, index) => mask & (1 << index)).join(', ') || 'Keine festgelegten Tage'
function assignForms(value: Employee) {
  Object.assign(personalForm, { firstName: value.firstName || '', lastName: value.lastName || '', phone: value.phone || '', jobTitle: value.jobTitle || '' })
  Object.assign(employmentForm, { employeeNumber: value.employeeNumber || '', locationId: value.locationId || '', qualifications: value.qualifications || '', internalNotes: canManage.value ? value.internalNotes || '' : '', employmentStartDate: value.employmentStartDate?.slice(0, 10) || '', employmentEndDate: value.employmentEndDate?.slice(0, 10) || '', status: value.status, weeklyTargetHours: value.weeklyTargetHours ?? 40, workScheduleType: value.workScheduleType ?? 'Weekly', workScheduleHours: value.workScheduleHours ?? value.weeklyTargetHours ?? 40, workingDaysMask: value.workingDaysMask ?? 31 })
}
async function load() {
  loading.value = true; error.value = ''
  try {
    await auth.loadMe()
    const data = await apiFetch<Employee>(`/employees/${route.params.id}`)
    employee.value = data; assignForms(data)
    const optionalLoads: Promise<void>[] = [loadTimeReport()]
    if (canManage.value) {
      optionalLoads.push(loadLocations(), loadRfid())
    }
    await Promise.all(optionalLoads)
  } catch (e: any) {
    error.value = e instanceof ApiError && e.status === 404 ? 'Mitarbeitende Person wurde nicht gefunden.' : e.message || 'Mitarbeiterakte konnte nicht geladen werden.'
  } finally { loading.value = false }
}
async function loadLocations() {
  try { locations.value = await apiFetch<Location[]>('/locations') }
  catch { locations.value = [] }
}
async function loadTimeReport() {
  timeReportError.value = ''
  try { timeReport.value = await apiFetch<any>(`/attendance/report/details?employeeId=${route.params.id}`) }
  catch (e: any) { timeReport.value = null; timeReportError.value = e.message || 'Zeiterfassung konnte nicht geladen werden.' }
}
async function loadRfid() {
  cardLoading.value = true; cardError.value = ''
  try {
    const [employeeCards, clockDevices] = await Promise.all([
      apiFetch<any[]>(`/time-clock/cards?employeeId=${route.params.id}`),
      apiFetch<any[]>('/time-clock/devices'),
    ])
    cards.value = employeeCards; devices.value = clockDevices
    if (devices.value.length === 1) assignmentDeviceId.value = devices.value[0].deviceId || ''
  } catch (e: any) { cardError.value = e.message || 'RFID-Daten konnten nicht geladen werden.' }
  finally { cardLoading.value = false }
}
async function startAssignment() {
  if (!canManage.value || assignmentLoading.value) return
  assignmentLoading.value = true; assignmentError.value = ''
  try { assignment.value = await apiFetch(`/admin/employees/${route.params.id}/rfid-assignment/start`, { method: 'POST', body: { deviceId: assignmentDeviceId.value || null } }) }
  catch (e: any) { assignmentError.value = e.message || 'RFID-Zuweisung konnte nicht gestartet werden.' }
  finally { assignmentLoading.value = false }
}
async function refreshAssignment() {
  if (!canManage.value || !assignment.value?.id) return
  try {
    assignment.value = await apiFetch(`/admin/rfid-assignment/${assignment.value.id}`)
    if (assignment.value.status !== 'Waiting') await loadRfid()
  } catch (e: any) { assignmentError.value = e.message || 'Zuweisungsstatus konnte nicht aktualisiert werden.' }
}
async function cancelAssignment() {
  if (!canManage.value || !assignment.value?.id) return
  assignmentError.value = ''
  try { await apiFetch(`/admin/rfid-assignment/${assignment.value.id}`, { method: 'DELETE' }); await refreshAssignment() }
  catch (e: any) { assignmentError.value = e.message || 'RFID-Zuweisung konnte nicht abgebrochen werden.' }
}
async function revokeCard(card: any) {
  if (!canManage.value || cardLoading.value) return
  if (!confirm('Diesen RFID-Chip wirklich vollständig löschen? Er kann danach neu zugewiesen werden.')) return
  cardLoading.value = true; cardError.value = ''
  try { await apiFetch(`/time-clock/cards/${card.id}`, { method: 'DELETE' }); await loadRfid() }
  catch (e: any) { cardError.value = e.message || 'RFID-Karte konnte nicht gelöscht werden.'; cardLoading.value = false }
}
async function deleteEmployee() {
  if (!canManage.value || deleting.value) return
  if (deleteConfirmation.value !== 'MITARBEITER LÖSCHEN') { deleteError.value = 'Bitte die Bestätigung exakt eingeben.'; return }
  deleting.value = true; deleteError.value = ''
  try { await apiFetch(`/employees/${route.params.id}`, { method: 'DELETE', body: { confirmation: deleteConfirmation.value } }); await navigateTo('/staff') }
  catch (e: any) { deleteError.value = e.message || 'Mitarbeiter konnte nicht gelöscht werden.' }
  finally { deleting.value = false }
}
async function connectHub() {
  if (!import.meta.client || !canManage.value) return
  const config = useRuntimeConfig(); const token = localStorage.getItem('workshop.accessToken')
  if (!token) return
  const connection = new HubConnectionBuilder().withUrl(String(config.public.apiBase).replace(/\/api\/v1\/?$/, '/hubs/workshop'), { accessTokenFactory: () => localStorage.getItem('workshop.accessToken') || '' }).configureLogging(LogLevel.Error).withAutomaticReconnect().build()
  connection.on('rfidAssignmentChanged', (event: any) => { if (event.sessionId === assignment.value?.id) refreshAssignment() })
  try { await connection.start(); hub.value = connection } catch { /* GET recovery remains authoritative */ }
}
onMounted(async () => {
  await load()
  if (canManage.value) {
    countdownTimer = setInterval(() => { now.value = Date.now(); if (assignment.value?.status === 'Waiting' && remainingSeconds.value === 0) refreshAssignment() }, 1000)
    connectHub()
  }
})
onBeforeUnmount(() => { if (countdownTimer) clearInterval(countdownTimer); hub.value?.stop() })
function cancelPersonal() { if (employee.value) assignForms(employee.value); personalError.value = ''; personalSuccess.value = ''; personalEditing.value = false }
function cancelEmployment() { if (employee.value) assignForms(employee.value); employmentError.value = ''; employmentSuccess.value = ''; employmentEditing.value = false }
function isWorkingDay(index: number) { return Boolean(employmentForm.workingDaysMask & (1 << index)) }
function toggleWorkingDay(index: number) { employmentForm.workingDaysMask ^= 1 << index }
async function savePersonal() {
  if (!canManage.value || !employee.value) return
  personalError.value = ''; personalSuccess.value = ''
  if (!personalForm.firstName.trim() || !personalForm.lastName.trim()) { personalError.value = 'Vor- und Nachname sind erforderlich.'; return }
  savingPersonal.value = true
  try {
    employee.value = await apiFetch<Employee>(`/employees/${route.params.id}`, { method: 'PATCH', body: { firstName: personalForm.firstName.trim(), lastName: personalForm.lastName.trim(), phone: personalForm.phone.trim() || null, jobTitle: personalForm.jobTitle.trim() || null } })
    assignForms(employee.value); personalEditing.value = false; personalSuccess.value = 'Persönliche Angaben wurden gespeichert.'
  } catch (e: any) { personalError.value = e.message || 'Persönliche Angaben konnten nicht gespeichert werden.' }
  finally { savingPersonal.value = false }
}
function beginLoginEdit() {
  loginForm.email = loginEmail.value
  loginForm.currentPassword = ''
  loginError.value = ''
  loginSuccess.value = ''
  loginEditing.value = true
}
function cancelLoginEdit() {
  loginForm.email = loginEmail.value
  loginForm.currentPassword = ''
  loginError.value = ''
  loginSuccess.value = ''
  loginEditing.value = false
}
async function saveLoginEmail() {
  if (!employee.value || (!canManage.value && !isSelf.value) || savingLogin.value) return
  loginError.value = ''
  loginSuccess.value = ''
  const email = loginForm.email.trim()
  if (!email) { loginError.value = 'Bitte eine E-Mail-Adresse eingeben.'; return }
  if (isSelf.value && !loginForm.currentPassword) { loginError.value = 'Bitte zur Bestätigung dein aktuelles Passwort eingeben.'; return }
  savingLogin.value = true
  try {
    if (isSelf.value) {
      const result = await apiFetch<{ email: string }>('/account/email', {
        method: 'PUT',
        body: { email, currentPassword: loginForm.currentPassword },
      })
      if (auth.me) auth.me.email = result.email
      employee.value.loginEmail = result.email
      loginForm.email = result.email
    } else {
      const result = await apiFetch<Employee>(`/employees/${route.params.id}`, {
        method: 'PATCH',
        body: { loginEmail: email },
      })
      employee.value.loginEmail = result.loginEmail ?? email
      loginForm.email = employee.value.loginEmail
    }
    loginForm.currentPassword = ''
    loginEditing.value = false
    loginSuccess.value = 'Login-E-Mail-Adresse wurde gespeichert.'
  } catch (e: any) {
    loginError.value = e.message || 'Login-E-Mail-Adresse konnte nicht gespeichert werden.'
  } finally { savingLogin.value = false }
}
async function saveEmployment() {
  if (!canManage.value || !employee.value) return
  employmentError.value = ''; employmentSuccess.value = ''
  if (!employmentForm.employeeNumber.trim()) { employmentError.value = 'Die Personalnummer ist erforderlich.'; return }
  if (!employmentForm.employmentStartDate) { employmentError.value = 'Bitte ein Eintrittsdatum angeben.'; return }
  if (employmentForm.employmentEndDate && employmentForm.employmentEndDate < employmentForm.employmentStartDate) { employmentError.value = 'Das Austrittsdatum darf nicht vor dem Eintritt liegen.'; return }
  if (employmentForm.weeklyTargetHours < 0 || employmentForm.weeklyTargetHours > 168 || employmentForm.workScheduleHours < 0 || employmentForm.workScheduleHours > 744) { employmentError.value = 'Bitte gültige Stundenwerte eintragen.'; return }
  savingEmployment.value = true
  try {
    employee.value = await apiFetch<Employee>(`/employees/${route.params.id}`, { method: 'PATCH', body: { employeeNumber: employmentForm.employeeNumber.trim(), locationId: employmentForm.locationId || null, qualifications: employmentForm.qualifications.trim() || null, internalNotes: employmentForm.internalNotes.trim() || null, employmentStartDate: employmentForm.employmentStartDate, employmentEndDate: employmentForm.employmentEndDate || null, status: employmentForm.status, weeklyTargetHours: Number(employmentForm.weeklyTargetHours), workScheduleType: employmentForm.workScheduleType, workScheduleHours: Number(employmentForm.workScheduleHours), workingDaysMask: Number(employmentForm.workingDaysMask) } })
    assignForms(employee.value); employmentEditing.value = false; employmentSuccess.value = 'Beschäftigungsdaten wurden gespeichert.'
  } catch (e: any) { employmentError.value = e.message || 'Beschäftigungsdaten konnten nicht gespeichert werden.' }
  finally { savingEmployment.value = false }
}
</script>

<template>
  <BackofficeFrame>
    <header class="page-head"><div><NuxtLink to="/staff" class="back">← Mitarbeitende</NuxtLink><span class="kicker">Personalakte</span><h1>{{ employee ? `${employee.firstName} ${employee.lastName}` : 'Mitarbeiterprofil' }}</h1><p>Persönliche Angaben und Beschäftigung übersichtlich verwalten.</p></div></header>
    <div v-if="loading" class="state" role="status">Mitarbeiterakte wird geladen…</div>
    <div v-else-if="error" class="notice error" role="alert">{{ error }} <button type="button" @click="load">Erneut versuchen</button></div>
    <template v-else-if="employee">
      <section class="identity-card card"><div class="avatar">{{ employee.firstName?.[0] }}{{ employee.lastName?.[0] }}</div><div class="identity-copy"><h2>{{ employee.firstName }} {{ employee.lastName }}</h2><p>{{ employee.jobTitle || 'Mitarbeitende Person' }} · {{ employee.employeeNumber }}</p><span class="badge" :class="statusInfo(employee.status).className">{{ statusInfo(employee.status).label }}</span></div></section>

      <section class="card">
        <div class="section-head"><div><span class="kicker">Kontakt & Person</span><h2>Persönliche Angaben</h2></div><button v-if="canManage && !personalEditing" class="edit-link" type="button" @click="personalSuccess = ''; personalEditing = true">Bearbeiten</button></div>
        <form v-if="personalEditing && canManage" class="form-grid" @submit.prevent="savePersonal">
          <label>Vorname<input v-model="personalForm.firstName" required maxlength="100" autocomplete="given-name"></label><label>Nachname<input v-model="personalForm.lastName" required maxlength="100" autocomplete="family-name"></label><label>Telefon <span>(optional)</span><input v-model="personalForm.phone" type="tel" maxlength="50" autocomplete="tel"></label><label>Jobtitel <span>(optional)</span><input v-model="personalForm.jobTitle" maxlength="100" placeholder="z. B. Kfz-Mechatroniker"></label>
          <p v-if="personalError" class="form-message error" role="alert">{{ personalError }}</p><div class="form-actions"><button type="button" class="secondary-button" :disabled="savingPersonal" @click="cancelPersonal">Abbrechen</button><button class="primary" :disabled="savingPersonal">{{ savingPersonal ? 'Speichert…' : 'Speichern' }}</button></div>
        </form>
        <dl v-else class="detail-grid"><div><dt>Vor- und Nachname</dt><dd>{{ employee.firstName }} {{ employee.lastName }}</dd></div><div><dt>Telefon</dt><dd>{{ employee.phone || '—' }}</dd></div><div><dt>Jobtitel</dt><dd>{{ employee.jobTitle || '—' }}</dd></div></dl>
        <p v-if="personalSuccess" class="success-message" role="status">{{ personalSuccess }}</p>
      </section>

      <section v-if="canViewLoginAccess" class="card">
        <div class="section-head"><div><span class="kicker">Kontozugang</span><h2>Login-Zugang</h2></div><button v-if="!loginEditing && canManage" class="edit-link" type="button" @click="beginLoginEdit">Bearbeiten</button></div>
        <p class="login-explanation">Diese E-Mail-Adresse ist die Anmeldeadresse für den Login-Zugang der Person.</p>
        <form v-if="loginEditing && canManage" class="form-grid" @submit.prevent="saveLoginEmail">
          <label class="wide">Login-E-Mail-Adresse<input v-model="loginForm.email" type="email" required maxlength="320" autocomplete="email"></label>
          <label v-if="isSelf" class="wide">Aktuelles Passwort<input v-model="loginForm.currentPassword" type="password" required autocomplete="current-password"></label>
          <p v-if="loginError" class="form-message error" role="alert">{{ loginError }}</p>
          <div class="form-actions"><button type="button" class="secondary-button" :disabled="savingLogin" @click="cancelLoginEdit">Abbrechen</button><button class="primary" :disabled="savingLogin">{{ savingLogin ? 'Speichert…' : 'Speichern' }}</button></div>
        </form>
        <dl v-else class="detail-grid"><div><dt>Login-E-Mail-Adresse</dt><dd>{{ loginEmail || 'Keine Login-E-Mail-Adresse hinterlegt' }}</dd></div></dl>
        <p v-if="isSelf && !canManage && !loginEditing" class="login-settings-link">Ändere deine Login-E-Mail-Adresse in den <NuxtLink to="/settings">Kontoeinstellungen</NuxtLink>.</p>
        <p v-if="loginSuccess" class="success-message" role="status">{{ loginSuccess }}</p>
      </section>

      <section class="card">
        <div class="section-head"><div><span class="kicker">Arbeitsverhältnis</span><h2>Beschäftigung</h2></div><button v-if="canManage && !employmentEditing" class="edit-link" type="button" @click="employmentSuccess = ''; employmentEditing = true">Bearbeiten</button></div>
        <form v-if="employmentEditing && canManage" class="form-grid" @submit.prevent="saveEmployment">
          <label>Personalnummer<input v-model="employmentForm.employeeNumber" required maxlength="50"></label>
          <label>Standort<select v-model="employmentForm.locationId"><option value="">Kein Standort</option><option v-for="location in locations" :key="location.id" :value="location.id">{{ location.name }}</option></select></label>
          <label>Eintritt<input v-model="employmentForm.employmentStartDate" type="date" required></label><label>Austritt <span>(optional)</span><input v-model="employmentForm.employmentEndDate" type="date" :min="employmentForm.employmentStartDate"></label>
          <label>Status<select v-model="employmentForm.status"><option value="Active">Aktiv</option><option value="OnLeave">Beurlaubt</option><option value="Inactive">Inaktiv</option></select></label>
          <label>Arbeitszeitmodell<select v-model="employmentForm.workScheduleType"><option value="Daily">Täglich</option><option value="Weekly">Wöchentlich</option><option value="Monthly">Monatlich</option></select></label>
          <label>{{ scheduleUnit }}<input v-model.number="employmentForm.workScheduleHours" type="number" min="0" max="744" step="0.25" required></label><label>Wochenzielstunden<input v-model.number="employmentForm.weeklyTargetHours" type="number" min="0" max="168" step="0.25" required></label>
          <fieldset class="working-days"><legend>Arbeitstage</legend><div><button v-for="(day, index) in weekdays" :key="day" type="button" :aria-pressed="isWorkingDay(index)" :class="{ selected: isWorkingDay(index) }" @click="toggleWorkingDay(index)">{{ day }}</button></div></fieldset>
          <label class="wide">Qualifikationen <span>(optional)</span><textarea v-model="employmentForm.qualifications" rows="3" maxlength="4000" placeholder="Ausbildungen, Zertifikate oder besondere Kenntnisse"></textarea></label>
          <label v-if="canManage" class="wide">Interne Notiz <span>(nur für Personalverwaltung)</span><textarea v-model="employmentForm.internalNotes" rows="3" maxlength="4000"></textarea></label>
          <p v-if="employmentError" class="form-message error" role="alert">{{ employmentError }}</p><div class="form-actions"><button type="button" class="secondary-button" :disabled="savingEmployment" @click="cancelEmployment">Abbrechen</button><button class="primary" :disabled="savingEmployment">{{ savingEmployment ? 'Speichert…' : 'Speichern' }}</button></div>
        </form>
        <dl v-else class="detail-grid"><div><dt>Personalnummer</dt><dd>{{ employee.employeeNumber || '—' }}</dd></div><div><dt>Standort</dt><dd>{{ employee.locationName || 'Kein Standort' }}</dd></div><div><dt>Eintritt</dt><dd>{{ employee.employmentStartDate || '—' }}</dd></div><div><dt>Austritt</dt><dd>{{ employee.employmentEndDate || '—' }}</dd></div><div><dt>Arbeitszeitmodell</dt><dd>{{ scheduleLabel(employee.workScheduleType) }} · {{ employee.workScheduleHours }} h</dd></div><div><dt>Wochenzielstunden</dt><dd>{{ employee.weeklyTargetHours }} h</dd></div><div><dt>Arbeitstage</dt><dd>{{ workingDayNames(employee.workingDaysMask) }}</dd></div><div><dt>Qualifikationen</dt><dd class="multiline">{{ employee.qualifications || '—' }}</dd></div><div v-if="canManage"><dt>Interne Notiz</dt><dd class="multiline">{{ employee.internalNotes || '—' }}</dd></div></dl>
        <p v-if="employmentSuccess" class="success-message" role="status">{{ employmentSuccess }}</p>
      </section>

      <section class="card extra-card">
        <div class="section-head"><div><span class="kicker">Arbeitszeit</span><h2>Zeiterfassung</h2></div><NuxtLink to="/attendance" class="secondary-button attendance-link">Anwesenheit öffnen</NuxtLink></div>
        <p v-if="timeReportError" class="inline-error" role="alert">{{ timeReportError }}</p>
        <template v-else-if="timeReport">
          <div class="time-summary"><div><small>Netto im Zeitraum</small><strong>{{ Math.floor((timeReport.employees?.[0]?.netSeconds || 0) / 3600) }}:{{ Math.floor(((timeReport.employees?.[0]?.netSeconds || 0) % 3600) / 60).toString().padStart(2, '0') }} h</strong></div><div><small>Arbeitstage</small><strong>{{ timeReport.employees?.[0]?.days || 0 }}</strong></div><div><small>Einträge</small><strong>{{ timeReport.entries?.length || 0 }}</strong></div></div>
          <div v-if="timeReport.entries?.length" class="time-list"><div v-for="entry in timeReport.entries.slice(-12).reverse()" :key="entry.id" class="time-row"><span>{{ new Date(entry.startedAt).toLocaleDateString('de-DE') }}</span><strong>{{ new Date(entry.startedAt).toLocaleTimeString('de-DE', { hour: '2-digit', minute: '2-digit' }) }} – {{ entry.endedAt ? new Date(entry.endedAt).toLocaleTimeString('de-DE', { hour: '2-digit', minute: '2-digit' }) : 'offen' }}</strong><small>{{ Math.floor(entry.netSeconds / 3600) }}:{{ Math.floor((entry.netSeconds % 3600) / 60).toString().padStart(2, '0') }} h netto</small></div></div>
          <p v-else class="muted">Für diesen Zeitraum sind noch keine Arbeitszeiten erfasst.</p>
        </template>
        <p v-else class="muted">Zeiterfassung wird geladen…</p>
      </section>

      <section v-if="canManage" class="card extra-card">
        <div class="section-head"><div><span class="kicker">Zutritt & Zeiterfassung</span><h2>RFID-Karten</h2><p class="muted">Karten verwalten und eine neue Zuweisung am Terminal starten.</p></div><span v-if="cards.some(card => card.isActive)" class="badge active">Chip aktiv</span></div>
        <p v-if="cardError" class="inline-error" role="alert">{{ cardError }} <button type="button" @click="loadRfid">Erneut versuchen</button></p>
        <p v-else-if="cardLoading" class="muted" role="status">RFID-Karten werden geladen…</p>
        <div v-else-if="cards.length" class="assigned-cards"><div v-for="card in cards" :key="card.id" class="assigned-card"><span><strong>{{ card.label || 'RFID-Chip' }}</strong><small>UID geschützt gespeichert · {{ card.isActive ? 'Aktiv' : 'Inaktiv' }}</small></span><button type="button" class="danger-link" :disabled="cardLoading" @click="revokeCard(card)">Chip löschen</button></div></div>
        <p v-else class="muted">Noch kein Chip zugewiesen.</p>
        <div class="assignment-controls">
          <label class="sr-only" for="assignment-device">Terminal auswählen</label><select id="assignment-device" v-model="assignmentDeviceId" :disabled="!!assignment && assignment.status === 'Waiting'"><option value="">{{ devices.length === 1 ? (devices[0]?.name || 'Standardterminal') : 'Terminal auswählen…' }}</option><option v-for="device in devices" :key="device.id" :value="device.deviceId">{{ device.name }}{{ device.deviceId ? ` · ${device.deviceId}` : '' }}</option></select>
          <button v-if="!assignment || assignment.status !== 'Waiting'" type="button" class="primary" :disabled="assignmentLoading || !devices.length" @click="startAssignment">{{ assignmentLoading ? 'Wird gestartet…' : 'Chip zuweisen' }}</button>
          <button v-else type="button" class="secondary-button" :disabled="assignmentLoading" @click="cancelAssignment">Abbrechen</button>
        </div>
        <div v-if="assignment?.status === 'Waiting'" class="assignment-waiting" role="status"><strong>Chip am Terminal scannen</strong><span>Noch {{ remainingSeconds }} Sekunden · {{ assignment.deviceName }}</span></div>
        <div v-else-if="assignment?.status === 'Assigned'" class="assignment-success" role="status">Chip wurde erfolgreich zugewiesen.</div>
        <div v-else-if="assignment?.status === 'Expired'" class="assignment-message">Die Zuweisung ist abgelaufen.</div>
        <div v-else-if="assignment?.status === 'Cancelled'" class="assignment-message">Die Zuweisung wurde abgebrochen.</div>
        <p v-if="assignmentError" class="inline-error" role="alert">{{ assignmentError }}</p>
      </section>

      <section v-if="canManage" class="card danger-zone">
        <div><span class="kicker danger-kicker">Administratorbereich</span><h2>Mitarbeiter entfernen</h2><p>Das endgültige Löschen ist nur möglich, wenn noch keine Arbeitszeiten, Aufträge oder sonstige Nachweise verknüpft sind. Bei vorhandener Historie blockiert der Server die Löschung; deaktiviere die Person in diesem Fall.</p></div>
        <button type="button" class="danger-button" @click="showDeleteDialog = true; deleteConfirmation = ''; deleteError = ''">Mitarbeiter löschen</button>
      </section>
    </template>
    <div v-if="showDeleteDialog && canManage" class="modal-backdrop" role="dialog" aria-modal="true" aria-labelledby="delete-title" @click.self="showDeleteDialog = false"><section class="modal delete-modal"><button type="button" class="modal-close" aria-label="Schließen" @click="showDeleteDialog = false">×</button><span class="kicker danger-kicker">Unwiderrufliche Aktion</span><h2 id="delete-title">Mitarbeiter wirklich löschen?</h2><p>Dadurch werden das Mitarbeiterprofil, der Login-Zugang, Rollenmitgliedschaften und RFID-Zuordnungen entfernt. Arbeitszeiten, Aufträge und andere Nachweise werden nicht stillschweigend gelöscht. Bei vorhandener Historie lehnt der Server die Löschung ab.</p><p class="warning-box">Diese Aktion kann nicht rückgängig gemacht werden. Nur fortfahren, wenn die Person irrtümlich angelegt wurde oder noch keine produktiven Daten besitzt.</p><label>Zur Bestätigung <strong>MITARBEITER LÖSCHEN</strong> eingeben<input v-model="deleteConfirmation" autocomplete="off" placeholder="MITARBEITER LÖSCHEN"></label><p v-if="deleteError" class="inline-error" role="alert">{{ deleteError }}</p><div class="modal-actions"><button type="button" class="secondary-button" :disabled="deleting" @click="showDeleteDialog = false">Abbrechen</button><button type="button" class="danger-button" :disabled="deleting || deleteConfirmation !== 'MITARBEITER LÖSCHEN'" @click="deleteEmployee">{{ deleting ? 'Wird gelöscht…' : 'Endgültig löschen' }}</button></div></section></div>
  </BackofficeFrame>
</template>

<style scoped lang="scss">
.page-head{margin-bottom:22px}.back{display:inline-flex;align-items:center;min-height:40px;color:#146f73;font-size:12px;font-weight:800;text-decoration:none;margin-bottom:12px}.kicker{display:block;font-size:10px;letter-spacing:.13em;text-transform:uppercase;color:#96a2a8;font-weight:850}.page-head h1{font-size:26px;margin:7px 0;letter-spacing:-.04em}.page-head p{margin:0;color:#7c8990;font-size:12px}.card,.state,.notice{background:#fff;border:1px solid #e6ebed;border-radius:10px;padding:20px;margin-bottom:14px}.identity-card{display:flex;align-items:center;gap:15px}.avatar{flex:none;width:54px;height:54px;border-radius:50%;display:grid;place-items:center;background:#e0eeee;color:#146f73;font-weight:850;font-size:16px}.identity-copy h2{font-size:17px;margin:0 0 5px}.identity-copy p{font-size:12px;color:#7c8990;margin:0 0 9px}.section-head{display:flex;align-items:center;justify-content:space-between;gap:14px;margin-bottom:17px}.section-head h2{font-size:16px;margin:5px 0 0}.edit-link{min-height:42px;border:1px solid #dfe6e8;border-radius:7px;background:#fff;color:#146f73;padding:8px 13px;font-size:12px;font-weight:800;cursor:pointer}.badge{display:inline-flex;align-items:center;min-height:25px;padding:4px 9px;border-radius:6px;font-size:11px;font-weight:800}.badge.active{background:#e5f3eb;color:#357653}.badge.leave{background:#fff2d6;color:#805d15}.badge.inactive{background:#f1f2f3;color:#69767c}.detail-grid{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:16px 24px;margin:0}.detail-grid div{min-width:0;border-bottom:1px solid #eef1f2;padding-bottom:12px}.detail-grid dt{color:#89969b;font-size:11px;margin-bottom:5px}.detail-grid dd{margin:0;color:#394b53;font-size:13px;font-weight:700;overflow-wrap:anywhere}.detail-grid dd.multiline{white-space:pre-wrap;font-weight:500;line-height:1.5}.form-grid{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:15px}.form-grid label{display:grid;align-content:start;gap:6px;color:#566971;font-size:12px;font-weight:750}.form-grid label span{font-weight:500;color:#89969b}.form-grid input,.form-grid select,.form-grid textarea{width:100%;box-sizing:border-box;min-height:44px;border:1px solid #d7e0e2;border-radius:7px;padding:10px 11px;background:#fff;color:#34464e;font:inherit;font-weight:500}.form-grid textarea{resize:vertical;min-height:88px}.wide,.working-days,.form-message,.form-actions{grid-column:1/-1}.working-days{min-width:0;border:0;padding:0;margin:0}.working-days legend{font-size:12px;color:#566971;font-weight:750;margin-bottom:7px}.working-days>div{display:flex;flex-wrap:wrap;gap:7px}.working-days button{min-width:48px;min-height:44px;border:1px solid #d7e0e2;border-radius:7px;background:#fff;color:#63757c;font-size:12px;font-weight:800;cursor:pointer}.working-days button.selected{border-color:#9bc4c4;background:#e4f1f1;color:#146f73}.form-actions{display:flex;justify-content:flex-end;gap:10px}.primary,.secondary-button{display:inline-flex;align-items:center;justify-content:center;min-height:44px;border-radius:7px;padding:9px 16px;font-size:12px;font-weight:800;cursor:pointer}.primary{border:0;background:#146f73;color:#fff}.secondary-button{border:1px solid #dfe6e8;background:#fff;color:#566971}.primary:disabled,.secondary-button:disabled{opacity:.55;cursor:wait}.state{padding:30px;color:#73838a;font-size:13px}.notice.error,.form-message.error{background:#fff1ee;color:#a64e40;font-size:12px}.notice button{min-height:36px;border:0;background:none;color:inherit;text-decoration:underline;font-weight:800;cursor:pointer}.form-message{padding:10px 12px;border-radius:7px;margin:0}.success-message{color:#357653;background:#eaf5ee;border-radius:7px;padding:11px 12px;font-size:12px;margin:14px 0 0}.login-explanation,.login-settings-link{margin:0 0 16px;color:#687980;font-size:12px;line-height:1.5}.login-settings-link{margin:14px 0 0}.login-settings-link a{color:#146f73;font-weight:800;text-underline-offset:3px}@media(max-width:620px){.card{padding:16px}.detail-grid,.form-grid{grid-template-columns:1fr}.form-actions{display:grid;grid-template-columns:1fr 1fr}.primary,.secondary-button{width:100%;box-sizing:border-box}.identity-card{align-items:flex-start}.page-head h1{font-size:23px}}
.extra-card .section-head h2{margin-bottom:4px}.attendance-link{white-space:nowrap}.time-summary{display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:12px;margin:14px 0}.time-summary>div{display:grid;gap:6px;padding:13px;background:#f6faf9;border-radius:8px}.time-summary small,.time-row small{color:#829096;font-size:11px}.time-summary strong{font-size:17px;color:#34464e}.time-list{display:grid;gap:0;margin:8px 0 15px}.time-row{display:grid;grid-template-columns:110px 1fr 100px;align-items:center;gap:10px;padding:11px 0;border-bottom:1px solid #eef1f2;font-size:12px;color:#64757c}.time-row strong{color:#34464e}.muted{color:#7c8990;font-size:12px;margin:12px 0}.assigned-cards{display:grid;gap:8px;margin:14px 0}.assigned-card{display:flex;align-items:center;justify-content:space-between;gap:12px;padding:12px;background:#f6faf9;border-radius:8px}.assigned-card strong,.assigned-card small{display:block}.assigned-card strong{font-size:12px;color:#34464e}.assigned-card small{font-size:11px;color:#829096;margin-top:4px}.danger-link,.cancel-button{min-height:40px;border:0;background:none;color:#a64e40;font-size:12px;font-weight:800;cursor:pointer}.assignment-controls{display:flex;align-items:center;gap:10px;margin-top:14px}.assignment-controls select{flex:1;min-width:180px;min-height:44px;border:1px solid #d7e0e2;border-radius:7px;background:#fff;padding:9px 11px;font:inherit;color:#34464e}.assignment-waiting,.assignment-success,.assignment-message{margin-top:14px;padding:13px;border-radius:8px;font-size:12px}.assignment-waiting{display:grid;gap:4px;background:#fff5dc;color:#765617}.assignment-waiting span{font-size:11px}.assignment-success{background:#e5f3eb;color:#357653}.assignment-message{background:#f1f2f3;color:#647178}.inline-error{padding:10px 12px;border-radius:7px;background:#fff1ee;color:#a64e40;font-size:12px}.inline-error button{margin-left:5px;border:0;background:none;color:inherit;text-decoration:underline;font-weight:800;cursor:pointer}.danger-zone{display:flex;justify-content:space-between;align-items:center;gap:18px;border-color:#f0d4cd;background:#fffaf8}.danger-zone h2{font-size:16px;margin:6px 0}.danger-zone p{max-width:730px;margin:0;color:#8c6259;font-size:12px;line-height:1.5}.danger-kicker{color:#b45743}.danger-button{min-height:44px;border:1px solid #bd5b4d;border-radius:7px;background:#bd5b4d;color:#fff;padding:10px 14px;font-size:12px;font-weight:800;cursor:pointer;white-space:nowrap}.danger-button:disabled{opacity:.55;cursor:not-allowed}.modal-backdrop{position:fixed;inset:0;z-index:100;display:grid;place-items:center;padding:20px;background:rgba(19,38,44,.52)}.modal{position:relative;width:min(100%,540px);max-height:calc(100vh - 40px);overflow:auto;border-radius:14px;background:#fff;padding:26px;box-shadow:0 24px 70px rgba(20,50,60,.3)}.modal-close{position:absolute;right:16px;top:12px;min-width:40px;min-height:40px;border:0;background:none;color:#8a969a;font-size:25px;cursor:pointer}.delete-modal h2{font-size:19px;margin:7px 0 12px}.delete-modal p{color:#687980;font-size:12px;line-height:1.55}.delete-modal .warning-box{padding:12px;border:1px solid #efc6bd;border-radius:7px;background:#fff1ee;color:#9e5144}.delete-modal label{display:grid;gap:7px;margin-top:16px;color:#607079;font-size:12px;font-weight:800}.delete-modal label strong{color:#b45743}.delete-modal input{min-height:44px;border:1px solid #dfe6e8;border-radius:7px;padding:10px 11px;font:inherit}.delete-modal .modal-actions{display:flex;justify-content:flex-end;gap:10px;margin-top:20px}.sr-only{position:absolute;width:1px;height:1px;padding:0;margin:-1px;overflow:hidden;clip:rect(0,0,0,0);white-space:nowrap;border:0}@media(max-width:620px){.time-summary{grid-template-columns:1fr 1fr}.time-row{grid-template-columns:80px 1fr;gap:6px}.time-row small{grid-column:2}.section-head{align-items:flex-start}.attendance-link{font-size:11px;padding:8px}.assignment-controls{align-items:stretch;flex-direction:column}.assignment-controls select{width:100%;box-sizing:border-box}.danger-zone{align-items:flex-start;flex-direction:column}.danger-button{width:100%}.delete-modal{padding:22px 18px}.delete-modal .modal-actions{display:grid;grid-template-columns:1fr 1fr}}
</style>
