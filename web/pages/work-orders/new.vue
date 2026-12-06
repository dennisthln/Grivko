<script setup lang="ts">
import { apiFetch } from '~/services/api'

const router = useRouter()
const loading = ref(true)
const saving = ref(false)
const error = ref('')
const customerError = ref('')
const vehicleError = ref('')
const customerSaving = ref(false)
const vehicleSaving = ref(false)
const customerSearch = ref('')
const customerLoading = ref(false)
const showCustomerForm = ref(false)
const showVehicleForm = ref(false)
const foreignVehicleMode = ref(false)
const foreignVehicleSearch = ref('')
const foreignVehicles = ref<any[]>([])
const foreignVehicleLoading = ref(false)
const intakeMode = ref<'full' | 'wizard'>('full')
const wizardStep = ref(1)
const customers = ref<any[]>([])
const selectedCustomer = ref<any | null>(null)
const vehicles = ref<any[]>([])
const employees = ref<any[]>([])
const locations = ref<any[]>([])

const form = reactive<any>({
  locationId: '',
  customerId: '',
  vehicleId: '',
  title: '',
  description: '',
  customerComplaint: '',
  diagnosis: '',
  internalNotes: '',
  priority: 'Normal',
  scheduledStart: '',
  scheduledCompletion: '',
  estimatedMinutes: 60,
  employeeIds: [],
  operations: [{ title: '', description: '', estimatedMinutes: 60 }]
})

const customerForm = reactive<any>({
  customerType: 'private',
  firstName: '',
  lastName: '',
  companyName: '',
  email: '',
  phone: '',
  mobilePhone: '',
  street: '',
  postalCode: '',
  city: '',
  vatId: '',
  internalNotes: ''
})

const vehicleForm = reactive<any>({
  vehicleType: 'Car',
  licensePlate: '',
  vin: '',
  manufacturer: '',
  model: '',
  variant: '',
  mileage: null,
  color: '',
  notes: ''
})

const customerName = (customer: any) => customer.companyName || `${customer.firstName || ''} ${customer.lastName || ''}`.trim() || 'Unbenannter Kunde'
const vehicleName = (vehicle: any) => [vehicle.manufacturer, vehicle.model, vehicle.variant].filter(Boolean).join(' ') || 'Fahrzeug ohne Bezeichnung'

async function searchCustomers() {
  customerLoading.value = true
  try {
    const query = customerSearch.value.trim()
    const result = await apiFetch<any>(`/customers?pageSize=50${query ? `&search=${encodeURIComponent(query)}` : ''}`)
    customers.value = result.items || []
  } catch (e: any) {
    error.value = e.message
  } finally {
    customerLoading.value = false
  }
}

let customerSearchTimer: ReturnType<typeof setTimeout> | undefined
watch(customerSearch, () => {
  if (customerSearchTimer) clearTimeout(customerSearchTimer)
  customerSearchTimer = setTimeout(searchCustomers, 250)
})

async function load() {
  try {
    const [customerResult, employeeResult, locationResult] = await Promise.all([
      apiFetch<any>('/customers?pageSize=50'),
      apiFetch<any[]>('/employees'),
      apiFetch<any[]>('/locations')
    ])
    customers.value = customerResult.items || []
    employees.value = employeeResult
    locations.value = locationResult
    if (locations.value[0]) form.locationId = locations.value[0].id
  } catch (e: any) {
    error.value = e.message
  } finally {
    loading.value = false
  }
}

async function selectCustomer(customer: any) {
  selectedCustomer.value = customer
  form.customerId = customer.id
  form.vehicleId = ''
  vehicles.value = []
  await loadVehicles()
}

function clearCustomer() {
  selectedCustomer.value = null
  form.customerId = ''
  form.vehicleId = ''
  vehicles.value = []
}

async function loadVehicles() {
  vehicles.value = []
  if (!form.customerId) return
  try {
    vehicles.value = await apiFetch<any[]>(`/vehicles?customerId=${form.customerId}`)
  } catch (e: any) {
    error.value = e.message
  }
}

