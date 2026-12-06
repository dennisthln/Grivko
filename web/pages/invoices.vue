<script setup lang="ts">
import { apiFetch } from '~/services/api'
import { useAuthStore } from '~/stores/auth'

type InvoiceItem = { id?: string; itemType: number; description: string; quantity: number; unit: string; unitPriceNet: number; taxRate: number | null | ''; netTotal?: number; taxTotal?: number; grossTotal?: number }
type Invoice = { id: string; invoiceNumber: string; customerId: string; customerName?: string; customer?: Record<string, string>; workOrderId?: string | null; workOrderNumber?: string | null; status: number; paymentStatus: number; issueDate: string; dueDate: string; netTotal: number; taxTotal: number; grossTotal: number; paidTotal: number; outstandingTotal: number; notes?: string | null; items: InvoiceItem[]; payments?: Payment[] }
type Customer = { id: string; customerType?: number; firstName?: string; lastName?: string; companyName?: string; email?: string; customerNumber?: string }
type WorkOrder = { id: string; orderNumber?: string; title?: string; customerName?: string; status?: string | number }
type Payment = { id: string; amount: number; paidOn: string; method: string; reference?: string | null }
type InvoicePage = { items: Invoice[]; total: number; page: number; pageSize: number }

const auth = useAuthStore()
const canRead = computed(() => Boolean(auth.me?.permissions.includes('billing.read') || auth.me?.permissions.includes('billing.manage') || auth.me?.roles.some(role => role.toLowerCase() === 'owner / administrator')))
const canManage = computed(() => Boolean(auth.me?.permissions.includes('billing.manage') || auth.me?.roles.some(role => role.toLowerCase() === 'owner / administrator')))
const invoices = ref<Invoice[]>([])
const loading = ref(true)
const saving = ref(false)
const error = ref('')
const notice = ref('')
const search = ref('')
const statusFilter = ref('')
const paymentFilter = ref('')
const page = ref(1)
const pageSize = 25
const total = ref(0)
const createOpen = ref(false)
const selectedInvoice = ref<Invoice | null>(null)
const customers = ref<Customer[]>([])
const customerSearch = ref('')
const customerLoading = ref(false)
const workOrders = ref<WorkOrder[]>([])
const workOrderSearch = ref('')
const workOrderLoading = ref(false)
const mode = ref<'standalone' | 'work-order'>('standalone')
const draft = reactive({ customerId: '', workOrderId: '', dueDate: '', notes: '', items: [newItem()] })
const paymentDraft = reactive({ amount: '', paidOn: new Date().toISOString().slice(0, 10), method: 'Überweisung', reference: '' })
const paymentError = ref('')
const pdfUrl = ref('')
const pdfTitle = ref('')
let customerTimer: ReturnType<typeof setTimeout> | undefined
let workOrderTimer: ReturnType<typeof setTimeout> | undefined

function newItem(): InvoiceItem { return { itemType: 0, description: '', quantity: 1, unit: 'Stück', unitPriceNet: 0, taxRate: '' } }
function customerName(customer?: Customer | Record<string, string>) {
  if (!customer) return ''
  return customer.companyName || `${customer.firstName || ''} ${customer.lastName || ''}`.trim()
}
function money(value: number | string | null | undefined) { return new Intl.NumberFormat('de-DE', { style: 'currency', currency: 'EUR' }).format(Number(value || 0)) }
function date(value: string) { return value ? new Date(`${value.slice(0, 10)}T00:00:00`).toLocaleDateString('de-DE') : '—' }
function statusText(status: number) { return ({ 0: 'Entwurf', 1: 'Finalisiert', 2: 'Storniert' } as Record<number, string>)[status] || 'Unbekannt' }
function paymentText(status: number) { return ({ 0: 'Offen', 1: 'Teilbezahlt', 2: 'Bezahlt' } as Record<number, string>)[status] || 'Unbekannt' }
function roundCentsAwayFromZero(value: number) { return Math.floor((value + Number.EPSILON) * 100 + 0.5) / 100 }
function rowNet(item: InvoiceItem) { return roundCentsAwayFromZero(Math.max(0, Number(item.quantity) || 0) * Math.max(0, Number(item.unitPriceNet) || 0)) }
function rowTax(item: InvoiceItem) { return roundCentsAwayFromZero(rowNet(item) * Number(item.taxRate) / 100) }
function hasMissingTaxRate(items: InvoiceItem[]) { return items.some(item => item.taxRate === '' || item.taxRate === null || !Number.isFinite(Number(item.taxRate)) || Number(item.taxRate) < 0 || Number(item.taxRate) > 100) }
const previewNet = computed(() => draft.items.reduce((sum, item) => sum + rowNet(item), 0))
const previewTax = computed(() => draft.items.reduce((sum, item) => sum + rowTax(item), 0))
const previewGross = computed(() => previewNet.value + previewTax.value)
const filteredWorkOrders = computed(() => {
  const term = workOrderSearch.value.trim().toLocaleLowerCase('de-DE')
  return workOrders.value.filter(order => !term || `${order.orderNumber || ''} ${order.title || ''} ${order.customerName || ''}`.toLocaleLowerCase('de-DE').includes(term))
})
const summary = computed(() => ({
  count: total.value,
  open: invoices.value.filter(invoice => invoice.status === 1 && invoice.paymentStatus !== 2).length,
  due: invoices.value.filter(invoice => invoice.status === 1 && invoice.paymentStatus !== 2 && invoice.dueDate && invoice.dueDate < new Date().toISOString().slice(0, 10)).length,
  outstanding: invoices.value.reduce((sum, invoice) => sum + Number(invoice.outstandingTotal || 0), 0)
}))

