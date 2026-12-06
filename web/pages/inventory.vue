<script setup lang="ts">
import { apiFetch } from '~/services/api'

const products = ref<any[]>([])
const stocks = ref<any[]>([])
const loading = ref(true)
const saving = ref(false)
const error = ref('')
const showForm = ref(false)
const form = reactive({ partNumber: '', name: '', category: '', unit: 'Stk.', minimumStock: 0, purchasePriceNet: 0, salesPriceNet: 0, taxRate: 19 })

async function load() {
  loading.value = true
  error.value = ''
  try {
    ;[products.value, stocks.value] = await Promise.all([apiFetch<any[]>('/inventory/products'), apiFetch<any[]>('/inventory/stocks')])
  } catch (e: any) { error.value = e?.message || 'Lagerdaten konnten nicht geladen werden.' } finally { loading.value = false }
}

async function createProduct() {
  saving.value = true
  error.value = ''
  try {
    await apiFetch('/inventory/products', { method: 'POST', body: { ...form } })
    Object.assign(form, { partNumber: '', name: '', category: '', unit: 'Stk.', minimumStock: 0, purchasePriceNet: 0, salesPriceNet: 0, taxRate: 19 })
    showForm.value = false
    await load()
  } catch (e: any) { error.value = e?.data?.code || e?.message || 'Produkt konnte nicht angelegt werden.' } finally { saving.value = false }
}

onMounted(load)
</script>

<template>
  <BackofficeFrame>
    <div class="head"><div><span>LAGER</span><h1>Teile & Bestände</h1><p>Bestände standortbezogen verwalten und Teile nachvollziehbar Aufträgen zuordnen.</p></div><button class="primary" @click="showForm = !showForm">＋ Produkt anlegen</button></div>
    <p v-if="error" class="error">{{ error }}</p>
    <section v-if="showForm" class="panel form"><h2>Neues Produkt</h2><div class="grid"><label>Teilenummer<input v-model="form.partNumber" /></label><label>Bezeichnung<input v-model="form.name" /></label><label>Kategorie<input v-model="form.category" /></label><label>Einheit<input v-model="form.unit" /></label><label>Mindestbestand<input v-model.number="form.minimumStock" type="number" min="0" step="0.001" /></label><label>Einkauf netto<input v-model.number="form.purchasePriceNet" type="number" min="0" step="0.01" /></label><label>Verkauf netto<input v-model.number="form.salesPriceNet" type="number" min="0" step="0.01" /></label><label>Steuersatz<input v-model.number="form.taxRate" type="number" min="0" step="0.01" /></label></div><div class="actions"><button class="secondary" @click="showForm = false">Abbrechen</button><button class="primary" :disabled="saving" @click="createProduct">{{ saving ? 'Speichern…' : 'Speichern' }}</button></div></section>
    <section class="stats"><div class="stat"><small>Artikel</small><strong>{{ products.length }}</strong><span>aktive Produkte</span></div><div class="stat"><small>Bestandspositionen</small><strong>{{ stocks.length }}</strong><span>je Standort</span></div><div class="stat warning"><small>Niedrigbestand</small><strong>{{ stocks.filter(x => x.availableQuantity <= x.minimumStock).length }}</strong><span>Nachbestellung prüfen</span></div></section>
    <section class="panel"><div class="panel-head"><h2>Bestandsübersicht</h2><button class="link" @click="load">↻ Aktualisieren</button></div><div v-if="loading" class="empty">Lagerdaten werden geladen…</div><div v-else-if="!stocks.length" class="empty">Noch keine Bestände erfasst. Lege ein Produkt an und buche einen Wareneingang über die API.</div><div v-else class="table"><div class="tr th"><span>Artikel</span><span>Standort</span><span>Bestand</span><span>Reserviert</span><span>Verfügbar</span><span>Status</span></div><div v-for="stock in stocks" :key="stock.id" class="tr"><span><strong>{{ stock.productName }}</strong><small>{{ stock.partNumber }}</small></span><span>{{ stock.locationName }}</span><span>{{ stock.quantity }} {{ stock.unit }}</span><span>{{ stock.reservedQuantity }} {{ stock.unit }}</span><span>{{ stock.availableQuantity }} {{ stock.unit }}</span><span><em :class="{ low: stock.availableQuantity <= stock.minimumStock }">{{ stock.availableQuantity <= stock.minimumStock ? 'Niedrigbestand' : 'Verfügbar' }}</em></span></div></div></section>
    <section class="panel"><div class="panel-head"><h2>Produktkatalog</h2><span class="muted">Preise netto</span></div><div class="product-grid"><div v-for="product in products" :key="product.id" class="product"><div><strong>{{ product.name }}</strong><small>{{ product.partNumber }} · {{ product.category || 'Ohne Kategorie' }}</small></div><b>{{ Number(product.salesPriceNet).toFixed(2) }} €</b></div></div></section>
  </BackofficeFrame>
