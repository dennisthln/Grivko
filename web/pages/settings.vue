<script setup lang="ts">
import { apiFetch } from '~/services/api'
import { useAuthStore } from '~/stores/auth'
import UiButton from '~/components/UiButton.vue'
import UiConfirmDialog from '~/components/UiConfirmDialog.vue'
import UiFormField from '~/components/UiFormField.vue'

const auth = useAuthStore()
const locations = ref<any[]>([])
const loading = ref(true)
const pageError = ref('')
const emailSaving = ref(false)
const emailError = ref('')
const emailSuccess = ref('')
const passwordSaving = ref(false)
const passwordError = ref('')
const passwordSuccess = ref('')
const confirmAction = ref<'email' | 'password' | null>(null)
const emailForm = reactive({ email: '', currentPassword: '' })
const passwordForm = reactive({ currentPassword: '', newPassword: '', confirmPassword: '' })

watch(() => auth.me?.email, email => {
  if (email && !emailForm.email) emailForm.email = email
}, { immediate: true })

onMounted(async () => {
  try {
    await auth.loadMe()
    emailForm.email = auth.me?.email || ''
    locations.value = await apiFetch<any[]>('/locations')
  } catch (e: any) {
    pageError.value = e.message || 'Einstellungen konnten nicht geladen werden.'
  } finally {
    loading.value = false
  }
})

function requestEmailChange() {
  emailError.value = ''
  emailSuccess.value = ''
  if (!emailForm.currentPassword || !emailForm.email.trim()) return
  confirmAction.value = 'email'
}

function requestPasswordChange() {
  passwordError.value = ''
  passwordSuccess.value = ''
  if (passwordForm.newPassword !== passwordForm.confirmPassword) {
    passwordError.value = 'Die neuen Passwörter stimmen nicht überein.'
    return
  }
  confirmAction.value = 'password'
}

async function confirmChange() {
  if (confirmAction.value === 'email') await saveEmail()
  if (confirmAction.value === 'password') await savePassword()
}

async function saveEmail() {
  emailSaving.value = true
  try {
    const result = await apiFetch<{ email: string }>('/account/email', {
      method: 'PUT',
      body: { email: emailForm.email.trim(), currentPassword: emailForm.currentPassword },
    })
    if (auth.me) auth.me.email = result.email
    emailForm.email = result.email
    emailForm.currentPassword = ''
    emailSuccess.value = 'E-Mail-Adresse wurde geändert.'
    confirmAction.value = null
  } catch (e: any) {
    emailError.value = e.message || 'E-Mail-Adresse konnte nicht geändert werden.'
  } finally {
    emailSaving.value = false
  }
}

async function savePassword() {
  passwordSaving.value = true
  try {
    await apiFetch('/account/password', {
      method: 'PUT',
      body: { currentPassword: passwordForm.currentPassword, newPassword: passwordForm.newPassword },
    })
    Object.assign(passwordForm, { currentPassword: '', newPassword: '', confirmPassword: '' })
    passwordSuccess.value = 'Passwort wurde geändert.'
    confirmAction.value = null
  } catch (e: any) {
    passwordError.value = e.message || 'Passwort konnte nicht geändert werden.'
  } finally {
    passwordSaving.value = false
  }
}
</script>

