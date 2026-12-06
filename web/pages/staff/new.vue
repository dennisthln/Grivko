<script setup lang="ts">
import { apiFetch } from '~/services/api'
import { useAuthStore } from '~/stores/auth'

type Location = { id: string; name: string }
const auth = useAuthStore()
const locations = ref<Location[]>([])
const loading = ref(true)
const loadError = ref('')
const error = ref('')
const saving = ref(false)
const canManage = computed(() => Boolean(auth.me?.permissions.includes('employees.manage') || auth.me?.roles.some(role => role.toLowerCase() === 'owner / administrator')))
const weekdays = ['Mo', 'Di', 'Mi', 'Do', 'Fr', 'Sa', 'So']
const form = reactive({
  email: '', password: '', firstName: '', lastName: '', employeeNumber: '', role: 'Mechanic',
  jobTitle: '', phone: '', qualifications: '', internalNotes: '', locationId: '', status: 'Active',
  employmentStartDate: new Date().toISOString().slice(0, 10), employmentEndDate: '',
  weeklyTargetHours: 40, workScheduleType: 'Weekly', workScheduleHours: 40, workingDaysMask: 31,
})
const scheduleUnit = computed(() => form.workScheduleType === 'Daily' ? 'Stunden pro Arbeitstag' : form.workScheduleType === 'Monthly' ? 'Stunden pro Monat' : 'Stunden pro Woche')
function isWorkingDay(index: number) { return Boolean(form.workingDaysMask & (1 << index)) }
function toggleWorkingDay(index: number) { form.workingDaysMask ^= 1 << index }
onMounted(async () => {
  try {
    await auth.loadMe()
    if (canManage.value) locations.value = await apiFetch<Location[]>('/locations')
  } catch (e: any) { loadError.value = e.message || 'Formular konnte nicht geladen werden.' }
  finally { loading.value = false }
})
async function submit() {
  error.value = ''
  if (!canManage.value) { error.value = 'Für das Anlegen von Mitarbeitenden fehlt die Berechtigung.'; return }
  if (form.employmentEndDate && form.employmentEndDate < form.employmentStartDate) { error.value = 'Das Austrittsdatum darf nicht vor dem Eintritt liegen.'; return }
  saving.value = true
  try {
    await apiFetch('/employees/with-account', { method: 'POST', body: {
      email: form.email.trim(), password: form.password, firstName: form.firstName.trim(), lastName: form.lastName.trim(), employeeNumber: form.employeeNumber.trim(), role: form.role,
      phone: form.phone.trim() || null, jobTitle: form.jobTitle.trim() || null, qualifications: form.qualifications.trim() || null, internalNotes: form.internalNotes.trim() || null,
      locationId: form.locationId || null, status: form.status, employmentStartDate: form.employmentStartDate, employmentEndDate: form.employmentEndDate || null,
      weeklyTargetHours: Number(form.weeklyTargetHours), workScheduleType: form.workScheduleType, workScheduleHours: Number(form.workScheduleHours), workingDaysMask: Number(form.workingDaysMask),
    } })
    await navigateTo('/staff')
  } catch (e: any) { error.value = e.message || 'Mitarbeitende konnten nicht angelegt werden.' }
  finally { saving.value = false }
}
</script>