async function loadForeignVehicles() {
  foreignVehicleLoading.value = true
  try {
    const query = foreignVehicleSearch.value.trim()
    foreignVehicles.value = await apiFetch<any[]>(`/vehicles${query ? `?search=${encodeURIComponent(query)}` : ''}`)
  } catch (e: any) {
    error.value = e.message
  } finally {
    foreignVehicleLoading.value = false
  }
}

async function toggleForeignVehicleMode() {
  foreignVehicleMode.value = !foreignVehicleMode.value
  form.vehicleId = ''
  if (foreignVehicleMode.value) await loadForeignVehicles()
}

let foreignVehicleSearchTimer: ReturnType<typeof setTimeout> | undefined
watch(foreignVehicleSearch, () => {
  if (!foreignVehicleMode.value) return
  if (foreignVehicleSearchTimer) clearTimeout(foreignVehicleSearchTimer)
  foreignVehicleSearchTimer = setTimeout(loadForeignVehicles, 250)
})

function resetCustomerForm() {
  Object.assign(customerForm, {
    customerType: 'private', firstName: '', lastName: '', companyName: '', email: '',
    phone: '', mobilePhone: '', street: '', postalCode: '', city: '', vatId: '', internalNotes: ''
  })
}

async function createCustomer() {
  customerError.value = ''
  if (customerForm.customerType === 'private' && !customerForm.lastName.trim()) {
    customerError.value = 'Bitte mindestens den Nachnamen angeben.'
    return
  }
  if (customerForm.customerType === 'business' && !customerForm.companyName.trim()) {
    customerError.value = 'Bitte den Firmennamen angeben.'
    return
  }
  customerSaving.value = true
  try {
    const customer: any = await apiFetch('/customers', {
      method: 'POST',
      body: {
        ...customerForm,
        firstName: customerForm.firstName || null,
        lastName: customerForm.lastName || null,
        companyName: customerForm.companyName || null,
        email: customerForm.email || null,
        phone: customerForm.phone || null,
        mobilePhone: customerForm.mobilePhone || null,
        street: customerForm.street || null,
        postalCode: customerForm.postalCode || null,
        city: customerForm.city || null,
        vatId: customerForm.vatId || null,
        internalNotes: customerForm.internalNotes || null
      }
    })
    customers.value = [customer, ...customers.value.filter(x => x.id !== customer.id)]
    await selectCustomer(customer)
    showCustomerForm.value = false
    resetCustomerForm()
  } catch (e: any) {
    customerError.value = e.message
  } finally {
    customerSaving.value = false
  }
}

function resetVehicleForm() {
  Object.assign(vehicleForm, {
    vehicleType: 'Car', licensePlate: '', vin: '', manufacturer: '', model: '',
    variant: '', mileage: null, color: '', notes: ''
  })
}

async function createVehicle() {
  vehicleError.value = ''
  if (!form.customerId) {
    vehicleError.value = 'Bitte zuerst einen Kunden auswählen.'
    return
  }
  if (!vehicleForm.manufacturer.trim() || !vehicleForm.model.trim()) {
    vehicleError.value = 'Hersteller und Modell sind erforderlich.'
    return
  }
  vehicleSaving.value = true
  try {
    const vehicle: any = await apiFetch('/vehicles', {
      method: 'POST',
      body: {
        ...vehicleForm,
        customerId: form.customerId,
        licensePlate: vehicleForm.licensePlate || null,
        vin: vehicleForm.vin || null,
        variant: vehicleForm.variant || null,
        mileage: vehicleForm.mileage === null || vehicleForm.mileage === '' ? null : Number(vehicleForm.mileage),
        color: vehicleForm.color || null,
        notes: vehicleForm.notes || null
      }
    })
    await loadVehicles()
    form.vehicleId = vehicle.id
    showVehicleForm.value = false
    resetVehicleForm()
  } catch (e: any) {
    vehicleError.value = e.message
  } finally {
    vehicleSaving.value = false
  }
}

function addOperation() {
  form.operations.push({ title: '', description: '', estimatedMinutes: 60 })
}

function removeOperation(index: number) {
  if (form.operations.length > 1) form.operations.splice(index, 1)
}

