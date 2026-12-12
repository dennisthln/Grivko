<script setup lang="ts">
import { apiFetch } from '~/services/api'
import BackofficeFrame from '~/components/BackofficeFrame.vue'
import UiPageHeader from '~/components/UiPageHeader.vue'

type ServiceSite = { id: string; customerId: string; name: string; street: string|null; postalCode: string|null; city: string|null; accessNotes: string|null }
type Employee = { id: string; name: string }
type Task = { id: string; title: string; description: string|null; status: string; priority: string; dueAt: string|null; estimatedMinutes: number; assignees: Employee[] }
type Job = { id: string; customerId: string; customerName: string; serviceSiteId: string; serviceSiteName: string; street: string|null; postalCode: string|null; city: string|null; accessNotes: string|null; title: string; description: string|null; status: string; priority: string; scheduledStart: string|null; scheduledEnd: string|null; estimatedMinutes: number; assignees: Employee[]; tasks: Task[] }
type Customer = { id: string; firstName?: string|null; lastName?: string|null; companyName?: string|null; customerNumber?: string }
type Session = { id: string; taskId: string|null; status: string }|null

const jobs = ref<Job[]>([]), customers = ref<Customer[]>([]), staff = ref<Employee[]>([]), sites = ref<ServiceSite[]>([])
const loading = ref(true), saving = ref(false), error = ref(''), showCreate = ref(false), newSite = ref(false), expanded = ref<string|null>(null)
const currentSession = ref<Session>(null), taskForJob = ref<string|null>(null)
const form = reactive({ customerId:'', serviceSiteId:'', siteName:'', street:'', postalCode:'', city:'', accessNotes:'', title:'', description:'', scheduledStart:'', scheduledEnd:'', estimatedMinutes:0, employeeId:'' })
const taskForm = reactive({ title:'', description:'', employeeId:'', estimatedMinutes:15 })

function customerLabel(c: Customer) { return c.companyName || [c.firstName,c.lastName].filter(Boolean).join(' ') || c.customerNumber || 'Kunde' }
function formatDate(value: string|null) { return value ? new Date(value).toLocaleString('de-DE',{dateStyle:'short',timeStyle:'short'}) : 'Noch nicht geplant' }
function statusLabel(status:string) { return ({Draft:'Entwurf',Planned:'Geplant',InProgress:'In Arbeit',Completed:'Erledigt',Cancelled:'Abgebrochen'} as Record<string,string>)[status]||status }
function nextStatus(status:string) { return ({Draft:'Planned',Planned:'InProgress',InProgress:'Completed'} as Record<string,string>)[status] }