<template>
  <BackofficeFrame>
    <div class="page-head">
      <div><span class="kicker">System</span><h1>Einstellungen</h1><p>Kontoinformationen, Sicherheit und Standorte deiner Werkstatt.</p></div>
    </div>
    <p v-if="pageError" class="error" role="alert">{{ pageError }}</p>
    <div class="grid">
      <section class="card">
        <h2>Angemeldetes Konto</h2>
        <dl>
          <div><dt>Name</dt><dd>{{ auth.me?.displayName || '—' }}</dd></div>
          <div><dt>E-Mail-Adresse</dt><dd>{{ auth.me?.email || '—' }}</dd></div>
          <div><dt>Rollen</dt><dd>{{ auth.me?.roles?.join(', ') || '—' }}</dd></div>
          <div><dt>Berechtigungen</dt><dd>{{ auth.me?.permissions?.length || 0 }}</dd></div>
        </dl>
      </section>
      <section class="card">
        <h2>E-Mail-Adresse ändern</h2>
        <form class="form" @submit.prevent="requestEmailChange">
          <UiFormField label="Neue E-Mail-Adresse" id="settings-email" required>
            <input id="settings-email" v-model="emailForm.email" type="email" autocomplete="email" required>
          </UiFormField>
          <UiFormField label="Aktuelles Passwort" id="settings-email-password" required hint="Zur Bestätigung">
            <input id="settings-email-password" v-model="emailForm.currentPassword" type="password" autocomplete="current-password" required>
          </UiFormField>
          <p v-if="emailError" class="error" role="alert">{{ emailError }}</p>
          <p v-if="emailSuccess" class="success" role="status">{{ emailSuccess }}</p>
          <UiButton type="submit" :loading="emailSaving">E-Mail speichern</UiButton>
        </form>
      </section>
      <section class="card">
        <h2>Passwort ändern</h2>
        <form class="form" @submit.prevent="requestPasswordChange">
          <UiFormField label="Aktuelles Passwort" id="current-password" required>
            <input id="current-password" v-model="passwordForm.currentPassword" type="password" autocomplete="current-password" required>
          </UiFormField>
          <UiFormField label="Neues Passwort" id="new-password" required hint="Mindestens 12 Zeichen">
            <input id="new-password" v-model="passwordForm.newPassword" type="password" autocomplete="new-password" minlength="12" required>
          </UiFormField>
          <UiFormField label="Neues Passwort wiederholen" id="confirm-password" required>
            <input id="confirm-password" v-model="passwordForm.confirmPassword" type="password" autocomplete="new-password" minlength="12" required>
          </UiFormField>
          <p v-if="passwordError" class="error" role="alert">{{ passwordError }}</p>
          <p v-if="passwordSuccess" class="success" role="status">{{ passwordSuccess }}</p>
          <UiButton type="submit" :loading="passwordSaving">Passwort speichern</UiButton>
        </form>
      </section>
      <section class="card">
        <h2>Werkstattstandorte</h2>
        <div v-if="loading" class="muted">Standorte werden geladen…</div>
        <div v-else-if="!locations.length" class="muted">Noch keine Standorte hinterlegt.</div>
        <ul v-else>
          <li v-for="location in locations" :key="location.id">
            <strong>{{ location.name }}</strong>
            <small>{{ [location.street, location.postalCode, location.city].filter(Boolean).join(', ') || 'Keine Adresse hinterlegt' }}</small>
          </li>
        </ul>
      </section>
    </div>
    <UiConfirmDialog
      :open="confirmAction !== null"
      :title="confirmAction === 'email' ? 'E-Mail-Adresse ändern?' : 'Passwort ändern?'"
      :message="confirmAction === 'email' ? `Die Anmeldung wird künftig mit ${emailForm.email} erfolgen.` : 'Das neue Passwort wird sofort für die Anmeldung verwendet.'"
      confirm-text="Änderung bestätigen"
      cancel-text="Abbrechen"
      :loading="emailSaving || passwordSaving"
      @cancel="confirmAction = null"
      @confirm="confirmChange"
    />
  </BackofficeFrame>
</template>

<style scoped lang="scss">
.page-head{margin-bottom:26px}.kicker{font-size:10px;letter-spacing:.13em;text-transform:uppercase;color:#96a2a8;font-weight:850}.page-head h1{font-size:26px;margin:8px 0 7px;letter-spacing:-.04em}.page-head p{margin:0;color:#7c8990;font-size:12px}.grid{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:16px}.card{background:#fff;border:1px solid #e6ebed;border-radius:10px;padding:22px}.card h2{font-size:14px;margin:0 0 16px}dl{display:grid;gap:12px;margin:0}dl div{display:flex;justify-content:space-between;gap:16px;border-bottom:1px solid #eef1f2;padding-bottom:10px}dt{color:#89969b;font-size:10px}dd{margin:0;text-align:right;color:#44555d;font-size:11px;font-weight:700}.form{display:grid;gap:13px}.form :deep(.ui-button){justify-self:start}.muted{color:#7c8990;font-size:11px}ul{list-style:none;padding:0;margin:0;display:grid;gap:10px}li{display:grid;gap:4px;padding:11px;background:#f7f9fa;border-radius:7px}li strong{font-size:11px}li small{color:#7c8990;font-size:11px}.error,.success{padding:11px;border-radius:7px;font-size:11px;margin:0}.error{background:#fff0ef;border:1px solid #f2c4bf;color:#a33b32}.success{background:#edfbf3;border:1px solid #bfe7cc;color:#167342}@media(max-width:700px){.grid{grid-template-columns:1fr}}
</style>