async function save() {
  error.value = ''
  if (!form.customerId || !form.vehicleId || !form.title.trim()) {
    error.value = 'Kunde, Fahrzeug und Auftragsbezeichnung sind erforderlich.'
    return
  }
  saving.value = true
  try {
    const order: any = await apiFetch('/work-orders', {
      method: 'POST',
      body: {
        ...form,
        locationId: form.locationId || null,
        description: form.description || null,
        customerComplaint: form.customerComplaint || null,
        diagnosis: form.diagnosis || null,
        internalNotes: form.internalNotes || null,
        scheduledStart: form.scheduledStart ? new Date(form.scheduledStart).toISOString() : null,
        scheduledCompletion: form.scheduledCompletion ? new Date(form.scheduledCompletion).toISOString() : null,
        estimatedMinutes: Number(form.estimatedMinutes) || 0,
        operations: form.operations
          .filter((operation: any) => operation.title.trim())
          .map((operation: any) => ({
            title: operation.title,
            description: operation.description || null,
            estimatedMinutes: Number(operation.estimatedMinutes) || 0
          })),
        employeeIds: form.employeeIds
      }
    })
    await router.push(`/work-orders/${order.id}`)
  } catch (e: any) {
    error.value = e.message
  } finally {
    saving.value = false
  }
}

function nextWizard() {
  error.value = ''
  if (wizardStep.value === 1 && (!form.customerId || !form.vehicleId)) {
    error.value = 'Bitte zuerst Kunde und Fahrzeug auswählen.'
    return
  }
  if (wizardStep.value === 2 && !form.title.trim()) {
    error.value = 'Bitte eine Auftragsbezeichnung angeben.'
    return
  }
  wizardStep.value = Math.min(4, wizardStep.value + 1)
}

function previousWizard() {
  error.value = ''
  wizardStep.value = Math.max(1, wizardStep.value - 1)
}

watch(intakeMode, mode => {
  if (mode === 'wizard') wizardStep.value = 1
})

onMounted(load)
</script>