async function loadSites(customerId=form.customerId) {
  if (!customerId) { sites.value=[]; form.serviceSiteId=''; return }
  try {
    sites.value=await apiFetch<ServiceSite[]>(`/service-sites?customerId=${encodeURIComponent(customerId)}`)
    if (!sites.value.some(x=>x.id===form.serviceSiteId)) form.serviceSiteId=sites.value[0]?.id||''
    newSite.value=sites.value.length===0
  } catch(e:any) { error.value=e.message||'Einsatzorte konnten nicht geladen werden.' }
}
async function load() {
  loading.value=true; error.value=''
  try {
    const [jobData,customerData,staffData,session] = await Promise.all([
      apiFetch<Job[]>('/service-jobs'),
      apiFetch<{items:Customer[]}>('/customers?page=1&pageSize=100'),
      apiFetch<Employee[]>('/service-jobs/staff'),
      apiFetch<Session>('/work-sessions/current').catch(()=>null),
    ])
    jobs.value=jobData; customers.value=customerData.items||[]; staff.value=staffData; currentSession.value=session
  } catch(e:any) { error.value=e.message||'Einsätze konnten nicht geladen werden.' }
  finally { loading.value=false }
}
function openCreate() {
  Object.assign(form,{customerId:'',serviceSiteId:'',siteName:'',street:'',postalCode:'',city:'',accessNotes:'',title:'',description:'',scheduledStart:'',scheduledEnd:'',estimatedMinutes:0,employeeId:''})
  sites.value=[]; newSite.value=false; showCreate.value=true; error.value=''
}
async function saveJob() {
  if (saving.value) return
  error.value=''
  if (!form.customerId||!form.title.trim()||(!form.serviceSiteId&&(!form.siteName.trim()||!form.street.trim()||!form.city.trim()))||(form.scheduledStart&&form.scheduledEnd&&form.scheduledEnd<=form.scheduledStart)) {
    error.value='Bitte Kunde, Einsatzort, Titel und einen gültigen Zeitraum prüfen.'; return
  }
  saving.value=true
  try {
    let siteId=form.serviceSiteId
    if (!siteId) {
      const created=await apiFetch<ServiceSite>('/service-sites',{method:'POST',body:{customerId:form.customerId,name:form.siteName.trim(),street:form.street.trim(),postalCode:form.postalCode.trim()||null,city:form.city.trim(),accessNotes:form.accessNotes.trim()||null}})
      siteId=created.id
    }
    await apiFetch<Job>('/service-jobs',{method:'POST',body:{customerId:form.customerId,serviceSiteId:siteId,title:form.title.trim(),description:form.description.trim()||null,priority:'Normal',scheduledStart:form.scheduledStart?new Date(form.scheduledStart).toISOString():null,scheduledEnd:form.scheduledEnd?new Date(form.scheduledEnd).toISOString():null,estimatedMinutes:Number(form.estimatedMinutes)||0,employeeIds:form.employeeId?[form.employeeId]:[]}})
    showCreate.value=false; await load()
  } catch(e:any) { error.value=e.message||'Einsatz konnte nicht angelegt werden.' }
  finally { saving.value=false }
}
async function changeStatus(job:Job,status:string) {
  error.value=''
  try { await apiFetch(`/service-jobs/${job.id}/status`,{method:'PATCH',body:{status}}); await load() }
  catch(e:any) { error.value=e.message||'Status konnte nicht geändert werden.' }
}
async function addTask(job:Job) {
  if(!taskForm.title.trim()) { error.value='Bitte einen Aufgabentitel eingeben.'; return }
  saving.value=true; error.value=''
  try {
    await apiFetch(`/service-jobs/${job.id}/tasks`,{method:'POST',body:{title:taskForm.title.trim(),description:taskForm.description.trim()||null,priority:'Normal',dueAt:null,estimatedMinutes:Number(taskForm.estimatedMinutes)||0,employeeId:taskForm.employeeId||null}})
    Object.assign(taskForm,{title:'',description:'',employeeId:'',estimatedMinutes:15}); taskForJob.value=null; await load()
  } catch(e:any) { error.value=e.message||'Aufgabe konnte nicht angelegt werden.' }
  finally { saving.value=false }
}
async function changeTask(task:Task,status:string) {
  try { await apiFetch(`/tasks/${task.id}/status`,{method:'POST',body:{status}}); await load() }
  catch(e:any) { error.value=e.message||'Aufgabenstatus konnte nicht geändert werden.' }
}
async function toggleTime(task:Task) {
  error.value=''
  try {
    if(currentSession.value?.taskId===task.id) await apiFetch(`/work-sessions/${currentSession.value.id}/stop`,{method:'POST'})
    else await apiFetch('/work-sessions/start',{method:'POST',body:{workOrderId:null,operationId:null,taskId:task.id,billable:true,description:task.title}})
    currentSession.value=await apiFetch<Session>('/work-sessions/current')
  } catch(e:any) { error.value=e.message||'Arbeitszeit konnte nicht gestartet oder beendet werden.' }
}
watch(()=>form.customerId,()=>{form.serviceSiteId='';void loadSites()})
onMounted(load)
</script>

