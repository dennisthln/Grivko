<script setup lang="ts">
import { apiFetch } from '~/services/api'

type Device = { id: string; deviceId: string; name: string; hardwareId: string; deviceStatus: number | string; deviceType: string; firmwareVersion?: string; lastSeenAt?: string | null }
const devices = ref<Device[]>([])
const loading = ref(true)
const saving = ref(false)
const error = ref('')
const success = ref('')
const removingId = ref<string | null>(null)
const form = reactive({ name: '', hardwareId: '', deviceType: 'ESP32' })

function statusLabel(status: Device['deviceStatus']) {
  if (status === 2 || status === 'Disabled') return 'Deaktiviert'
  if (status === 1 || status === 'Active') return 'Aktiv'
  return 'Wartet auf Provisionierung'
}
function statusClass(status: Device['deviceStatus']) {
  if (status === 2 || status === 'Disabled') return 'is-disabled'
  if (status === 1 || status === 'Active') return 'is-active'
  return 'is-pending'
}
function formatDate(value?: string | null) { return value ? new Intl.DateTimeFormat('de-DE', { dateStyle: 'short', timeStyle: 'short' }).format(new Date(value)) : 'Noch nicht verbunden' }
async function load() {
  loading.value = true; error.value = ''
  try { devices.value = (await apiFetch<Device[]>('/time-clock/devices')).filter(device => device.deviceStatus !== 2 && device.deviceStatus !== 'Disabled') } catch (e: any) { error.value = e.message || 'Stempeluhren konnten nicht geladen werden.' } finally { loading.value = false }
}
async function approve() {
  error.value = ''; success.value = ''
  if (!form.name.trim() || !form.hardwareId.trim()) { error.value = 'Name und Hardware-ID sind erforderlich.'; return }
  saving.value = true
  try {
    await apiFetch('/admin/time-clock/devices/provision', { method: 'POST', body: { name: form.name.trim(), hardwareId: form.hardwareId.trim(), deviceType: form.deviceType, firmwareVersion: '0.0.0' } })
    success.value = 'Gerät freigegeben. Es kann sich jetzt mit dem Bootstrap-Schlüssel provisionieren.'
    Object.assign(form, { name: '', hardwareId: '', deviceType: 'ESP32' }); await load()
  } catch (e: any) { error.value = e.message || 'Gerät konnte nicht freigegeben werden.' } finally { saving.value = false }
}
async function removeDevice(device: Device) {
  if (!window.confirm(`Stempeluhr „${device.name}“ wirklich entfernen? Sie wird sofort deaktiviert und ihr Device-Token widerrufen.`)) return
  const confirmation = window.prompt('Zweite Bestätigung: Bitte exakt ENTFERNEN eingeben.')
  if (confirmation !== 'ENTFERNEN') { error.value = 'Entfernen abgebrochen: Die zweite Bestätigung war nicht korrekt.'; return }
  removingId.value = device.id; error.value = ''; success.value = ''
  try {
    await apiFetch(`/admin/time-clock/devices/${device.id}`, { method: 'DELETE', body: { confirmation } })
    success.value = `Stempeluhr „${device.name}“ wurde entfernt und ihr Zugang widerrufen.`
    await load()
  } catch (e: any) { error.value = e.message || 'Stempeluhr konnte nicht entfernt werden.' } finally { removingId.value = null }
}
onMounted(load)
</script>