</template>

<style scoped lang="scss">
.head{display:flex;justify-content:space-between;align-items:end;margin-bottom:26px}.head span{font-size:10px;letter-spacing:.13em;color:#96a2a8;font-weight:850}.head h1{font-size:26px;margin:8px 0 7px;letter-spacing:-.04em}.head p{font-size:12px;color:#7c8990;margin:0}.primary,.secondary{border:0;border-radius:7px;padding:11px 14px;font-size:11px;font-weight:800;cursor:pointer}.primary{background:#146f73;color:#fff}.secondary{background:#edf1f2;color:#52616a}.panel{background:#fff;border:1px solid #e6ebed;border-radius:9px;padding:20px;margin-bottom:16px}.panel h2{font-size:14px;margin:0}.panel-head{display:flex;justify-content:space-between;align-items:center;margin-bottom:16px}.muted,.link{font-size:11px;color:#89969c}.link{border:0;background:none;cursor:pointer}.grid{display:grid;grid-template-columns:repeat(4,1fr);gap:13px;margin-top:18px}label{display:grid;gap:6px;font-size:10px;font-weight:800;color:#687780}input{border:1px solid #dfe6e8;border-radius:6px;padding:10px;font:inherit;font-weight:500;color:#26343b}.actions{display:flex;justify-content:flex-end;gap:8px;margin-top:18px}.stats{display:grid;grid-template-columns:repeat(3,1fr);gap:14px;margin-bottom:16px}.stat{background:#fff;border:1px solid #e6ebed;border-radius:9px;padding:17px}.stat small,.stat span{display:block;color:#8b979d;font-size:10px}.stat strong{display:block;font-size:27px;margin:7px 0 3px}.stat.warning strong{color:#c47c34}.table{display:grid}.tr{display:grid;grid-template-columns:2fr 1.3fr 1fr 1fr 1fr 1.2fr;gap:12px;align-items:center;border-top:1px solid #eef1f2;padding:13px 0;font-size:11px;color:#59666c}.tr span:first-child strong,.tr span:first-child small{display:block}.tr span:first-child small{color:#94a0a5;font-size:9px;margin-top:4px}.th{border-top:0;padding-top:0;color:#98a3a9;text-transform:uppercase;letter-spacing:.08em;font-size:9px;font-weight:800}.tr em{font-style:normal;background:#e7f2f1;color:#146f73;padding:5px 7px;border-radius:5px;font-size:9px;font-weight:800}.tr em.low{background:#fff2e5;color:#ad6b28}.empty{text-align:center;padding:36px;color:#8c999f;font-size:12px}.product-grid{display:grid;grid-template-columns:repeat(2,1fr);gap:10px}.product{display:flex;justify-content:space-between;border:1px solid #eef1f2;border-radius:7px;padding:13px;font-size:11px}.product strong,.product small{display:block}.product small{color:#929da3;font-size:9px;margin-top:4px}.product b{color:#146f73;white-space:nowrap}.error{background:#fff0ef;border:1px solid #f2c4bf;color:#a33b32;padding:11px;border-radius:7px;font-size:11px;margin-bottom:14px}@media(max-width:850px){.grid{grid-template-columns:repeat(2,1fr)}.tr{grid-template-columns:2fr 1fr 1fr}.tr span:nth-child(4),.tr span:nth-child(5){display:none}}@media(max-width:600px){.head{display:block}.head .primary{margin-top:16px}.stats,.product-grid{grid-template-columns:1fr}.grid{grid-template-columns:1fr}.tr{grid-template-columns:2fr 1fr}.tr span:nth-child(2),.tr span:nth-child(6){display:none}}
</style>