function queryString() {
  const params = new URLSearchParams({ page: String(page.value), pageSize: String(pageSize) })
  if (search.value.trim()) params.set('search', search.value.trim())
  if (statusFilter.value !== '') params.set('status', statusFilter.value)
  if (paymentFilter.value !== '') params.set('paymentStatus', paymentFilter.value)
  return params.toString()
}
async function load() {
  if (!canRead.value) { loading.value = false; return }
  loading.value = true; error.value = ''
  try {
    const result = await apiFetch<InvoicePage>(`/invoices?${queryString()}`)
    invoices.value = result.items || []; total.value = result.total || 0
  } catch (e: any) { error.value = e?.message || 'Rechnungen konnten nicht geladen werden.' }
  finally { loading.value = false }
}
async function loadCustomers() {
  customerLoading.value = true
  try {
    const result = await apiFetch<{ items: Customer[] }>(`/customers?page=1&pageSize=20&search=${encodeURIComponent(customerSearch.value.trim())}`)
    customers.value = result.items || []
  } catch (e: any) { error.value = e?.message || 'Kundensuche ist momentan nicht verfügbar.' }
  finally { customerLoading.value = false }
}
async function loadWorkOrders() {
  workOrderLoading.value = true
  try { workOrders.value = await apiFetch<WorkOrder[]>(`/work-orders?search=${encodeURIComponent(workOrderSearch.value.trim())}`) }
  catch (e: any) { error.value = e?.message || 'Aufträge konnten nicht geladen werden.' }
  finally { workOrderLoading.value = false }
}
function openCreate() {
  Object.assign(draft, { customerId: '', workOrderId: '', dueDate: '', notes: '', items: [newItem()] })
  customerSearch.value = ''; workOrderSearch.value = ''; mode.value = 'standalone'; createOpen.value = true; notice.value = ''; loadCustomers()
}
function closeCreate() { if (!saving.value) createOpen.value = false }
function addItem() { draft.items.push(newItem()) }
function removeItem(index: number) { if (draft.items.length > 1) draft.items.splice(index, 1) }
async function createInvoice() {
  if (!canManage.value || saving.value) return
  saving.value = true; error.value = ''
  const common = { dueDate: draft.dueDate || null, notes: draft.notes.trim() || null }
  try {
    if (mode.value === 'work-order') {
      if (!draft.workOrderId) throw new Error('Wähle einen Werkstattauftrag aus.')
      await apiFetch('/invoices/from-work-order/' + encodeURIComponent(draft.workOrderId), { method: 'POST', body: common })
    } else {
      if (!draft.customerId) throw new Error('Wähle einen Kunden aus.')
      if (!draft.items.length || draft.items.some(item => !item.description.trim() || !item.unit.trim() || Number(item.quantity) <= 0 || Number(item.unitPriceNet) < 0) || hasMissingTaxRate(draft.items)) throw new Error('Prüfe Beschreibung, Menge, Einheit, Nettopreis und trage in jeder Position einen Steuersatz von 0 bis 100 % ein.')
      await apiFetch('/invoices', { method: 'POST', body: { customerId: draft.customerId, ...common, items: draft.items.map(item => ({ itemType: Number(item.itemType), description: item.description.trim(), quantity: Number(item.quantity), unit: item.unit.trim(), unitPriceNet: Number(item.unitPriceNet), taxRate: Number(item.taxRate) })) } })
    }
    createOpen.value = false; notice.value = 'Rechnungsentwurf wurde erstellt.'; await load()
  } catch (e: any) { error.value = e?.message || e?.data?.code || 'Rechnung konnte nicht erstellt werden.' }
  finally { saving.value = false }
}
async function openDetail(id: string) {
  error.value = ''; selectedInvoice.value = null; paymentError.value = ''
  try {
    selectedInvoice.value = await apiFetch<Invoice>(`/invoices/${encodeURIComponent(id)}`)
    if (selectedInvoice.value.status === 1) await loadPayments(selectedInvoice.value)
  }
  catch (e: any) { error.value = e?.message || 'Rechnungsdetails konnten nicht geladen werden.' }
}
async function saveDraft(invoice: Invoice) {
  if (!canManage.value || invoice.status !== 0 || saving.value) return
  if (!invoice.dueDate) { error.value = 'Lege ein Fälligkeitsdatum fest.'; return }
  if (hasMissingTaxRate(invoice.items)) { error.value = 'Trage in jeder Position einen Steuersatz von 0 bis 100 % ein.'; return }
  saving.value = true; error.value = ''
  try {
    const result = await apiFetch<Invoice>(`/invoices/${encodeURIComponent(invoice.id)}`, { method: 'PUT', body: { dueDate: invoice.dueDate || null, notes: invoice.notes || null, items: invoice.items.map(item => ({ itemType: Number(item.itemType), description: item.description.trim(), quantity: Number(item.quantity), unit: item.unit.trim(), unitPriceNet: Number(item.unitPriceNet), taxRate: Number(item.taxRate) })) } })
    selectedInvoice.value = result; notice.value = 'Entwurf gespeichert.'; await load()
  } catch (e: any) { error.value = e?.message || 'Entwurf konnte nicht gespeichert werden.' }
  finally { saving.value = false }
}
async function finalize(invoice: Invoice) {
  if (!canManage.value || invoice.status !== 0 || saving.value) return
  if (hasMissingTaxRate(invoice.items)) { error.value = 'Die Rechnung kann erst finalisiert werden, wenn jede Position einen Steuersatz von 0 bis 100 % hat.'; return }
  saving.value = true; error.value = ''
  try { selectedInvoice.value = await apiFetch<Invoice>(`/invoices/${encodeURIComponent(invoice.id)}/finalize`, { method: 'POST' }); notice.value = 'Rechnung wurde finalisiert.'; await load() }
  catch (e: any) { error.value = e?.message || 'Rechnung konnte nicht finalisiert werden.' }
  finally { saving.value = false }
}
async function loadPayments(invoice: Invoice) {
  try { invoice.payments = await apiFetch<Payment[]>(`/invoices/${encodeURIComponent(invoice.id)}/payments`) }
  catch (e: any) { paymentError.value = e?.message || 'Zahlungshistorie konnte nicht geladen werden.' }
}
async function addPayment(invoice: Invoice) {
  const amount = Number(paymentDraft.amount)
  if (!canManage.value || !amount || amount <= 0 || amount > Number(invoice.outstandingTotal) || saving.value) return
  saving.value = true; paymentError.value = ''
  try {
    selectedInvoice.value = await apiFetch<Invoice>(`/invoices/${encodeURIComponent(invoice.id)}/payments`, { method: 'POST', body: { amount, paidOn: paymentDraft.paidOn || null, method: paymentDraft.method.trim(), reference: paymentDraft.reference.trim() || null } })
    Object.assign(paymentDraft, { amount: '', paidOn: new Date().toISOString().slice(0, 10), method: 'Überweisung', reference: '' })
    if (selectedInvoice.value) await loadPayments(selectedInvoice.value)
    notice.value = 'Zahlung wurde erfasst.'; await load()
  } catch (e: any) { paymentError.value = e?.message || 'Zahlung konnte nicht erfasst werden.' }
  finally { saving.value = false }
}
async function viewPdf(invoice: Invoice) {
  error.value = ''
  try {
    const blob = await apiFetch<Blob>(`/invoices/${encodeURIComponent(invoice.id)}/pdf`, { responseType: 'blob' as any })
    if (pdfUrl.value) URL.revokeObjectURL(pdfUrl.value)
    pdfUrl.value = URL.createObjectURL(blob); pdfTitle.value = `${invoice.invoiceNumber} – Rechnung`
  } catch (e: any) { error.value = e?.message || 'PDF konnte nicht geladen werden.' }
}
function closePdf() { if (pdfUrl.value) URL.revokeObjectURL(pdfUrl.value); pdfUrl.value = '' }
function chooseInvoice(invoice: Invoice) { openDetail(invoice.id) }