<template>
  <BackofficeFrame>
    <div class="page-head"><div><span class="kicker">System</span><h1>Stempeluhren</h1><p>Hardware für diesen Mandanten freigeben und Provisionierungsstatus prüfen.</p></div></div>
    <p v-if="error" class="message error">{{ error }}</p><p v-if="success" class="message success">{{ success }}</p>
    <section class="card provision-card">
      <h2>Neue Stempeluhr freigeben</h2>
      <p class="muted">Die Hardware-ID findest du in der Geräteanzeige bzw. im seriellen Log der Firmware. Der geheime Device-Token wird nie in der Weboberfläche angezeigt.</p>
      <form class="form" @submit.prevent="approve">
        <label>Name <input v-model="form.name" autocomplete="off" placeholder="Stempeluhr Werkstatt" /></label>
        <label>Hardware-ID <input v-model="form.hardwareId" autocomplete="off" spellcheck="false" placeholder="AA:BB:CC:DD:EE:FF" /></label>
        <label>Gerätetyp <select v-model="form.deviceType"><option>ESP32</option></select></label>
        <button class="primary" type="submit" :disabled="saving">{{ saving ? 'Wird freigegeben…' : 'Gerät freigeben' }}</button>
      </form>
    </section>
    <section class="card">
      <div class="section-head"><h2>Registrierte Geräte</h2><button class="secondary" type="button" @click="load">Aktualisieren</button></div>
      <div v-if="loading" class="muted">Geräte werden geladen…</div><div v-else-if="!devices.length" class="empty">Noch keine Stempeluhr freigegeben.</div>
      <div v-else class="device-list"><article v-for="device in devices" :key="device.id" class="device-row"><div class="device-main"><strong>{{ device.name }}</strong><span>{{ device.deviceType }} · {{ device.deviceId }}</span></div><div class="device-meta"><span class="badge" :class="statusClass(device.deviceStatus)">{{ statusLabel(device.deviceStatus) }}</span><span>HW {{ device.hardwareId }}</span><span>Firmware {{ device.firmwareVersion || '—' }}</span><span>Zuletzt gesehen: {{ formatDate(device.lastSeenAt) }}</span><button class="remove" type="button" :disabled="removingId === device.id" @click="removeDevice(device)">{{ removingId === device.id ? 'Wird entfernt…' : 'Entfernen' }}</button></div></article></div>
    </section>
  </BackofficeFrame>
</template>

<style scoped lang="scss">
.page-head{margin-bottom:26px}.kicker{font-size:10px;letter-spacing:.13em;text-transform:uppercase;color:#96a2a8;font-weight:850}.page-head h1{font-size:26px;margin:8px 0 7px;letter-spacing:-.04em}.page-head p{margin:0;color:#7c8990;font-size:12px}.card{background:#fff;border:1px solid #e6ebed;border-radius:10px;padding:22px;margin-bottom:16px}.card h2{font-size:14px;margin:0 0 8px}.muted,.device-main span,.device-meta{color:#7c8990;font-size:11px}.muted{line-height:1.55}.form{display:grid;grid-template-columns:1fr 1.3fr 130px auto;gap:12px;align-items:end;margin-top:20px}label{display:grid;gap:6px;color:#637078;font-size:10px;font-weight:700}input,select{width:100%;border:1px solid #dce4e7;border-radius:7px;padding:10px;font:inherit;color:#34454c;background:#fff}button{border:0;border-radius:7px;padding:10px 13px;font:inherit;font-size:11px;font-weight:750;cursor:pointer}button:disabled{opacity:.55;cursor:wait}.primary{background:#354d56;color:#fff}.secondary{background:#f1f4f5;color:#52636a}.remove{background:#fff0ef;color:#963e37;padding:7px 9px}.message{padding:11px;border-radius:7px;font-size:11px;margin:0 0 14px}.error{background:#fff0ef;border:1px solid #f2c4bf;color:#a33b32}.success{background:#edf8f1;border:1px solid #bfdfc8;color:#28683a}.section-head{display:flex;align-items:center;justify-content:space-between;margin-bottom:16px}.section-head h2{margin:0}.device-list{display:grid;gap:9px}.device-row{display:flex;justify-content:space-between;gap:18px;padding:13px;background:#f7f9fa;border-radius:8px}.device-main{display:grid;gap:5px}.device-main strong{font-size:12px}.device-meta{display:flex;align-items:center;justify-content:flex-end;gap:12px;flex-wrap:wrap;text-align:right}.badge{padding:4px 7px;border-radius:99px;font-size:10px;font-weight:800}.is-active{background:#e5f5ea;color:#28723c}.is-pending{background:#fff5dc;color:#87620b}.is-disabled{background:#fbe9e8;color:#963e37}.empty{padding:18px;background:#f7f9fa;border-radius:8px;color:#7c8990;font-size:11px}@media(max-width:850px){.form{grid-template-columns:1fr 1fr}.form button{grid-column:1/-1;justify-self:start}.device-row{display:grid}.device-meta{justify-content:flex-start;text-align:left}}@media(max-width:560px){.form{grid-template-columns:1fr}.form button{grid-column:auto}.section-head{align-items:flex-start;gap:10px}.device-meta{display:grid;justify-content:start;gap:6px}}
</style>