<template>
  <BackofficeFrame>
    <header class="page-head"><div><span class="kicker">Personalverwaltung</span><h1>Mitarbeitende anlegen</h1><p>Person, Beschäftigung und Zugang gemeinsam erfassen.</p></div><NuxtLink to="/staff" class="back">← Zur Übersicht</NuxtLink></header>
    <div v-if="loading" class="notice" role="status">Berechtigungen und Standorte werden geladen…</div>
    <div v-else-if="loadError" class="notice error" role="alert">{{ loadError }} <button type="button" @click="navigateTo('/staff')">Zur Übersicht</button></div>
    <div v-else-if="!canManage" class="notice error" role="alert">Du benötigst die Berechtigung zur Personalverwaltung, um Mitarbeitende anzulegen. <NuxtLink to="/staff">Zur Übersicht</NuxtLink></div>
    <form v-else class="form-card" @submit.prevent="submit">
      <section><span class="kicker">Person & Kontakt</span><h2>Persönliche Angaben</h2><div class="form-grid"><label>Vorname<input v-model="form.firstName" required maxlength="100" autocomplete="given-name"></label><label>Nachname<input v-model="form.lastName" required maxlength="100" autocomplete="family-name"></label><label>Telefon <span>(optional)</span><input v-model="form.phone" type="tel" maxlength="50" autocomplete="tel"></label><label>Jobtitel <span>(optional)</span><input v-model="form.jobTitle" maxlength="100" placeholder="z. B. Kfz-Mechatroniker"></label></div></section>
      <section><span class="kicker">Arbeitsverhältnis</span><h2>Beschäftigungsdaten</h2><div class="form-grid">
        <label>Personalnummer<input v-model="form.employeeNumber" required maxlength="50" placeholder="z. B. MEC-002"></label><label>Standort<select v-model="form.locationId"><option value="">Kein Standort</option><option v-for="location in locations" :key="location.id" :value="location.id">{{ location.name }}</option></select></label>
        <label>Eintritt<input v-model="form.employmentStartDate" type="date" required></label><label>Austritt <span>(optional)</span><input v-model="form.employmentEndDate" type="date" :min="form.employmentStartDate"></label>
        <label>Status<select v-model="form.status"><option value="Active">Aktiv</option><option value="OnLeave">Beurlaubt</option><option value="Inactive">Inaktiv</option></select></label><label>Rolle bei der Kontoanlage<select v-model="form.role"><option>Mechanic</option><option>Service Advisor</option><option>Apprentice</option><option>Workshop Manager</option></select></label>
        <label>Arbeitszeitmodell<select v-model="form.workScheduleType"><option value="Daily">Täglich</option><option value="Weekly">Wöchentlich</option><option value="Monthly">Monatlich</option></select></label><label>{{ scheduleUnit }}<input v-model.number="form.workScheduleHours" type="number" min="0" max="744" step="0.25" required></label><label>Wochenzielstunden<input v-model.number="form.weeklyTargetHours" type="number" min="0" max="168" step="0.25" required></label>
        <fieldset class="working-days"><legend>Arbeitstage</legend><div><button v-for="(day, index) in weekdays" :key="day" type="button" :aria-pressed="isWorkingDay(index)" :class="{ selected: isWorkingDay(index) }" @click="toggleWorkingDay(index)">{{ day }}</button></div></fieldset>
        <label class="wide">Qualifikationen <span>(optional)</span><textarea v-model="form.qualifications" rows="3" maxlength="4000" placeholder="Ausbildungen, Zertifikate oder besondere Kenntnisse"></textarea></label><label class="wide">Interne Notiz <span>(optional, nur für Personalverwaltung)</span><textarea v-model="form.internalNotes" rows="3" maxlength="4000"></textarea></label>
      </div></section>
      <section><span class="kicker">Zugang</span><h2>Login-Zugang anlegen</h2><p class="hint">Das Passwort wird nur beim Anlegen verwendet und nicht in der Personalakte angezeigt.</p><div class="form-grid"><label>Login-E-Mail<input v-model="form.email" type="email" required maxlength="254" autocomplete="email"></label><label>Startpasswort<input v-model="form.password" type="password" minlength="12" required autocomplete="new-password" placeholder="Mindestens 12 Zeichen"></label></div></section>
      <p v-if="error" class="form-error" role="alert">{{ error }}</p><div class="form-actions"><NuxtLink to="/staff" class="cancel">Abbrechen</NuxtLink><button class="primary" :disabled="saving">{{ saving ? 'Wird angelegt…' : 'Mitarbeitende anlegen' }}</button></div>
    </form>
  </BackofficeFrame>
</template>

<style scoped lang="scss">
.page-head{display:flex;justify-content:space-between;align-items:end;gap:18px;margin-bottom:24px}.kicker{display:block;font-size:10px;text-transform:uppercase;letter-spacing:.13em;color:#96a2a8;font-weight:850}.page-head h1{font-size:26px;margin:8px 0 7px;letter-spacing:-.04em}.page-head p{margin:0;color:#7c8990;font-size:12px}.back,.cancel{min-height:42px;display:inline-flex;align-items:center;font-size:12px;color:#146f73;font-weight:800;text-decoration:none}.form-card{background:#fff;border:1px solid #e6ebed;border-radius:10px;max-width:900px}.form-card section{padding:23px 25px;border-bottom:1px solid #eef1f2}.form-card h2{font-size:16px;margin:6px 0 18px}.form-grid{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:15px}.form-grid label{display:grid;align-content:start;gap:6px;font-size:12px;font-weight:750;color:#566971}.form-grid label span{font-weight:500;color:#89969b}.form-grid input,.form-grid select,.form-grid textarea{width:100%;box-sizing:border-box;min-height:44px;border:1px solid #dfe6e8;border-radius:7px;padding:10px 11px;font:inherit;font-weight:500;color:#34464e;background:#fff}.form-grid textarea{resize:vertical;min-height:84px}.wide,.working-days{grid-column:1/-1}.working-days{border:0;padding:0;margin:0}.working-days legend{font-size:12px;color:#566971;font-weight:750;margin-bottom:7px}.working-days>div{display:flex;flex-wrap:wrap;gap:7px}.working-days button{min-width:48px;min-height:44px;border:1px solid #dfe6e8;border-radius:7px;background:#fff;color:#63757c;font-size:12px;font-weight:800;cursor:pointer}.working-days button.selected{border-color:#9bc4c4;background:#e4f1f1;color:#146f73}.hint{font-size:12px;color:#7c8990;margin:-7px 0 16px}.form-actions{display:flex;align-items:center;justify-content:flex-end;gap:16px;padding:18px 25px}.primary{display:inline-flex;align-items:center;justify-content:center;min-height:44px;border:0;background:#146f73;color:#fff;padding:10px 16px;border-radius:7px;font-size:12px;font-weight:800;cursor:pointer}.primary:disabled{opacity:.55;cursor:wait}.form-error{padding:12px 25px 0;color:#a64e40;font-size:12px}.notice{padding:15px;background:#fff;border:1px solid #e6ebed;border-radius:10px;color:#607079;font-size:12px}.notice.error{background:#fff1ee;color:#a64e40}.notice button,.notice a{color:inherit;font-weight:800;margin-left:6px}@media(max-width:620px){.page-head{align-items:flex-start;flex-direction:column}.form-card section{padding:18px 16px}.form-grid{grid-template-columns:1fr}.form-actions{padding:16px;justify-content:space-between}.form-actions>*{flex:1;text-align:center}}
</style>