watch([search, statusFilter, paymentFilter], () => { page.value = 1; load() })
watch(page, load)
watch(customerSearch, () => { clearTimeout(customerTimer); customerTimer = setTimeout(loadCustomers, 250) })
watch(workOrderSearch, () => { clearTimeout(workOrderTimer); workOrderTimer = setTimeout(loadWorkOrders, 250) })
watch(mode, value => { if (value === 'work-order' && !workOrders.value.length) loadWorkOrders() })
onMounted(async () => { await auth.loadMe(); await load() })
onBeforeUnmount(() => { closePdf(); clearTimeout(customerTimer); clearTimeout(workOrderTimer) })
</script>

<template>
  <BackofficeFrame>
    <PdfViewer v-if="pdfUrl" :src="pdfUrl" :title="pdfTitle" @close="closePdf" />
    <header class="page-head">
      <div><span class="eyebrow">FINANZEN</span><h1>Rechnungen</h1><p>Entwürfe, offene Beträge und Zahlungseingänge im Überblick.</p></div>
      <button v-if="canManage" class="button primary" type="button" @click="openCreate">＋ Rechnung erstellen</button>
    </header>
    <div v-if="!canRead" class="state error" role="alert">Du hast keine Berechtigung, Rechnungen dieses Mandanten einzusehen.</div>
    <p v-if="error" class="alert error" role="alert">{{ error }}</p>
    <p v-if="notice" class="alert success" role="status">{{ notice }}</p>
    <template v-if="canRead">
      <section class="summary-grid" aria-label="Rechnungsübersicht">
        <article class="summary"><span>Rechnungen</span><strong>{{ summary.count }}</strong><small>Treffer gemäß Filter</small></article>
        <article class="summary"><span>Offen</span><strong>{{ summary.open }}</strong><small>Aktuelle Ergebnisseite</small></article>
        <article class="summary"><span>Überfällig</span><strong>{{ summary.due }}</strong><small>Aktuelle Ergebnisseite</small></article>
        <article class="summary"><span>Offener Betrag</span><strong>{{ money(summary.outstanding) }}</strong><small>Aktuelle Ergebnisseite</small></article>
      </section>
      <section class="panel">
        <div class="toolbar"><div><h2>Rechnungsübersicht</h2><p>Suche und Filter berücksichtigen ausschließlich deinen Mandanten.</p></div><button class="button secondary" type="button" :disabled="loading" @click="load">Aktualisieren</button></div>
        <div class="filters"><label class="search-field">Suche<input v-model="search" type="search" placeholder="Rechnungsnummer oder Kunde" autocomplete="off"></label><label>Status<select v-model="statusFilter"><option value="">Alle Status</option><option value="0">Entwurf</option><option value="1">Finalisiert</option><option value="2">Storniert</option></select></label><label>Zahlung<select v-model="paymentFilter"><option value="">Alle Zahlungen</option><option value="0">Offen</option><option value="1">Teilbezahlt</option><option value="2">Bezahlt</option></select></label></div>
        <div v-if="loading" class="state" role="status" aria-live="polite">Rechnungen werden geladen…</div>
        <div v-else-if="!invoices.length" class="state"><strong>{{ search || statusFilter || paymentFilter ? 'Keine passenden Rechnungen' : 'Noch keine Rechnungen vorhanden' }}</strong><span>{{ search || statusFilter || paymentFilter ? 'Passe die Suche oder Filter an.' : 'Erstelle einen Entwurf für einen Kunden oder aus einem Werkstattauftrag.' }}</span></div>
        <div v-else class="invoice-list" role="list" aria-label="Rechnungen">
          <article v-for="invoice in invoices" :key="invoice.id" class="invoice-row" role="listitem">
            <button type="button" class="invoice-main" @click="chooseInvoice(invoice)"><strong>{{ invoice.invoiceNumber || 'Entwurf' }}</strong><span>{{ invoice.customerName || customerName(invoice.customer) || 'Kunde' }}</span><small>{{ invoice.workOrderNumber ? `Auftrag ${invoice.workOrderNumber}` : invoice.workOrderId ? 'Werkstattauftrag verknüpft' : 'Ohne Auftrag' }} · Fällig {{ date(invoice.dueDate) }}</small></button>
            <div class="invoice-amount"><strong>{{ money(invoice.grossTotal) }}</strong><small v-if="invoice.status === 1">Offen: {{ money(invoice.outstandingTotal) }}</small></div>
            <div class="badges"><span class="badge" :class="{ finalized: invoice.status === 1, cancelled: invoice.status === 2 }">{{ statusText(invoice.status) }}</span><span class="badge" :class="{ unpaid: invoice.paymentStatus !== 2 }">{{ paymentText(invoice.paymentStatus) }}</span></div>
            <button class="button secondary row-action" type="button" @click="chooseInvoice(invoice)">Details</button>
          </article>
        </div>
        <nav v-if="total > pageSize" class="pagination" aria-label="Seitennavigation"><button class="button secondary" type="button" :disabled="page <= 1 || loading" @click="page--">Zurück</button><span>Seite {{ page }} von {{ Math.ceil(total / pageSize) }}</span><button class="button secondary" type="button" :disabled="page >= Math.ceil(total / pageSize) || loading" @click="page++">Weiter</button></nav>
      </section>
    </template>

    <div v-if="createOpen" class="overlay" role="presentation" @click.self="closeCreate">
      <section class="dialog wide" role="dialog" aria-modal="true" aria-labelledby="create-title">
        <div class="dialog-head"><div><span class="eyebrow">NEUER ENTWURF</span><h2 id="create-title">Rechnung erstellen</h2></div><button class="icon-button" type="button" aria-label="Dialog schließen" @click="closeCreate">×</button></div>
        <div class="segmented" aria-label="Erstellungsart"><button type="button" :aria-pressed="mode === 'standalone'" :class="{ active: mode === 'standalone' }" @click="mode = 'standalone'">Ohne Auftrag</button><button type="button" :aria-pressed="mode === 'work-order'" :class="{ active: mode === 'work-order' }" @click="mode = 'work-order'">Aus Werkstattauftrag</button></div>
        <div v-if="mode === 'standalone'" class="form-section">
          <label>Kunde suchen<input v-model="customerSearch" type="search" placeholder="Name, Firma oder E-Mail" autocomplete="off"></label>
          <div class="lookup" role="listbox" aria-label="Suchergebnisse Kunden"><div v-if="customerLoading" class="lookup-state">Kunden werden gesucht…</div><button v-for="customer in customers" :key="customer.id" type="button" role="option" :aria-selected="draft.customerId === customer.id" :class="{ selected: draft.customerId === customer.id }" @click="draft.customerId = customer.id"><strong>{{ customerName(customer) || 'Unbenannter Kunde' }}</strong><small>{{ customer.customerNumber || '' }} {{ customer.email ? `· ${customer.email}` : '' }}</small></button><div v-if="!customerLoading && !customers.length" class="lookup-state">Keine Kunden gefunden.</div></div>
          <p v-if="draft.customerId" class="selection-hint">Ausgewählt: {{ customerName(customers.find(customer => customer.id === draft.customerId)) }}</p>
          <div class="field-grid"><label>Fällig am<input v-model="draft.dueDate" type="date"></label><label>Notiz<textarea v-model="draft.notes" rows="2" maxlength="2000"></textarea></label></div>
          <div class="positions-head"><h3>Positionen</h3><button class="button secondary" type="button" @click="addItem">＋ Position</button></div>
          <div v-for="(item, index) in draft.items" :key="index" class="position-editor">
            <label>Typ<select v-model.number="item.itemType"><option :value="0">Arbeitsleistung</option><option :value="1">Ersatzteil</option><option :value="2">Fremdleistung</option><option :value="3">Material</option><option :value="4">Sonstiges</option></select></label>
            <label class="description-field">Beschreibung<input v-model="item.description" required maxlength="500"></label>
            <label>Menge<input v-model.number="item.quantity" type="number" min="0.01" step="0.01" required></label>
            <label>Einheit<input v-model="item.unit" required maxlength="30"></label>
            <label>Netto je Einheit<input v-model.number="item.unitPriceNet" type="number" min="0" step="0.01" required></label>
            <label>Steuer %<input v-model.number="item.taxRate" type="number" min="0" max="100" step="0.01" required></label>
            <button v-if="draft.items.length > 1" class="remove-button" type="button" :aria-label="`Position ${index + 1} entfernen`" @click="removeItem(index)">Entfernen</button>
          </div>
          <div class="preview" aria-live="polite"><span>Vorschau, verbindlich sind die Serverwerte</span><dl><div><dt>Netto</dt><dd>{{ money(previewNet) }}</dd></div><div><dt>Steuer</dt><dd>{{ money(previewTax) }}</dd></div><div class="total"><dt>Brutto</dt><dd>{{ money(previewGross) }}</dd></div></dl></div>
        </div>
        <div v-else class="form-section"><label>Auftrag suchen<input v-model="workOrderSearch" type="search" placeholder="Auftragsnummer, Kunde oder Fahrzeug" autocomplete="off"></label><div class="lookup" role="listbox" aria-label="Suchergebnisse Werkstattaufträge"><div v-if="workOrderLoading" class="lookup-state">Aufträge werden gesucht…</div><button v-for="order in filteredWorkOrders" :key="order.id" type="button" role="option" :aria-selected="draft.workOrderId === order.id" :class="{ selected: draft.workOrderId === order.id }" @click="draft.workOrderId = order.id"><strong>{{ order.orderNumber || 'Werkstattauftrag' }}</strong><small>{{ order.customerName || order.title || order.id }}</small></button><div v-if="!workOrderLoading && !filteredWorkOrders.length" class="lookup-state">Keine passenden Aufträge gefunden.</div></div><p class="hint">Die freigegebenen Auftragspositionen werden vom Server übernommen.</p><div class="field-grid"><label>Fällig am<input v-model="draft.dueDate" type="date"></label><label>Notiz<textarea v-model="draft.notes" rows="2" maxlength="2000"></textarea></label></div></div>
        <p v-if="error" class="alert error" role="alert">{{ error }}</p>
        <div class="dialog-actions"><button class="button secondary" type="button" :disabled="saving" @click="closeCreate">Abbrechen</button><button class="button primary" type="button" :disabled="saving || (mode === 'standalone' ? !draft.customerId || draft.items.some(item => !item.description.trim()) : !draft.workOrderId)" @click="createInvoice">{{ saving ? 'Wird erstellt…' : 'Entwurf erstellen' }}</button></div>
      </section>
    </div>

    <div v-if="selectedInvoice" class="overlay" role="presentation" @click.self="selectedInvoice = null">
      <section class="dialog wide" role="dialog" aria-modal="true" :aria-labelledby="'invoice-' + selectedInvoice.id">
        <div class="dialog-head"><div><span class="eyebrow">{{ selectedInvoice.invoiceNumber || 'RECHNUNGSENTWURF' }}</span><h2 :id="'invoice-' + selectedInvoice.id">Rechnungsdetails</h2><p>{{ selectedInvoice.customerName || customerName(selectedInvoice.customer) || 'Kunde' }} · {{ selectedInvoice.workOrderNumber || (selectedInvoice.workOrderId ? 'Werkstattauftrag verknüpft' : 'Ohne Auftrag') }}</p></div><button class="icon-button" type="button" aria-label="Details schließen" @click="selectedInvoice = null">×</button></div>
        <div class="detail-status"><span class="badge" :class="{ finalized: selectedInvoice.status === 1, cancelled: selectedInvoice.status === 2 }">{{ statusText(selectedInvoice.status) }}</span><span class="badge" :class="{ unpaid: selectedInvoice.paymentStatus !== 2 }">{{ paymentText(selectedInvoice.paymentStatus) }}</span><span>Rechnungsdatum {{ date(selectedInvoice.issueDate) }}</span></div>
        <div v-if="selectedInvoice.status === 0 && canManage" class="field-grid"><label>Fällig am<input v-model="selectedInvoice.dueDate" type="date" required></label><label>Notiz<textarea v-model="selectedInvoice.notes" rows="2"></textarea></label></div>
        <p v-else-if="selectedInvoice.notes" class="notes">{{ selectedInvoice.notes }}</p>
        <p v-if="selectedInvoice.status === 0 && selectedInvoice.workOrderId" class="hint">Dieser Entwurf stammt aus einem Werkstattauftrag. Positionen und Beträge sind schreibgeschützt und bleiben an die freigegebenen Auftragsdaten gebunden.</p>
        <div class="detail-lines"><div class="detail-line headings"><span>Position</span><span>Menge</span><span>Netto</span><span>Steuer</span><span>Brutto</span></div><div v-for="item in selectedInvoice.items" :key="item.id || item.description" class="detail-line"><span><strong>{{ item.description }}</strong><small>{{ ['Arbeitsleistung', 'Ersatzteil', 'Fremdleistung', 'Material', 'Sonstiges'][item.itemType] || 'Position' }} · {{ money(item.unitPriceNet) }} / {{ item.unit }}</small></span><span>{{ item.quantity }} {{ item.unit }}</span><span>{{ money(item.netTotal ?? Number(item.quantity) * Number(item.unitPriceNet)) }}</span><span>{{ Number(item.taxRate) }} %</span><span>{{ money(item.grossTotal ?? Number(item.netTotal || 0) * (1 + Number(item.taxRate) / 100)) }}</span></div></div>
        <dl class="totals"><div><dt>Netto</dt><dd>{{ money(selectedInvoice.netTotal) }}</dd></div><div><dt>Steuer</dt><dd>{{ money(selectedInvoice.taxTotal) }}</dd></div><div><dt>Brutto</dt><dd>{{ money(selectedInvoice.grossTotal) }}</dd></div><div><dt>Bereits bezahlt</dt><dd>{{ money(selectedInvoice.paidTotal) }}</dd></div><div class="total"><dt>Offen</dt><dd>{{ money(selectedInvoice.outstandingTotal) }}</dd></div></dl>
        <section v-if="selectedInvoice.status === 1" class="payments"><h3>Zahlungen</h3><div v-if="paymentError" class="alert error" role="alert">{{ paymentError }}</div><div v-if="selectedInvoice.payments?.length" class="payment-list"><div v-for="payment in selectedInvoice.payments" :key="payment.id"><span>{{ date(payment.paidOn) }} · {{ payment.method }}<small v-if="payment.reference">{{ payment.reference }}</small></span><strong>{{ money(payment.amount) }}</strong></div></div><p v-else class="muted">{{ paymentError ? '' : 'Zahlungshistorie wird geladen oder es liegen keine Zahlungen vor.' }}</p><form v-if="canManage && selectedInvoice.outstandingTotal > 0" class="payment-form" @submit.prevent="addPayment(selectedInvoice)"><label>Betrag<input v-model.number="paymentDraft.amount" type="number" min="0.01" :max="selectedInvoice.outstandingTotal" step="0.01" required></label><label>Zahlungseingang<input v-model="paymentDraft.paidOn" type="date" required></label><label>Zahlungsart<input v-model="paymentDraft.method" required maxlength="100"></label><label>Referenz<input v-model="paymentDraft.reference" maxlength="200"></label><button class="button primary" type="submit" :disabled="saving || !paymentDraft.amount || Number(paymentDraft.amount) > Number(selectedInvoice.outstandingTotal)">{{ saving ? 'Wird gespeichert…' : 'Zahlung erfassen' }}</button></form></section>
        <div v-if="error" class="alert error" role="alert">{{ error }}</div>
        <div class="dialog-actions"><button class="button secondary" type="button" @click="viewPdf(selectedInvoice)">PDF ansehen</button><span class="action-spacer"></span><button v-if="canManage && selectedInvoice.status === 0" class="button secondary" type="button" :disabled="saving" @click="saveDraft(selectedInvoice)">Entwurf speichern</button><button v-if="canManage && selectedInvoice.status === 0" class="button primary" type="button" :disabled="saving" @click="finalize(selectedInvoice)">{{ saving ? 'Wird finalisiert…' : 'Finalisieren' }}</button></div>
      </section>
    </div>
  </BackofficeFrame>