<template>
  <BackofficeFrame>
    <UiPageHeader eyebrow="Planung" title="Einsätze" description="Kundenaufträge planen, Mitarbeitende zuweisen und Aufgaben ohne Fahrzeugbezug verfolgen.">
      <template #actions><button class="primary" type="button" @click="openCreate">＋ Einsatz anlegen</button></template>
    </UiPageHeader>
    <p v-if="error" class="alert" role="alert">{{ error }}</p>
    <div v-if="loading" class="empty">Einsätze werden geladen…</div>
    <div v-else-if="!jobs.length" class="empty"><strong>Noch keine Einsätze vorhanden</strong><span>Lege einen Kundeneinsatz an einem Einsatzort an. Dafür ist kein Fahrzeug erforderlich.</span></div>
    <section v-else class="job-list" aria-label="Einsätze">
      <article v-for="job in jobs" :key="job.id" class="job-card">
        <header class="job-head">
          <div><span class="eyebrow">{{ statusLabel(job.status) }} · {{ job.customerName }}</span><h2>{{ job.title }}</h2><p>{{ job.serviceSiteName }} · {{ [job.street,job.postalCode,job.city].filter(Boolean).join(', ') }}</p><small v-if="job.accessNotes" class="access-notes">Zugang: {{ job.accessNotes }}</small></div>
          <div class="job-head-actions"><button v-if="nextStatus(job.status)" class="secondary" type="button" @click="changeStatus(job,nextStatus(job.status)!)">{{ job.status==='Draft'?'Einplanen':job.status==='Planned'?'Einsatz starten':'Als erledigt markieren' }}</button><button v-if="!['Completed','Cancelled'].includes(job.status)" class="text-button" type="button" @click="changeStatus(job,'Cancelled')">Abbrechen</button></div>
        </header>
        <div class="job-meta"><span>🕒 {{ formatDate(job.scheduledStart) }}<template v-if="job.scheduledEnd"> – {{ formatDate(job.scheduledEnd) }}</template></span><span>👥 {{ job.assignees.map(x=>x.name).join(', ')||'Noch nicht zugewiesen' }}</span><span>{{ job.estimatedMinutes }} Min. geplant</span></div>
        <p v-if="job.description" class="description">{{ job.description }}</p>
        <section class="task-area"><div class="task-heading"><h3>Aufgaben ({{ job.tasks.length }})</h3><button v-if="!['Completed','Cancelled'].includes(job.status)" class="text-button" type="button" @click="taskForJob=taskForJob===job.id?null:job.id">＋ Aufgabe</button></div>
          <form v-if="taskForJob===job.id" class="task-form" @submit.prevent="addTask(job)"><label>Titel<input v-model="taskForm.title" required maxlength="200"></label><label>Mitarbeiter<select v-model="taskForm.employeeId"><option value="">Keine direkte Zuweisung</option><option v-for="person in job.assignees" :key="person.id" :value="person.id">{{ person.name }}</option></select></label><button class="primary" :disabled="saving">Aufgabe speichern</button></form>
          <div v-if="job.tasks.length" class="tasks"><div v-for="task in job.tasks" :key="task.id" class="task-row"><div><strong>{{ task.title }}</strong><small>{{ task.assignees.map(x=>x.name).join(', ')||'Dem Einsatzteam zugeordnet' }} · {{ task.estimatedMinutes }} Min.</small></div><div class="task-actions"><button v-if="task.status!=='Completed'" class="text-button" type="button" @click="changeTask(task,'Completed')">Erledigt</button><button v-if="task.status!=='Completed'" class="timer" type="button" :disabled="!!currentSession&&currentSession.taskId!==task.id" @click="toggleTime(task)">{{ currentSession?.taskId===task.id?'Zeit stoppen':'Zeit starten' }}</button><span v-else class="done">Erledigt</span></div></div></div>
          <p v-else class="muted">Noch keine Aufgaben angelegt.</p>
        </section>
      </article>
    </section>
    <div v-if="showCreate" class="overlay" @click.self="showCreate=false"><form class="dialog" role="dialog" aria-modal="true" aria-labelledby="create-job-title" @submit.prevent="saveJob"><header><div><span class="eyebrow">Kundenarbeit</span><h2 id="create-job-title">Neuen Einsatz anlegen</h2></div><button class="close" type="button" aria-label="Schließen" @click="showCreate=false">×</button></header>
      <label>Kunde<select v-model="form.customerId" required><option value="" disabled>Kunde auswählen</option><option v-for="customer in customers" :key="customer.id" :value="customer.id">{{ customerLabel(customer) }}</option></select></label>
      <template v-if="form.customerId"><label v-if="sites.length&&!newSite">Vorhandener Einsatzort<select v-model="form.serviceSiteId"><option v-for="site in sites" :key="site.id" :value="site.id">{{ site.name }} · {{ [site.street,site.city].filter(Boolean).join(', ') }}</option></select></label><button v-if="sites.length" class="text-button site-switch" type="button" @click="newSite=!newSite;form.serviceSiteId=newSite?'':(sites[0]?.id||'')">{{ newSite?'Vorhandenen Einsatzort wählen':'＋ Neuen Einsatzort anlegen' }}</button>
        <template v-if="newSite||!sites.length"><label>Name des Einsatzorts<input v-model="form.siteName" required maxlength="160" placeholder="z. B. Bürogebäude Mitte"></label><label>Straße und Hausnummer<input v-model="form.street" required maxlength="240"></label><div class="grid"><label>PLZ<input v-model="form.postalCode" maxlength="32"></label><label>Ort<input v-model="form.city" required maxlength="160"></label></div><label>Zugangshinweise<textarea v-model="form.accessNotes" maxlength="2000" rows="2"></textarea></label></template>
      </template>
      <label>Einsatz-Titel<input v-model="form.title" required maxlength="200" placeholder="z. B. Elektroprüfung im Büro"></label><label>Beschreibung<textarea v-model="form.description" maxlength="4000" rows="3"></textarea></label>
      <div class="grid"><label>Geplanter Beginn<input v-model="form.scheduledStart" type="datetime-local"></label><label>Geplantes Ende<input v-model="form.scheduledEnd" type="datetime-local"></label></div>
      <div class="grid"><label>Geplante Minuten<input v-model.number="form.estimatedMinutes" type="number" min="0" max="100000"></label><label>Mitarbeiter zuweisen<select v-model="form.employeeId"><option value="">Später zuweisen</option><option v-for="person in staff" :key="person.id" :value="person.id">{{ person.name }}</option></select></label></div>
      <footer><button class="secondary" type="button" @click="showCreate=false">Abbrechen</button><button class="primary" :disabled="saving">{{ saving?'Wird gespeichert…':'Einsatz speichern' }}</button></footer>
    </form></div>
  </BackofficeFrame>
