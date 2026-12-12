<script setup lang="ts">
import { apiFetch } from '~/services/api'
import UiButton from '~/components/UiButton.vue'
import UiCard from '~/components/UiCard.vue'
import UiFormField from '~/components/UiFormField.vue'
import UiPageHeader from '~/components/UiPageHeader.vue'

interface WorkshopLocation {
  id: string
  name: string
  street: string | null
  postalCode: string | null
  city: string | null
  timeZone: string
}
interface WorkshopProfile {
  name: string
  slug: string
  defaultLocale: string
  timeZone: string
  locations: WorkshopLocation[]
}
interface WorkshopLogo {
  contentType: string
  width: number
  height: number
  dataUrl: string
}

const loading = ref(true)
const saving = ref(false)
const pageError = ref('')
const saveError = ref('')
const success = ref('')
const logoLoading = ref(true)
const logoSaving = ref(false)
const logoRemoving = ref(false)
const logoError = ref('')
const logoSuccess = ref('')
const logoDataUrl = ref<string | null>(null)
const logoFile = ref<File | null>(null)
const logoInput = ref<HTMLInputElement | null>(null)
const profile = reactive<WorkshopProfile>({ name: '', slug: '', defaultLocale: '', timeZone: '', locations: [] })
const timeZones = ['Europe/Berlin', 'Europe/Vienna', 'Europe/Zurich', 'UTC']

function assignProfile(value: WorkshopProfile) {
  profile.name = value.name
  profile.slug = value.slug
  profile.defaultLocale = value.defaultLocale
  profile.timeZone = value.timeZone
  profile.locations = value.locations.map(location => ({ ...location }))
}

async function loadProfile() {
  loading.value = true
  pageError.value = ''
  try {
    const [workshop, logo] = await Promise.all([
      apiFetch<WorkshopProfile>('/workshop-profile'),
      apiFetch<WorkshopLogo | null>('/workshop-profile/logo'),
    ])
    assignProfile(workshop)
    logoDataUrl.value = logo?.dataUrl || null
  } catch (error: any) {
    pageError.value = error.message || 'Das Werkstattprofil konnte nicht geladen werden.'
  } finally {
    loading.value = false
    logoLoading.value = false
  }
}

function selectLogo(event: Event) {
  logoError.value = ''
  logoSuccess.value = ''
  const input = event.target as HTMLInputElement
  const file = input.files?.[0] || null
  if (!file) {
    logoFile.value = null
    return
  }
  if (!['image/png', 'image/jpeg'].includes(file.type)) {
    logoError.value = 'Bitte eine PNG- oder JPEG-Datei auswählen.'
    input.value = ''
    logoFile.value = null
    return
  }
  if (file.size === 0 || file.size > 512 * 1024) {
    logoError.value = 'Die Datei darf höchstens 512 KiB groß sein.'
    input.value = ''
    logoFile.value = null
    return
  }
  logoFile.value = file
}

async function uploadLogo() {
  if (!logoFile.value) return
  logoSaving.value = true
  logoError.value = ''
  logoSuccess.value = ''
  try {
    const result = await apiFetch<WorkshopLogo>('/workshop-profile/logo', {
      method: 'PUT',
      body: logoFile.value,
      headers: { 'Content-Type': logoFile.value.type },
    })
    logoDataUrl.value = result.dataUrl
    logoFile.value = null
    if (logoInput.value) logoInput.value.value = ''
    logoSuccess.value = 'Das Werkstattlogo wurde gespeichert.'
  } catch (error: any) {
    logoError.value = error.status === 413
      ? 'Die Datei darf höchstens 512 KiB groß sein.'
      : error.status === 400
        ? 'Die Datei ist kein gültiges PNG oder JPEG oder überschreitet die zulässigen Bildmaße.'
        : error.message || 'Das Werkstattlogo konnte nicht gespeichert werden.'
  } finally {
    logoSaving.value = false
  }
}

async function removeLogo() {
  logoRemoving.value = true
  logoError.value = ''
  logoSuccess.value = ''
  try {
    await apiFetch('/workshop-profile/logo', { method: 'DELETE' })
    logoDataUrl.value = null
    logoFile.value = null
    if (logoInput.value) logoInput.value.value = ''
    logoSuccess.value = 'Das Werkstattlogo wurde entfernt.'
  } catch (error: any) {
    logoError.value = error.message || 'Das Werkstattlogo konnte nicht entfernt werden.'
  } finally {
    logoRemoving.value = false
  }
}

