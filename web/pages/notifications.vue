<script setup lang="ts">
import { apiFetch } from '~/services/api'
const notifications = ref<any[]>([])
const loading = ref(true)
const error = ref('')
const unread = computed(() => notifications.value.filter(x => !x.readAt).length)
const typeLabels: Record<string, string> = { WorkOrder: 'Auftrag', Task: 'Aufgabe', Attendance: 'Anwesenheit', Invoice: 'Rechnung', System: 'System' }
async function load() { loading.value = true; try { notifications.value = await apiFetch<any[]>('/notifications?limit=100') } catch (e: any) { error.value = e?.message || 'Benachrichtigungen konnten nicht geladen werden.' } finally { loading.value = false } }
async function markRead(item: any) { if (item.readAt) return; try { await apiFetch(`/notifications/${item.id}/read`, { method: 'POST' }); item.readAt = new Date().toISOString() } catch (e: any) { error.value = e?.message || 'Benachrichtigung konnte nicht aktualisiert werden.' } }
async function markAll() { try { await apiFetch('/notifications/read-all', { method: 'POST' }); notifications.value.forEach(item => { item.readAt ||= new Date().toISOString() }) } catch (e: any) { error.value = e?.message || 'Benachrichtigungen konnten nicht aktualisiert werden.' } }
onMounted(load)
</script>
<template>
  <BackofficeFrame>
    <div class="head"><div><span>POSTFACH</span><h1>Benachrichtigungen</h1><p>Wichtige Änderungen aus Aufträgen, Aufgaben und dem Werkstattbetrieb.</p></div><button class="secondary" :disabled="!unread" @click="markAll">Alle als gelesen markieren</button></div>
    <p v-if="error" class="error">{{ error }}</p>
    <section class="panel"><div v-if="loading" class="empty">Benachrichtigungen werden geladen…</div><div v-else-if="!notifications.length" class="empty">Keine Benachrichtigungen vorhanden.</div><button v-for="item in notifications" v-else :key="item.id" class="notification" :class="{ unread: !item.readAt }" @click="markRead(item)"><span class="dot" :class="item.type"></span><span class="content"><strong>{{ item.title }}</strong><small>{{ typeLabels[item.type] || item.type }} · {{ new Date(item.createdAt).toLocaleString('de-DE') }}</small><p>{{ item.message }}</p></span><span v-if="!item.readAt" class="badge">Neu</span></button></section>
  </BackofficeFrame>
</template>
<style scoped lang="scss">
.head{display:flex;justify-content:space-between;align-items:end;margin-bottom:26px}.head span{font-size:10px;letter-spacing:.13em;color:#96a2a8;font-weight:850}.head h1{font-size:26px;margin:8px 0 7px;letter-spacing:-.04em}.head p{font-size:12px;color:#7c8990;margin:0}.panel{background:#fff;border:1px solid #e6ebed;border-radius:9px;padding:8px}.secondary{border:0;background:#edf1f2;color:#52616a;border-radius:7px;padding:11px 14px;font-size:11px;font-weight:800;cursor:pointer}.notification{width:100%;display:flex;align-items:flex-start;gap:13px;text-align:left;border:0;border-bottom:1px solid #eef1f2;background:#fff;padding:17px 14px;cursor:pointer;color:#52616a}.notification:last-child{border-bottom:0}.notification.unread{background:#f7fbfb}.dot{flex:0 0 auto;width:9px;height:9px;border-radius:50%;background:#a9b4b8;margin-top:5px}.dot.WorkOrder{background:#146f73}.dot.Task{background:#7b62ad}.dot.Attendance{background:#c47c34}.dot.Invoice{background:#2f79a8}.content{display:block;flex:1}.content strong,.content small,.content p{display:block}.content strong{font-size:12px;color:#26343b}.content small{font-size:9px;color:#94a0a5;margin-top:4px}.content p{font-size:11px;margin:8px 0 0;color:#687780}.badge{background:#e7f2f1;color:#146f73;border-radius:5px;padding:5px 7px;font-size:9px;font-weight:800}.empty{text-align:center;padding:50px;color:#8c999f;font-size:12px}.error{background:#fff0ef;border:1px solid #f2c4bf;color:#a33b32;padding:11px;border-radius:7px;font-size:11px;margin-bottom:14px}@media(max-width:600px){.head{display:block}.head .secondary{margin-top:16px}}
</style>