<template>
  <BackofficeFrame>
    <div v-if="loading" class="state">Auftragsmaske wird geladen…</div>
    <template v-else>
      <div class="head">
        <NuxtLink to="/work-orders" class="back">← Arbeitsaufträge</NuxtLink>
        <span>AUFTRAGSANNAHME</span>
        <h1>Neuen Werkstattauftrag anlegen</h1>
        <p>Kundenwunsch erfassen, Fahrzeug zuordnen und Arbeiten planen.</p>
      </div>

      <form class="form" @submit.prevent="save">
        <div v-if="error" class="error">{{ error }}</div>
        <div class="mode-picker">
          <div><strong>Auftragsanlage</strong><small>Ansicht auswählen</small></div>
          <div class="mode-buttons">
            <button type="button" :class="{ active: intakeMode === 'full' }" @click="intakeMode = 'full'">Komplettes Formular</button>
            <button type="button" :class="{ active: intakeMode === 'wizard' }" @click="intakeMode = 'wizard'">Wizard / Schritt für Schritt</button>
          </div>
        </div>

        <section v-if="intakeMode === 'full' || wizardStep === 1" class="card">
          <div class="section-head">
            <h2>1 · Kunde und Fahrzeug</h2>
            <button type="button" class="secondary" @click="showCustomerForm = true">＋ Neuer Kunde</button>
          </div>

          <div v-if="!selectedCustomer" class="customer-picker">
            <label class="wide">Kunden suchen
              <input v-model="customerSearch" placeholder="Name, Firma, Kundennummer oder E-Mail…">
            </label>
            <div class="search-results">
              <div v-if="customerLoading" class="hint">Kunden werden gesucht…</div>
              <template v-else>
                <button v-for="customer in customers" :key="customer.id" type="button" class="customer-result" @click="selectCustomer(customer)">
                  <span><strong>{{ customerName(customer) }}</strong><small>{{ customer.customerNumber }} · {{ customer.email || 'Keine E-Mail hinterlegt' }}</small></span>
                  <span>Auswählen →</span>
                </button>
              </template>
              <div v-if="!customerLoading && !customers.length" class="hint">Kein Kunde gefunden. Lege direkt einen neuen Kunden an.</div>
            </div>
          </div>

          <div v-else class="selected-customer">
            <div>
              <strong>{{ customerName(selectedCustomer) }}</strong>
              <small>{{ selectedCustomer.customerNumber }}<span v-if="selectedCustomer.email"> · {{ selectedCustomer.email }}</span></small>
            </div>
            <button type="button" class="link-button" @click="clearCustomer">Kunde wechseln</button>
          </div>

          <div v-if="selectedCustomer" class="vehicle-block">
            <div class="vehicle-head">
              <strong>Fahrzeug des Kunden</strong>
              <button type="button" class="secondary" @click="showVehicleForm = true">＋ Fahrzeug anlegen</button>
            </div>
            <div v-if="vehicles.length" class="vehicle-list">
              <button v-for="vehicle in vehicles" :key="vehicle.id" type="button" class="vehicle-option" :class="{ selected: form.vehicleId === vehicle.id }" @click="form.vehicleId = vehicle.id">
                <span><strong>{{ vehicle.licensePlate || 'Ohne Kennzeichen' }}</strong><small>{{ vehicleName(vehicle) }}<span v-if="vehicle.vin"> · VIN {{ vehicle.vin }}</span></small></span>
                <span>{{ form.vehicleId === vehicle.id ? '✓' : 'Auswählen' }}</span>
              </button>
            </div>
            <p v-else class="hint">Diesem Kunden ist noch kein aktives Fahrzeug zugeordnet. Lege jetzt das erste Fahrzeug an.</p>
            <button type="button" class="link-button foreign-toggle" @click="toggleForeignVehicleMode">{{ foreignVehicleMode ? '← Fahrzeug des Kunden anzeigen' : 'Fremdes Fahrzeug / anderes Fahrzeug wählen' }}</button>
            <div v-if="foreignVehicleMode" class="foreign-picker">
              <label>Alle Fahrzeuge durchsuchen
                <input v-model="foreignVehicleSearch" placeholder="Kennzeichen, VIN, Hersteller oder Modell…">
              </label>
              <div class="search-results">
                <div v-if="foreignVehicleLoading" class="hint">Fahrzeuge werden gesucht…</div>
                <template v-else>
                  <button v-for="vehicle in foreignVehicles" :key="vehicle.id" type="button" class="vehicle-option" :class="{ selected: form.vehicleId === vehicle.id }" @click="form.vehicleId = vehicle.id">
                    <span><strong>{{ vehicle.licensePlate || 'Ohne Kennzeichen' }}</strong><small>{{ vehicleName(vehicle) }}<span v-if="vehicle.currentOwner"> · aktueller Halter: {{ vehicle.currentOwner }}</span></small></span>
                    <span>{{ form.vehicleId === vehicle.id ? '✓' : 'Auswählen' }}</span>
                  </button>
                </template>
                <div v-if="!foreignVehicleLoading && !foreignVehicles.length" class="hint">Kein Fahrzeug gefunden.</div>
              </div>
            </div>
          </div>

          <div v-if="showCustomerForm" class="inline-create">
            <div class="inline-head"><h3>Neuen Kunden anlegen</h3><button type="button" class="link-button" @click="showCustomerForm = false">Schließen</button></div>
            <div v-if="customerError" class="error">{{ customerError }}</div>
            <div class="grid">
              <label>Kundentyp<select v-model="customerForm.customerType"><option value="private">Privatkunde</option><option value="business">Firma</option></select></label>
              <label v-if="customerForm.customerType === 'business'">Firma<input v-model="customerForm.companyName" required></label>
              <label>Vorname<input v-model="customerForm.firstName"></label>
              <label>Nachname<input v-model="customerForm.lastName" :required="customerForm.customerType === 'private'"></label>
              <label>E-Mail<input v-model="customerForm.email" type="email"></label>
              <label>Telefon<input v-model="customerForm.phone"></label>
              <label>Mobil<input v-model="customerForm.mobilePhone"></label>
              <label>Straße<input v-model="customerForm.street"></label>
              <label>PLZ<input v-model="customerForm.postalCode"></label>
              <label>Ort<input v-model="customerForm.city"></label>
              <label class="wide">Interner Hinweis<textarea v-model="customerForm.internalNotes" rows="2"></textarea></label>
            </div>
            <div class="inline-actions"><button type="button" class="secondary" @click="showCustomerForm = false">Abbrechen</button><button type="button" class="primary" :disabled="customerSaving" @click="createCustomer">{{ customerSaving ? 'Wird angelegt…' : 'Kunden anlegen und auswählen' }}</button></div>
          </div>

          <div v-if="showVehicleForm && selectedCustomer" class="inline-create">
            <div class="inline-head"><h3>Neues Fahrzeug anlegen</h3><button type="button" class="link-button" @click="showVehicleForm = false">Schließen</button></div>
            <p class="modal-context">Kunde: <strong>{{ customerName(selectedCustomer) }}</strong></p>
            <div v-if="vehicleError" class="error">{{ vehicleError }}</div>
            <div class="grid">
              <label>Fahrzeugart<select v-model="vehicleForm.vehicleType"><option value="Car">PKW</option><option value="Van">Transporter</option><option value="Truck">LKW</option><option value="Motorcycle">Motorrad</option><option value="Other">Sonstiges</option></select></label>
              <label>Kennzeichen<input v-model="vehicleForm.licensePlate"></label>
              <label>Hersteller<input v-model="vehicleForm.manufacturer" required placeholder="z. B. Volkswagen"></label>
              <label>Modell<input v-model="vehicleForm.model" required placeholder="z. B. Golf"></label>
              <label>Variante<input v-model="vehicleForm.variant"></label>
              <label>VIN<input v-model="vehicleForm.vin" maxlength="17" placeholder="17-stellige Fahrgestellnummer"></label>
              <label>Kilometerstand<input v-model.number="vehicleForm.mileage" type="number" min="0"></label>
              <label>Farbe<input v-model="vehicleForm.color"></label>
              <label class="wide">Hinweis<textarea v-model="vehicleForm.notes" rows="2"></textarea></label>
            </div>
            <div class="inline-actions"><button type="button" class="secondary" @click="showVehicleForm = false">Abbrechen</button><button type="button" class="primary" :disabled="vehicleSaving" @click="createVehicle">{{ vehicleSaving ? 'Wird angelegt…' : 'Fahrzeug anlegen und auswählen' }}</button></div>
          </div>

          <div class="grid compact-grid">
            <label v-if="locations.length > 1">Standort
              <select v-model="form.locationId"><option v-for="location in locations" :key="location.id" :value="location.id">{{ location.name }}</option></select>
            </label>
            <label>Priorität
              <select v-model="form.priority"><option value="Low">Niedrig</option><option value="Normal">Normal</option><option value="High">Hoch</option><option value="Urgent">Dringend</option></select>
            </label>
          </div>
        </section>

        <section v-if="intakeMode === 'full' || wizardStep === 2" class="card">
          <h2>2 · Auftrag und Termin</h2>
          <div class="grid">
            <label class="wide">Bezeichnung<input v-model="form.title" required placeholder="z. B. Inspektion und Bremsen prüfen"></label>
            <label>Geplanter Beginn<input v-model="form.scheduledStart" type="datetime-local"></label>
            <label>Geplante Fertigstellung<input v-model="form.scheduledCompletion" type="datetime-local"></label>
            <label>Geschätzte Arbeitszeit (Minuten)<input v-model.number="form.estimatedMinutes" type="number" min="0"></label>
            <label class="wide">Kundenbeanstandung<textarea v-model="form.customerComplaint" rows="3"></textarea></label>
            <label class="wide">Auftragsbeschreibung<textarea v-model="form.description" rows="3"></textarea></label>
            <label class="wide">Diagnose / Befund<textarea v-model="form.diagnosis" rows="3"></textarea></label>
            <label class="wide">Interner Hinweis<textarea v-model="form.internalNotes" rows="3"></textarea></label>
          </div>
        </section>

        <section v-if="intakeMode === 'full' || wizardStep === 3" class="card">
          <div class="section-head"><h2>3 · Arbeitspositionen</h2><button type="button" class="secondary" @click="addOperation">＋ Position</button></div>
          <div v-for="(operation, index) in form.operations" :key="index" class="operation">
            <div class="operation-title"><strong>Position {{ index + 1 }}</strong><button v-if="form.operations.length > 1" type="button" @click="removeOperation(index)">Entfernen</button></div>
            <div class="grid">
              <label>Titel<input v-model="operation.title" placeholder="z. B. Ölwechsel"></label>
              <label>Minuten<input v-model.number="operation.estimatedMinutes" type="number" min="1"></label>
              <label class="wide">Beschreibung<textarea v-model="operation.description" rows="2"></textarea></label>
            </div>
          </div>
        </section>

        <section v-if="intakeMode === 'full' || wizardStep === 4" class="card">
          <h2>4 · Zuständigkeit</h2>
          <div class="checks"><label v-for="employee in employees" :key="employee.id"><input v-model="form.employeeIds" type="checkbox" :value="employee.id"> {{ employee.firstName }} {{ employee.lastName }} · {{ employee.jobTitle || 'Mitarbeiter' }}</label></div>
        </section>

        <div v-if="intakeMode === 'wizard'" class="wizard-actions">
          <NuxtLink to="/work-orders" class="secondary">Abbrechen</NuxtLink>
          <button v-if="wizardStep > 1" type="button" class="secondary" @click="previousWizard">← Zurück</button>
          <span class="wizard-progress">Schritt {{ wizardStep }} von 4</span>
          <button v-if="wizardStep < 4" type="button" class="primary" @click="nextWizard">Weiter →</button>
          <button v-else class="primary" :disabled="saving || !form.customerId || !form.vehicleId">{{ saving ? 'Auftrag wird angelegt…' : 'Werkstattauftrag anlegen' }}</button>
        </div>
        <div v-else class="actions"><NuxtLink to="/work-orders" class="secondary">Abbrechen</NuxtLink><button class="primary" :disabled="saving || !form.customerId || !form.vehicleId">{{ saving ? 'Auftrag wird angelegt…' : 'Werkstattauftrag anlegen' }}</button></div>
      </form>
    </template>

  </BackofficeFrame>