async function saveProfile() {
  saving.value = true
  saveError.value = ''
  success.value = ''
  try {
    assignProfile(await apiFetch<WorkshopProfile>('/workshop-profile', {
      method: 'PUT',
      body: {
        name: profile.name,
        slug: profile.slug,
        defaultLocale: profile.defaultLocale,
        timeZone: profile.timeZone,
        locations: profile.locations,
      },
    }))
    success.value = 'Das Werkstattprofil wurde gespeichert.'
  } catch (error: any) {
    saveError.value = error.status === 409
      ? 'Diese Kurzadresse wird bereits von einer anderen Werkstatt verwendet.'
      : error.message || 'Das Werkstattprofil konnte nicht gespeichert werden. Deine Eingaben bleiben erhalten.'
  } finally {
    saving.value = false
  }
}

onMounted(loadProfile)
</script>

<template>
  <BackofficeFrame>
    <div class="profile-page">
      <UiPageHeader eyebrow="Administration" title="Werkstattprofil" description="Stammdaten deiner Werkstatt und ihrer Standorte verwalten." />

    <div v-if="loading" class="loading" role="status" aria-live="polite">Werkstattprofil wird geladen…</div>
    <section v-else-if="pageError" class="state-panel" role="alert">
      <p>{{ pageError }}</p>
      <UiButton variant="secondary" @click="loadProfile">Erneut laden</UiButton>
    </section>
    <form v-else class="profile-form" @submit.prevent="saveProfile">
      <UiCard>
        <div class="section-heading">
          <div><h2>Werkstattlogo</h2><p>PNG oder JPEG, maximal 512 KiB. Das Logo erscheint auf neu erstellten Rechnungs-PDFs.</p></div>
        </div>
        <div v-if="logoLoading" class="muted" role="status">Logo wird geladen…</div>
        <div v-else class="logo-area">
          <div class="logo-preview" aria-live="polite">
            <img v-if="logoDataUrl" :src="logoDataUrl" alt="Aktuelles Werkstattlogo">
            <span v-else class="empty">Noch kein Werkstattlogo hinterlegt.</span>
          </div>
          <div class="logo-controls">
            <label class="file-picker" for="workshop-logo-file">PNG- oder JPEG-Datei auswählen</label>
            <input id="workshop-logo-file" ref="logoInput" type="file" accept="image/png,image/jpeg" :disabled="logoSaving || logoRemoving" @change="selectLogo">
            <span v-if="logoFile" class="file-name">{{ logoFile.name }} · {{ Math.ceil(logoFile.size / 1024) }} KiB</span>
            <div class="logo-actions">
              <UiButton type="button" :disabled="!logoFile || logoRemoving" :loading="logoSaving" @click="uploadLogo">Logo hochladen</UiButton>
              <UiButton v-if="logoDataUrl" type="button" variant="secondary" :disabled="logoSaving" :loading="logoRemoving" @click="removeLogo">Logo entfernen</UiButton>
            </div>
            <p v-if="logoError" class="error" role="alert">{{ logoError }}</p>
            <p v-if="logoSuccess" class="success" role="status">{{ logoSuccess }}</p>
          </div>
        </div>
      </UiCard>

      <UiCard>
        <div class="section-heading">
          <div><h2>Werkstatt</h2><p>Name, Kurzadresse, Standardsprache und Zeitzone.</p></div>
        </div>
        <div class="fields">
          <UiFormField label="Name der Werkstatt" id="workshop-name" required>
            <input id="workshop-name" v-model="profile.name" maxlength="200" autocomplete="organization" required>
          </UiFormField>
          <UiFormField label="Kurzadresse" id="workshop-slug" required hint="Kleinbuchstaben, Zahlen und Bindestriche">
            <input id="workshop-slug" v-model="profile.slug" maxlength="100" pattern="[a-z0-9]+(-[a-z0-9]+)*" autocapitalize="off" required>
          </UiFormField>
          <UiFormField label="Standardsprache" id="workshop-locale" required hint="Zum Beispiel de-DE">
            <input id="workshop-locale" v-model="profile.defaultLocale" maxlength="20" autocomplete="language" required>
          </UiFormField>
          <UiFormField label="Zeitzone" id="workshop-time-zone" required hint="IANA-Zeitzone, zum Beispiel Europe/Berlin">
            <input id="workshop-time-zone" v-model="profile.timeZone" list="workshop-time-zones" required>
            <datalist id="workshop-time-zones"><option v-for="zone in timeZones" :key="zone" :value="zone" /></datalist>
          </UiFormField>
        </div>
      </UiCard>

      <UiCard>
        <div class="section-heading">
          <div><h2>Standorte</h2><p>Vorhandene Standortdaten bearbeiten. Neue Standorte werden hier nicht angelegt.</p></div>
        </div>
        <p v-if="!profile.locations.length" class="empty">Für diese Werkstatt sind noch keine Standorte hinterlegt.</p>
        <div v-else class="locations">
          <fieldset v-for="(location, index) in profile.locations" :key="location.id" class="location">
            <legend>Standort {{ index + 1 }}</legend>
            <div class="fields">
              <UiFormField label="Standortname" :id="`location-${index}-name`" required>
                <input :id="`location-${index}-name`" v-model="location.name" maxlength="200" required>
              </UiFormField>
              <UiFormField label="Straße und Hausnummer" :id="`location-${index}-street`">
                <input :id="`location-${index}-street`" v-model="location.street" maxlength="200" autocomplete="street-address">
              </UiFormField>
              <UiFormField label="Postleitzahl" :id="`location-${index}-postal`">
                <input :id="`location-${index}-postal`" v-model="location.postalCode" maxlength="30" autocomplete="postal-code">
              </UiFormField>
              <UiFormField label="Ort" :id="`location-${index}-city`">
                <input :id="`location-${index}-city`" v-model="location.city" maxlength="100" autocomplete="address-level2">
              </UiFormField>
              <UiFormField label="Standort-Zeitzone" :id="`location-${index}-timezone`" required hint="IANA-Zeitzone, zum Beispiel Europe/Berlin">
                <input :id="`location-${index}-timezone`" v-model="location.timeZone" list="workshop-time-zones" required>
              </UiFormField>
            </div>
          </fieldset>
        </div>
      </UiCard>

      <div class="form-footer">
        <p v-if="saveError" class="error" role="alert">{{ saveError }}</p>
        <p v-if="success" class="success" role="status">{{ success }}</p>
        <UiButton type="submit" :loading="saving">Änderungen speichern</UiButton>
      </div>
    </form>
    </div>
  </BackofficeFrame>