</template>

<style scoped lang="scss">
.page-head{display:flex;justify-content:space-between;align-items:flex-end;gap:20px;margin-bottom:24px}.eyebrow{font-size:10px;letter-spacing:.13em;color:#849198;font-weight:800}.page-head h1{font-size:26px;margin:7px 0;letter-spacing:-.04em}.page-head p,.toolbar p,.dialog-head p{font-size:13px;color:var(--color-text-muted,#748087);margin:0}.button{min-height:42px;border:1px solid transparent;border-radius:8px;padding:9px 14px;font:inherit;font-size:13px;font-weight:700;cursor:pointer}.button:disabled{opacity:.55;cursor:not-allowed}.primary{background:#146f73;color:white}.secondary{background:var(--color-surface,#fff);border-color:var(--color-border,#dce3e5);color:var(--color-text-main,#34434a)}.summary-grid{display:grid;grid-template-columns:repeat(4,minmax(0,1fr));gap:12px;margin-bottom:16px}.summary,.panel{background:var(--color-surface,#fff);border:1px solid var(--color-border,#e2e8ea);border-radius:11px}.summary{padding:16px}.summary span,.summary small{display:block;color:var(--color-text-muted,#7b888e);font-size:12px}.summary strong{display:block;font-size:23px;margin:7px 0}.panel{padding:20px}.toolbar{display:flex;justify-content:space-between;align-items:center;gap:12px}.toolbar h2{margin:0 0 5px;font-size:17px}.filters{display:grid;grid-template-columns:minmax(220px,1fr) 190px 190px;gap:12px;margin:20px 0}.filters label,.form-section label,.field-grid label,.position-editor label,.payment-form label{display:grid;gap:6px;color:var(--color-text-main,#34434a);font-size:12px;font-weight:700}.filters input,.filters select,.form-section input,.form-section select,.form-section textarea,.field-grid input,.field-grid textarea,.position-editor input,.position-editor select,.payment-form input{width:100%;min-height:42px;padding:9px 11px;border:1px solid var(--color-border,#d9e1e3);border-radius:7px;background:var(--color-surface,#fff);color:var(--color-text-main,#34434a);font:inherit;font-size:14px}.state{display:grid;justify-items:center;gap:8px;padding:38px 15px;color:var(--color-text-muted,#77848a);text-align:center}.state strong{color:var(--color-text-main,#34434a)}.invoice-list{border-top:1px solid var(--color-border,#e6ebed)}.invoice-row{display:grid;grid-template-columns:minmax(180px,1fr) auto auto auto;align-items:center;gap:20px;padding:15px 4px;border-bottom:1px solid var(--color-border,#e9edef)}.invoice-main{display:grid;gap:4px;text-align:left;background:none;border:0;padding:0;color:inherit;cursor:pointer}.invoice-main strong{font-size:14px;color:var(--color-text-main,#34434a)}.invoice-main span{font-size:13px}.invoice-main small,.invoice-amount small{font-size:11px;color:var(--color-text-muted,#7b888e)}.invoice-amount{text-align:right;display:grid;gap:4px;white-space:nowrap}.badges{display:flex;flex-wrap:wrap;gap:6px}.badge{display:inline-flex;align-items:center;min-height:25px;padding:4px 8px;border-radius:6px;background:#edf1f2;color:#59676d;font-size:11px;font-weight:700;white-space:nowrap}.badge.finalized{background:#e5f2ef;color:#146f73}.badge.unpaid{background:#fff3e5;color:#995d19}.badge.cancelled{background:#f4e9e9;color:#8e4545}.pagination{display:flex;align-items:center;justify-content:center;gap:15px;padding-top:16px;font-size:13px}.alert{padding:11px 13px;border-radius:8px;font-size:13px;margin:12px 0}.error{background:#fff0ef;border:1px solid #f1c7c3;color:#973d35}.success{background:#eaf5ef;border:1px solid #cce5d5;color:#246642}.overlay{position:fixed;inset:0;z-index:1000;display:grid;place-items:center;padding:18px;background:rgba(22,34,39,.48)}.dialog{width:min(100%,560px);max-height:min(92dvh,900px);overflow:auto;padding:22px;border-radius:13px;background:var(--color-surface,#fff);box-shadow:0 18px 60px #10252b33}.dialog.wide{width:min(100%,900px)}.dialog-head{display:flex;justify-content:space-between;gap:16px;margin-bottom:17px}.dialog-head h2{font-size:20px;margin:5px 0}.icon-button{width:42px;height:42px;border:0;background:#f0f3f4;border-radius:8px;font-size:25px;cursor:pointer}.segmented{display:flex;gap:6px;padding:4px;background:#f0f3f4;border-radius:9px}.segmented button{flex:1;min-height:42px;border:0;border-radius:7px;background:transparent;font:inherit;font-size:13px;cursor:pointer}.segmented button.active{background:white;box-shadow:0 1px 5px #1e30351c;font-weight:700}.form-section{padding:18px 0}.lookup{display:grid;max-height:190px;overflow:auto;margin-top:8px;border:1px solid var(--color-border,#dce3e5);border-radius:8px}.lookup button{display:grid;gap:4px;padding:10px 12px;text-align:left;border:0;border-bottom:1px solid #edf0f1;background:white;cursor:pointer;min-height:54px}.lookup button.selected{background:#eaf4f2}.lookup button small,.lookup-state,.selection-hint,.hint{color:var(--color-text-muted,#758188);font-size:12px}.lookup-state{padding:15px}.selection-hint{margin:8px 0}.field-grid{display:grid;grid-template-columns:1fr 2fr;gap:12px;margin-top:14px}.positions-head{display:flex;align-items:center;justify-content:space-between;margin:20px 0 10px}.positions-head h3,.payments h3{margin:0;font-size:15px}.position-editor{display:grid;grid-template-columns:1.1fr 2fr .8fr .9fr 1.1fr .8fr auto;align-items:end;gap:9px;margin:10px 0;padding:12px;background:#f7f9f9;border-radius:9px}.position-editor label{font-size:11px}.position-editor input,.position-editor select{min-height:40px;padding:8px;font-size:13px}.remove-button{border:0;background:transparent;color:#9a403b;padding:10px 3px;cursor:pointer}.preview{display:flex;justify-content:space-between;align-items:center;gap:15px;margin-top:14px;padding:14px;background:#f1f6f5;border-radius:9px}.preview>span{font-size:12px;color:#58696e}.preview dl,.totals{margin:0;min-width:220px}.preview dl>div,.totals>div{display:flex;justify-content:space-between;gap:30px;padding:4px 0;font-size:13px}.preview dt,.totals dt{color:#66747a}.preview dd,.totals dd{margin:0;font-weight:700}.preview .total,.totals .total{border-top:1px solid #d5e0df;padding-top:8px;font-weight:800}.dialog-actions{display:flex;align-items:center;gap:9px;padding-top:17px;border-top:1px solid var(--color-border,#e8edef)}.dialog-actions .action-spacer{flex:1}.detail-status{display:flex;align-items:center;gap:8px;flex-wrap:wrap;margin-bottom:16px;font-size:12px;color:var(--color-text-muted,#758188)}.detail-lines{margin:18px 0 12px;border-top:1px solid var(--color-border,#e5eaec)}.detail-line{display:grid;grid-template-columns:minmax(180px,1fr) 100px 100px 75px 100px;align-items:center;gap:10px;padding:12px 4px;border-bottom:1px solid #edf0f1;font-size:13px}.detail-line:first-child{font-weight:700;color:#738087}.detail-line span:first-child strong,.detail-line span:first-child small{display:block}.detail-line small{margin-top:4px;color:#7e8a90;font-size:11px}.detail-line:not(.headings) span:not(:first-child){white-space:nowrap}.totals{margin-left:auto;width:min(100%,300px)}.payments{margin-top:22px;padding-top:17px;border-top:1px solid var(--color-border,#e5eaec)}.payment-list>div{display:flex;justify-content:space-between;gap:15px;padding:11px 0;border-bottom:1px solid #edf0f1;font-size:13px}.payment-list small{display:block;color:#78868c;margin-top:3px}.muted,.notes{color:#748087;font-size:13px}.payment-form{display:grid;grid-template-columns:repeat(4,minmax(120px,1fr));align-items:end;gap:10px;margin-top:15px}.payment-form .button{grid-column:1/-1}.hint{margin:10px 0}.notes{white-space:pre-wrap}
@media(max-width:850px){.summary-grid{grid-template-columns:repeat(2,minmax(0,1fr))}.position-editor{grid-template-columns:repeat(3,minmax(0,1fr))}.position-editor .description-field{grid-column:span 2}.payment-form{grid-template-columns:repeat(2,minmax(0,1fr))}}
@media(max-width:600px){.page-head{align-items:flex-start;flex-direction:column}.page-head .button{width:100%}.summary-grid{gap:8px}.summary{padding:13px}.summary strong{font-size:19px}.summary small{font-size:10px}.panel{padding:14px}.toolbar{align-items:flex-start}.filters{grid-template-columns:1fr}.invoice-row{grid-template-columns:minmax(0,1fr) auto;gap:10px}.invoice-amount{text-align:left}.badges{grid-column:1/-1}.row-action{grid-column:2;grid-row:1}.dialog{padding:16px}.field-grid{grid-template-columns:1fr}.position-editor{grid-template-columns:repeat(2,minmax(0,1fr))}.position-editor .description-field{grid-column:span 2}.preview{align-items:flex-start;flex-direction:column}.preview dl{width:100%}.detail-line{grid-template-columns:minmax(0,1fr) auto}.detail-line span:nth-child(3),.detail-line span:nth-child(4){display:none}.detail-line.headings span:nth-child(2){display:none}.payment-form{grid-template-columns:1fr}.dialog-actions{flex-wrap:wrap}.dialog-actions .action-spacer{display:none}}
</style>