</template>

<style scoped lang="scss">
.head{margin-bottom:22px}.back{display:block;color:#146f73;font-size:11px;font-weight:800;text-decoration:none;margin-bottom:18px}.head span{font-size:10px;letter-spacing:.13em;color:#96a2a8;font-weight:850}.head h1{font-size:26px;margin:8px 0 7px}.head p{font-size:12px;color:#7c8990;margin:0}.form{max-width:980px}.card{background:#fff;border:1px solid #e6ebed;border-radius:9px;padding:20px;margin-bottom:14px}.card h2{font-size:14px;margin:0 0 18px}.grid{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:15px}.grid label{display:flex;flex-direction:column;gap:7px;color:#657279;font-size:11px;font-weight:800}.grid .wide{grid-column:1/-1}.grid input,.grid select,.grid textarea{box-sizing:border-box;width:100%;border:1px solid #dfe6e8;border-radius:6px;background:#fff;padding:10px;font:inherit;font-size:12px}.grid textarea{resize:vertical}.compact-grid{margin-top:18px}.section-head,.operation-title,.actions,.vehicle-head,.inline-head{display:flex;align-items:center;justify-content:space-between}.mode-picker{display:flex;align-items:center;justify-content:space-between;gap:16px;background:#fff;border:1px solid #e6ebed;border-radius:9px;padding:13px 16px;margin-bottom:14px}.mode-picker>div:first-child{display:flex;flex-direction:column;gap:4px;font-size:11px}.mode-picker small{color:#8b979c;font-size:10px;font-weight:500}.mode-buttons{display:flex;gap:6px}.mode-buttons button{border:1px solid #dfe6e8;background:#fff;color:#657279;border-radius:6px;padding:8px 10px;font:inherit;font-size:10px;font-weight:800;cursor:pointer}.mode-buttons button.active{border-color:#146f73;background:#eaf6f6;color:#146f73}.secondary{border:1px solid #dfe6e8;background:#fff;color:#536168;border-radius:6px;padding:9px 12px;font:inherit;font-size:11px;font-weight:800;text-decoration:none;cursor:pointer}.primary{border:0;background:#146f73;color:#fff;border-radius:6px;padding:11px 15px;font:inherit;font-size:11px;font-weight:800;cursor:pointer}.primary:disabled{opacity:.55;cursor:not-allowed}.error{background:#fff0f0;border:1px solid #eccaca;color:#9b3f3f;border-radius:7px;padding:12px;margin-bottom:14px;font-size:11px}.hint{font-size:11px;color:#a16731}.customer-picker{margin-bottom:18px}.customer-picker>label{display:flex;flex-direction:column;gap:7px;color:#657279;font-size:11px;font-weight:800}.customer-picker input{border:1px solid #dfe6e8;border-radius:6px;padding:10px;font:inherit;font-size:12px}.search-results{border:1px solid #e6ebed;border-radius:7px;margin-top:8px;max-height:220px;overflow:auto}.customer-result,.vehicle-option{display:flex;align-items:center;justify-content:space-between;width:100%;border:0;border-bottom:1px solid #edf0f1;background:#fff;padding:11px 13px;text-align:left;color:#536168;font:inherit;font-size:10px;cursor:pointer}.customer-result:last-child,.vehicle-option:last-child{border-bottom:0}.customer-result:hover,.vehicle-option:hover,.vehicle-option.selected{background:#f0f8f8;color:#146f73}.customer-result span:first-child,.vehicle-option span:first-child{display:flex;flex-direction:column;gap:4px}.customer-result small,.vehicle-option small,.selected-customer small{font-size:10px;color:#8b979c;font-weight:500}.selected-customer{display:flex;justify-content:space-between;align-items:center;background:#f2f8f8;border:1px solid #d7ebeb;border-radius:7px;padding:13px;margin-bottom:18px}.selected-customer>div{display:flex;flex-direction:column;gap:5px}.link-button{border:0;background:transparent;color:#146f73;font:inherit;font-size:10px;font-weight:800;cursor:pointer}.vehicle-block{border-top:1px solid #edf0f1;padding-top:16px}.vehicle-head{font-size:11px;margin-bottom:9px}.vehicle-list{border:1px solid #e6ebed;border-radius:7px;overflow:hidden}.vehicle-option strong{font-size:11px}.foreign-toggle{display:block;margin-top:12px;padding:0}.foreign-picker{margin-top:12px}.foreign-picker>label{display:flex;flex-direction:column;gap:7px;color:#657279;font-size:11px;font-weight:800}.foreign-picker input{border:1px solid #dfe6e8;border-radius:6px;padding:10px;font:inherit;font-size:12px}.inline-create{margin-top:16px;padding:16px;background:#f7fbfb;border:1px solid #cfe6e6;border-radius:8px}.inline-head{margin-bottom:15px}.inline-head h3{font-size:13px;margin:0}.inline-actions{display:flex;justify-content:flex-end;gap:10px;margin-top:16px}.wizard-actions{display:flex;align-items:center;justify-content:flex-end;gap:10px;margin:20px 0}.wizard-progress{margin:0 8px;color:#8b979c;font-size:10px;font-weight:800}.modal-context{background:#f5f8f8;padding:10px;border-radius:6px;color:#657279;font-size:11px}.operation{background:#f7f9f9;border:1px solid #edf0f1;border-radius:7px;padding:14px;margin-top:12px}.operation-title{font-size:11px;margin-bottom:12px}.operation-title button{border:0;background:transparent;color:#a14949;font-size:10px;cursor:pointer}.checks{display:grid;grid-template-columns:repeat(2,1fr);gap:10px}.checks label{border:1px solid #e6ebed;border-radius:6px;padding:11px;font-size:11px;color:#536168}.actions{justify-content:flex-end;gap:10px;margin:20px 0}.state{text-align:center;background:#fff;border:1px solid #e6ebed;border-radius:9px;padding:40px;color:#8c999f}@media(max-width:700px){.grid,.checks{grid-template-columns:1fr}.grid .wide{grid-column:auto}.mode-picker{align-items:flex-start;flex-direction:column}.mode-buttons{width:100%;flex-direction:column}.mode-buttons button{width:100%}.selected-customer,.vehicle-head,.inline-head{align-items:flex-start;gap:10px;flex-direction:column}}
</style>