</template>

<style scoped lang="scss">
.profile-page{display:grid;gap:18px}.profile-form{display:grid;gap:16px}.section-heading{margin-bottom:18px}.section-heading h2{margin:0 0 5px;font-size:15px;font-weight:750;color:#24343b}.section-heading p,.empty{margin:0;color:#77868d;font-size:12px;line-height:1.55}.fields{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:16px}.locations{display:grid;gap:16px}.location{min-width:0;margin:0;padding:16px;border:1px solid #e6ebed;border-radius:9px}.location legend{padding:0 6px;color:#52636a;font-size:12px;font-weight:700}.form-footer{display:flex;flex-wrap:wrap;align-items:center;gap:12px}.form-footer :deep(.ui-button){margin-left:auto}.loading,.state-panel,.muted{padding:20px;color:#67777e;font-size:13px}.state-panel{display:grid;justify-items:start;gap:12px;background:#fff;border:1px solid #e6ebed;border-radius:10px}.state-panel p{margin:0}.logo-area{display:grid;grid-template-columns:minmax(180px,260px) minmax(0,1fr);gap:20px;align-items:start}.logo-preview{display:grid;place-items:center;min-height:150px;padding:14px;border:1px dashed #d8e0e3;border-radius:9px;background:#f8fafb}.logo-preview img{max-width:100%;max-height:150px;object-fit:contain}.logo-controls{display:grid;justify-items:start;gap:10px}.file-picker{display:inline-flex;align-items:center;min-height:42px;padding:0 14px;border:1px solid #d6dfe2;border-radius:7px;background:#fff;color:#31434b;font-size:13px;font-weight:650;cursor:pointer}.file-picker:hover{background:#f6f8f9}input[type=file]{max-width:100%;font-size:12px}.file-name{color:#68777d;font-size:12px;overflow-wrap:anywhere}.logo-actions{display:flex;flex-wrap:wrap;gap:10px}.error,.success{margin:0;padding:10px 12px;border-radius:7px;font-size:12px}.error{color:#a33b32;background:#fff0ef;border:1px solid #f2c4bf}.success{color:#167342;background:#edfbf3;border:1px solid #bfe7cc}@media(max-width:680px){.fields{grid-template-columns:1fr}.form-footer{align-items:stretch;flex-direction:column}.form-footer :deep(.ui-button){margin-left:0;min-height:44px}.logo-area{grid-template-columns:1fr}.logo-preview{min-height:120px}}
</style>