</template>

<style scoped>
.primary,.secondary,.timer{min-height:40px;padding:8px 13px;border-radius:8px;font:inherit;font-size:13px;font-weight:700;cursor:pointer}.primary{border:1px solid #126d70;background:#146f73;color:#fff}.secondary{border:1px solid #d5e0e2;background:#fff;color:#31434b}.timer{border:1px solid #c8dedd;background:#eef8f7;color:#126d70}.primary:disabled,.timer:disabled{opacity:.5;cursor:not-allowed}.job-list{display:grid;gap:14px}.job-card{padding:18px;border:1px solid #e0e8e9;border-radius:12px;background:#fff}.job-head{display:flex;justify-content:space-between;align-items:flex-start;gap:16px}.job-head-actions{display:flex;align-items:center;gap:8px}.job-head h2{margin:5px 0;font-size:18px}.job-head p,.description,.muted{margin:0;color:#6b7b80;font-size:13px}.access-notes{display:block;margin-top:7px;color:#705528;font-size:12px}.eyebrow{font-size:10px;font-weight:800;letter-spacing:.08em;text-transform:uppercase;color:#62757a}.job-meta{display:flex;flex-wrap:wrap;gap:14px;margin:14px 0;color:#506268;font-size:12px}.description{margin:8px 0 16px}.task-area{border-top:1px solid #e8eeee;padding-top:12px}.task-heading{display:flex;justify-content:space-between;align-items:center}.task-heading h3{margin:0;font-size:14px}.text-button{border:0;background:transparent;color:#126d70;font:inherit;font-size:12px;font-weight:750;cursor:pointer}.tasks{display:grid}.task-row{display:flex;justify-content:space-between;align-items:center;gap:12px;padding:10px 0;border-top:1px solid #edf1f1}.task-row>div:first-child{display:grid;gap:3px}.task-row small{color:#718187;font-size:11px}.task-actions{display:flex;align-items:center;gap:9px}.done{color:#28724b;font-size:12px;font-weight:700}.task-form{display:grid;grid-template-columns:2fr 1fr auto;align-items:end;gap:10px;padding:12px 0}.task-form label,.dialog label{display:grid;gap:5px;color:#42565c;font-size:12px;font-weight:700}.task-form input,.task-form select,.dialog input,.dialog select,.dialog textarea{width:100%;min-height:40px;box-sizing:border-box;padding:8px 10px;border:1px solid #d4dfe1;border-radius:7px;background:#fff;color:#263a40;font:inherit;font-size:13px}.task-form input,.task-form select{min-width:0}.empty{display:grid;gap:7px;padding:42px;border:1px dashed #cfdadb;border-radius:12px;color:#63757b;text-align:center}.empty strong{color:#2c4148}.alert{padding:11px 14px;border:1px solid #e9c9c4;border-radius:8px;background:#fff4f2;color:#963f35}.overlay{position:fixed;inset:0;z-index:1000;display:grid;place-items:center;padding:18px;background:#14232680}.dialog{width:min(700px,100%);max-height:92vh;overflow:auto;display:grid;gap:13px;padding:22px;border-radius:13px;background:#fff;box-shadow:0 20px 70px #0003}.dialog header,.dialog footer{display:flex;align-items:center;justify-content:space-between;gap:12px}.dialog header h2{margin:5px 0;font-size:20px}.dialog footer{justify-content:flex-end;margin-top:5px}.close{width:38px;height:38px;border:1px solid #d8e1e3;border-radius:8px;background:white;font-size:22px;cursor:pointer}.grid{display:grid;grid-template-columns:1fr 1fr;gap:12px}.site-switch{justify-self:start}@media(max-width:700px){.job-head{display:grid}.job-head-actions{flex-wrap:wrap}.task-form{grid-template-columns:1fr}.grid{grid-template-columns:1fr}.job-card{padding:14px}.task-row{align-items:flex-start}.task-actions{flex-wrap:wrap;justify-content:flex-end}}
</style>
