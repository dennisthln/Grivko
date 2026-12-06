<script setup lang="ts">
import { apiFetch } from '~/services/api'

const vehicles = ref<any[]>([])
const customers = ref<any[]>([])
const search = ref('')
const loading = ref(true)
const saving = ref(false)
const showForm = ref(false)
const error = ref('')
const form = reactive({ vehicleType: 'Car', licensePlate: '', vin: '', manufacturer: '', model: '', mileage: null as number | null, customerId: '' })

async function load() {
  loading.value = true
  error.value = ''
  try {
    vehicles.value = await apiFetch<any[]>(`/vehicles${search.value ? `?search=${encodeURIComponent(search.value)}` : ''}`)
  } catch (e: any) { error.value = e.message || 'Fahrzeuge konnten nicht geladen werden.' } finally { loading.value = false }
}

async function openForm() {
  showForm.value = true
  if (!customers.value.length) {
    const result = await apiFetch<{ items: any[] }>('/customers?pageSize=200')
    customers.value = result.items
  }
}

async function createVehicle() {
  saving.value = true; error.value = ''
  try {
    await apiFetch('/vehicles', { method: 'POST', body: { ...form, customerId: form.customerId || null } })
    Object.assign(form, { vehicleType: 'Car', licensePlate: '', vin: '', manufacturer: '', model: '', mileage: null, customerId: '' })
    showForm.value = false
    await load()
  } catch (e: any) { error.value = e.message || 'Fahrzeug konnte nicht angelegt werden.' } finally { saving.value = false }
}

onMounted(load)
watch(search, load)
</script>

<template>
  <BackofficeFrame>
    <div class="head"><div><span>CRM</span><h1>Fahrzeuge</h1><p>Fahrzeugakten, Halter und Kilometerstände zentral verwalten.</p></div><button class="primary" @click="openForm">＋ Fahrzeug anlegen</button></div>
    <p v-if="error" class="error">{{ error }}</p>
    <section v-if="showForm" class="panel form"><h2>Neues Fahrzeug</h2><div class="grid"><label>Typ<select v-model="form.vehicleType"><option value="Car">PKW</option><option value="Motorcycle">Motorrad</option><option value="Van">Transporter</option><option value="Other">Sonstiges</option></select></label><label>Kennzeichen<input v-model="form.licensePlate" placeholder="B-AB 1234"></label><label>Hersteller<input v-model="form.manufacturer"></label><label>Modell<input v-model="form.model"></label><label>FIN/VIN<input v-model="form.vin" maxlength="17"></label><label>Kilometerstand<input v-model.number="form.mileage" type="number" min="0"></label><label class="wide">Kunde<select v-model="form.customerId"><option value="">Noch nicht zuordnen</option><option v-for="customer in customers" :key="customer.id" :value="customer.id">{{ customer.companyName || `${customer.firstName || ''} ${customer.lastName || ''}` }} · {{ customer.customerNumber }}</option></select></label></div><div class="actions"><button class="secondary" @click="showForm = false">Abbrechen</button><button class="primary" :disabled="saving" @click="createVehicle">{{ saving ? 'Speichern…' : 'Speichern' }}</button></div></section>
    <div class="toolbar"><input v-model="search" placeholder="Kennzeichen, FIN, Hersteller oder Modell suchen…"><span>{{ vehicles.length }} Fahrzeuge</span></div>
    <section class="panel"><div v-if="loading" class="empty">Fahrzeuge werden geladen…</div><div v-else-if="!vehicles.length" class="empty">Noch keine Fahrzeuge angelegt.</div><div v-for="vehicle in vehicles" v-else :key="vehicle.id" class="row"><span class="icon">⌁</span><div><strong>{{ [vehicle.manufacturer, vehicle.model].filter(Boolean).join(' ') || 'Fahrzeug' }}</strong><small>{{ vehicle.licensePlate || 'Kein Kennzeichen' }} · {{ vehicle.vin || 'Keine FIN' }}</small></div><span>{{ vehicle.mileage ? `${vehicle.mileage.toLocaleString('de-DE')} km` : '—' }}</span><NuxtLink :to="`/vehicles/${vehicle.id}`">Details →</NuxtLink></div></section>
  </BackofficeFrame>
</template>

<style scoped lang="scss">
.head{display:flex;justify-content:space-between;align-items:end;margin-bottom:24px}.head span{font-size:10px;letter-spacing:.13em;color:#96a2a8;font-weight:850}.head h1{font-size:26px;margin:8px 0 7px}.head p{font-size:12px;color:#7c8990;margin:0}.primary,.secondary{border:0;border-radius:7px;padding:11px 14px;font-size:11px;font-weight:800;cursor:pointer}.primary{background:#146f73;color:#fff}.secondary{background:#edf1f2;color:#52616a}.panel{background:#fff;border:1px solid #e6ebed;border-radius:9px;padding:20px;margin-bottom:16px}.panel h2{font-size:14px;margin:0}.grid{display:grid;grid-template-columns:repeat(3,1fr);gap:13px;margin-top:18px}label{display:grid;gap:6px;font-size:10px;font-weight:800;color:#687780}.wide{grid-column:span 2}input,select{border:1px solid #dfe6e8;border-radius:6px;padding:10px;font:inherit;font-size:11px}.actions{display:flex;justify-content:flex-end;gap:8px;margin-top:18px}.toolbar{display:flex;gap:16px;align-items:center;margin-bottom:15px}.toolbar input{flex:1;border:1px solid #dfe6e8;border-radius:7px;padding:11px 12px;font:inherit;font-size:11px}.toolbar span,.row small{font-size:10px;color:#89969c}.row{display:flex;align-items:center;gap:12px;padding:16px 20px;border-bottom:1px solid #eef1f2;font-size:11px}.row>div{flex:1}.row strong,.row small{display:block}.row small{margin-top:4px}.row a{color:#146f73;font-weight:800;font-size:10px}.icon{width:32px;height:32px;border-radius:8px;display:grid;place-items:center;background:#e0eeee;color:#146f73;font-size:18px}.empty{text-align:center;padding:40px;color:#8c999f;font-size:12px}.error{background:#fff0ef;border:1px solid #f2c4bf;color:#a33b32;padding:11px;border-radius:7px;font-size:11px;margin-bottom:14px}@media(max-width:700px){.head{align-items:start;gap:16px;flex-direction:column}.grid{grid-template-columns:1fr}.wide{grid-column:auto}.row>span:nth-child(3){display:none}.toolbar{flex-wrap:wrap}.toolbar input{min-width:100%}}
</style>
