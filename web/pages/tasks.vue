<script setup lang="ts">
import { apiFetch } from '~/services/api'
import BackofficeFrame from '~/components/BackofficeFrame.vue'
import UiPageHeader from '~/components/UiPageHeader.vue'
import UiButton from '~/components/UiButton.vue'
import UiFormField from '~/components/UiFormField.vue'
import UiStatusBadge from '~/components/UiStatusBadge.vue'
import UiEmptyState from '~/components/UiEmptyState.vue'
import UiIcon from '~/components/UiIcon.vue'

const tasks = ref<any[]>([])
const employees = ref<any[]>([])
const loading = ref(true)
const showForm = ref(false)
const createDialog = ref<HTMLElement | null>(null)
const titleInput = ref<HTMLInputElement | null>(null)
let formOpener: HTMLElement | null = null
const saving = ref(false)
const error = ref('')
const draggedTask = ref<any | null>(null)
const dragOverStatus = ref('')

async function openForm(event?: Event) {
  if (!showForm.value) {
    formOpener = event?.currentTarget instanceof HTMLElement
      ? event.currentTarget
      : document.activeElement instanceof HTMLElement ? document.activeElement : null
  }
  showForm.value = true
  await nextTick()
  titleInput.value?.focus()
}

function closeForm() {
  if (saving.value) return
  showForm.value = false
  nextTick(() => formOpener?.focus())
}

function handleDialogKeydown(event: KeyboardEvent) {
  if (event.key === 'Escape') {
    event.preventDefault()
    closeForm()
    return
  }
  if (event.key !== 'Tab' || !createDialog.value) return
  const focusable = createDialog.value.querySelectorAll<HTMLElement>(
    'button:not([disabled]), input:not([disabled]), select:not([disabled]), textarea:not([disabled]), [tabindex]:not([tabindex="-1"])'
  )
  const first = focusable[0]
  const last = focusable[focusable.length - 1]
  if (!first || !last) return
  if (event.shiftKey && document.activeElement === first) {
    event.preventDefault()
    last.focus()
  } else if (!event.shiftKey && document.activeElement === last) {
    event.preventDefault()
    first.focus()
  }
}

const columns = [
  { status: 'Open', label: 'Offen', tone: 'open' },
  { status: 'Planned', label: 'Geplant', tone: 'planned' },
  { status: 'InProgress', label: 'In Arbeit', tone: 'progress' },
  { status: 'Blocked', label: 'Blockiert', tone: 'blocked' },
  { status: 'Completed', label: 'Erledigt', tone: 'completed' },
]

const form = reactive({
  title: '',
  description: '',
  priority: 'Normal',
  dueAt: '',
  estimatedMinutes: 15,
  employeeId: '',
})

async function load() {
  loading.value = true
  try {
    const [taskData, empData] = await Promise.all([
      apiFetch<any[]>('/tasks'),
      apiFetch<any[]>('/employees'),
    ])
    tasks.value = taskData
    employees.value = empData
  } catch (e: any) {
    error.value = e.message || 'Aufgaben konnten nicht geladen werden.'
  } finally {
    loading.value = false
  }
}

async function createTask() {
  if (!form.title.trim()) {
    error.value = 'Bitte einen Titel für die Aufgabe eingeben.'
    return
  }
  saving.value = true
  error.value = ''
  try {
    await apiFetch('/tasks', {
      method: 'POST',
      body: {
        ...form,
        title: form.title.trim(),
        description: form.description.trim() || null,
        dueAt: form.dueAt || null,
        employeeId: form.employeeId || null,
        estimatedMinutes: Number(form.estimatedMinutes),
        customerId: null,
        vehicleId: null,
        workOrderId: null,
      },
    })
    Object.assign(form, {
      title: '',
      description: '',
      priority: 'Normal',
      dueAt: '',
      estimatedMinutes: 15,
      employeeId: '',
    })
    showForm.value = false
    nextTick(() => formOpener?.focus())
    await load()
  } catch (e: any) {
    error.value = e.message || 'Aufgabe konnte nicht erstellt werden.'
  } finally {
    saving.value = false
  }
}

async function changeStatus(task: any, status: string) {
  try {
    await apiFetch(`/tasks/${task.id}/status`, {
      method: 'POST',
      body: { status },
    })
    await load()
  } catch (e: any) {
    error.value = e.message || 'Status konnte nicht geändert werden.'
  }
}

function tasksFor(status: string) {
  return tasks.value.filter(task => task.status === status)
}

function startDrag(task: any) {
  draggedTask.value = task
}

function dropTask(status: string) {
  const task = draggedTask.value
  draggedTask.value = null
  dragOverStatus.value = ''
  if (task && task.status !== status) changeStatus(task, status)
}

onMounted(load)
</script>

<template>
  <BackofficeFrame>
    <UiPageHeader
      eyebrow="Teamarbeit & Organisation"
      title="Aufgaben"
      description="Operative Aufgaben für Teams, Standorte, Arbeitsmittel und Einsätze."
    >
      <template #actions>
        <UiButton
          variant="secondary"
          size="md"
          icon="refresh"
          :loading="loading"
          @click="load"
        >
          Aktualisieren
        </UiButton>
        <UiButton
          variant="primary"
          size="md"
          icon="plus"
          @click="openForm($event)"
        >
          Neue Aufgabe
        </UiButton>
      </template>
    </UiPageHeader>

    <div v-if="error" class="error-banner">
      <UiIcon name="alert" :size="16" />
      <span>{{ error }}</span>
    </div>

    <Teleport to="body">
    <div v-if="showForm" class="task-dialog-backdrop" @click.self="closeForm" @keydown="handleDialogKeydown">
      <section ref="createDialog" class="task-dialog" role="dialog" aria-modal="true" aria-labelledby="task-dialog-title" tabindex="-1">
      <header class="task-dialog-header">
        <div>
          <span class="dialog-eyebrow">Aufgabe erstellen</span>
          <h2 id="task-dialog-title">Neue Aufgabe erfassen</h2>
          <p>Zuständigkeit, Priorität und Zeitschätzung festlegen.</p>
        </div>
        <button type="button" class="dialog-close" aria-label="Dialog schließen" :disabled="saving" @click="closeForm">×</button>
      </header>
      <div v-if="error" class="error-banner" role="alert">
        <UiIcon name="alert" :size="16" />
        <span>{{ error }}</span>
      </div>
      <form @submit.prevent="createTask">
      <div class="form-grid">
        <UiFormField label="Aufgabenbezeichnung" id="task-title" required class="col-span-2">
          <input
            ref="titleInput"
            id="task-title"
            v-model="form.title"
            placeholder="z. B. Hebebühne 2 schmieren oder Reifenlager aufräumen…"
            required
          >
        </UiFormField>

        <UiFormField label="Zuständigkeit" id="task-employee">
          <select id="task-employee" v-model="form.employeeId">
            <option value="">Offen für jeden Mitarbeiter</option>
            <option v-for="emp in employees" :key="emp.id" :value="emp.id">
              {{ emp.firstName }} {{ emp.lastName }}
            </option>
          </select>
        </UiFormField>

        <UiFormField label="Priorität" id="task-priority">
          <select id="task-priority" v-model="form.priority">
            <option value="Low">Niedrig</option>
            <option value="Normal">Normal</option>
            <option value="High">Hoch</option>
            <option value="Urgent">Dringend</option>
          </select>
        </UiFormField>

        <UiFormField label="Fällig am" id="task-due">
          <input id="task-due" v-model="form.dueAt" type="datetime-local">
        </UiFormField>

        <UiFormField label="Geschätzter Aufwand (Min.)" id="task-minutes">
          <input
            id="task-minutes"
            v-model.number="form.estimatedMinutes"
            type="number"
            min="0"
          >
        </UiFormField>

        <UiFormField label="Beschreibung / Details" id="task-desc" class="col-span-full">
          <textarea
            id="task-desc"
            v-model="form.description"
            rows="3"
            placeholder="Optionale Hinweise zur Ausführung der Aufgabe…"
          />
        </UiFormField>
      </div>

      <div class="dialog-actions">
        <UiButton variant="secondary" size="md" :disabled="saving" @click="closeForm">
          Abbrechen
        </UiButton>
        <UiButton
          variant="primary"
          size="md"
          :loading="saving"
          :disabled="!form.title.trim()"
          type="submit"
        >
          Aufgabe anlegen
        </UiButton>
      </div>
      </form>
      </section>
    </div>
    </Teleport>

    <!-- Kanban board -->
    <section class="kanban-board" aria-label="Aufgaben-Kanban">
      <div v-if="loading" class="tasks-loading">
        <span class="spinner" />
        <span>Aufgaben werden geladen…</span>
      </div>

      <div v-else-if="!tasks.length" class="empty-wrap">
        <UiEmptyState
          title="Keine offenen Aufgaben"
          description="Alle anstehenden Aufgaben in der Werkstatt wurden bereits erledigt."
          icon="tasks"
          action-label="Erste Aufgabe erstellen"
          @action="openForm()"
        />
      </div>

      <div v-else class="kanban-columns">
        <article
          v-for="column in columns"
          :key="column.status"
          class="kanban-column"
          :class="[`tone-${column.tone}`, { 'is-drag-over': dragOverStatus === column.status }]"
          @dragover.prevent="dragOverStatus = column.status"
          @dragleave="dragOverStatus = ''"
          @drop.prevent="dropTask(column.status)"
        >
          <header class="kanban-column-head">
            <div><span class="column-dot" /><strong>{{ column.label }}</strong></div>
            <span class="column-count">{{ tasksFor(column.status).length }}</span>
          </header>
          <div class="kanban-cards">
            <article
              v-for="task in tasksFor(column.status)"
              :key="task.id"
              class="kanban-card"
              draggable="true"
              @dragstart="startDrag(task)"
              @dragend="draggedTask = null; dragOverStatus = ''"
            >
              <div class="card-topline">
                <UiStatusBadge :status="task.priority" />
                <span v-if="task.estimatedMinutes" class="meta-tag"><UiIcon name="clock" :size="12" />{{ task.estimatedMinutes }}m</span>
              </div>
              <strong class="task-title">{{ task.title }}</strong>
              <p v-if="task.description" class="task-desc">{{ task.description }}</p>
              <div class="card-footer">
                <span v-if="task.dueAt" class="due-tag">Fällig {{ new Date(task.dueAt).toLocaleDateString('de-DE') }}</span>
                <button class="complete-button" :title="column.status === 'Completed' ? 'Wieder öffnen' : 'Erledigt markieren'" @click.stop="changeStatus(task, column.status === 'Completed' ? 'Open' : 'Completed')">
                  <UiIcon :name="column.status === 'Completed' ? 'refresh' : 'check'" :size="14" />
                </button>
              </div>
            </article>
            <div v-if="!tasksFor(column.status).length" class="column-empty">Aufgabe hierher ziehen</div>
          </div>
        </article>
      </div>
    </section>
  </BackofficeFrame>
</template>

<style scoped lang="scss">
.error-banner {
  display: flex;
  align-items: center;
  gap: 8px;
  background: var(--color-danger-bg);
  border: 1px solid #fecaca;
  color: var(--color-danger-text);
  padding: 12px 16px;
  border-radius: var(--radius-md);
  margin-bottom: 20px;
  font-size: 0.85rem;
}

.task-dialog-backdrop { position: fixed; inset: 0; z-index: 110; display: grid; place-items: center; padding: 16px; background: rgba(15, 23, 42, .48); }
.task-dialog { box-sizing: border-box; width: min(680px, 100%); max-height: calc(100dvh - 32px); overflow-y: auto; padding: 24px; border: 1px solid var(--color-border-subtle); border-radius: var(--radius-lg); background: var(--color-surface); box-shadow: var(--shadow-xl); }
.task-dialog-header { display: flex; justify-content: space-between; gap: 20px; margin-bottom: 22px; }
.dialog-eyebrow { color: var(--color-primary); font-size: .72rem; font-weight: 800; text-transform: uppercase; letter-spacing: .08em; }
.task-dialog-header h2 { margin: 5px 0; color: var(--color-text-main); font-size: 1.25rem; }
.task-dialog-header p { margin: 0; color: var(--color-text-muted); font-size: .85rem; }
.dialog-close { flex: 0 0 44px; width: 44px; height: 44px; border: 0; border-radius: var(--radius-sm); background: transparent; color: var(--color-text-muted); font-size: 1.7rem; cursor: pointer; }
.dialog-close:hover { background: var(--color-surface-subtle); }
.dialog-close:disabled { cursor: not-allowed; opacity: .5; }
.dialog-actions { display: flex; justify-content: flex-end; gap: 10px; margin-top: 22px; }

.form-grid {
  display: grid;
  grid-template-columns: repeat(3, 1fr);
  gap: 16px;

  .col-span-2 {
    grid-column: span 2;
  }

  .col-span-full {
    grid-column: 1 / -1;
  }

  @media (max-width: 768px) {
    grid-template-columns: 1fr;
    .col-span-2 {
      grid-column: auto;
    }
  }
}

.tasks-loading {
  display: flex;
  align-items: center;
  justify-content: center;
  gap: 10px;
  padding: 50px 20px;
  color: var(--color-text-muted);
  font-size: 0.875rem;

  .spinner {
    width: 18px;
    height: 18px;
    border: 2px solid var(--color-primary);
    border-right-color: transparent;
    border-radius: 50%;
    animation: task-spin 0.65s linear infinite;
  }
}

.empty-wrap {
  padding: 30px 20px;
}

.kanban-board { overflow-x: auto; }
.kanban-columns { display: grid; grid-template-columns: repeat(5, minmax(220px, 1fr)); gap: 14px; min-width: 1120px; }
.kanban-column { min-height: 420px; padding: 13px; border: 1px solid var(--color-border-subtle); border-radius: var(--radius-md); background: var(--color-surface-subtle); transition: border-color .15s, background .15s; }
.kanban-column.is-drag-over { border-color: var(--color-primary); background: #f1f0ff; }
.kanban-column-head, .kanban-column-head > div, .card-topline, .card-footer { display: flex; align-items: center; justify-content: space-between; gap: 8px; }
.kanban-column-head { margin-bottom: 12px; font-size: .84rem; }
.column-dot { display: inline-block; width: 8px; height: 8px; border-radius: 50%; background: var(--color-primary); margin-right: 7px; }
.tone-progress .column-dot { background: #5b57e8; }.tone-blocked .column-dot { background: #d97706; }.tone-completed .column-dot { background: #2f9b68; }
.column-count { min-width: 24px; padding: 3px 7px; border-radius: 99px; background: #fff; color: var(--color-text-muted); text-align: center; font-size: .72rem; }
.kanban-cards { display: grid; gap: 10px; }
.kanban-card { padding: 13px; border: 1px solid var(--color-border-subtle); border-radius: var(--radius-sm); background: #fff; box-shadow: 0 3px 10px rgba(24, 33, 48, .04); cursor: grab; }
.kanban-card:active { cursor: grabbing; }.card-topline { margin-bottom: 11px; }.card-footer { margin-top: 13px; }
.complete-button { width: 26px; height: 26px; display: grid; place-items: center; border: 1px solid var(--color-border-subtle); border-radius: 50%; color: var(--color-primary); background: #fff; cursor: pointer; }
.column-empty { padding: 22px 8px; color: var(--color-text-muted); font-size: .75rem; text-align: center; border: 1px dashed var(--color-border-strong); border-radius: var(--radius-sm); }

.task-list {
  display: flex;
  flex-direction: column;
}

.task-row {
  display: flex;
  align-items: center;
  gap: 14px;
  padding: 16px 22px;
  border-bottom: 1px solid var(--color-border-subtle);
  transition: background-color 0.15s ease;

  &:last-child {
    border-bottom: none;
  }

  &:hover {
    background-color: var(--color-surface-subtle);
  }

  &.is-completed {
    .task-title {
      text-decoration: line-through;
      color: var(--color-text-muted);
    }
  }
}

.task-check-btn {
  width: 24px;
  height: 24px;
  border-radius: var(--radius-xs);
  border: 2px solid var(--color-border-strong);
  display: flex;
  align-items: center;
  justify-content: center;
  color: #ffffff;
  background: var(--color-surface);
  transition: all 0.15s ease;
  flex-shrink: 0;

  &:hover {
    border-color: var(--color-primary);
  }

  &.is-checked {
    background: var(--color-primary);
    border-color: var(--color-primary);
  }
}

.task-main-info {
  display: flex;
  flex-direction: column;
  flex: 1;
  min-width: 0;

  .task-title {
    font-size: 0.925rem;
    font-weight: 600;
    color: var(--color-text-main);
  }

  .task-desc {
    margin: 3px 0 0;
    font-size: 0.8rem;
    color: var(--color-text-secondary);
  }
}

.task-meta-group {
  display: flex;
  align-items: center;
  gap: 12px;
  flex-shrink: 0;
}

.meta-tag,
.due-tag {
  display: inline-flex;
  align-items: center;
  gap: 4px;
  font-size: 0.775rem;
  color: var(--color-text-muted);
}

.due-tag {
  font-weight: 500;
}

@keyframes task-spin {
  to { transform: rotate(360deg); }
}

@media (max-width: 680px) {
  .task-dialog { padding: 18px; }
  .dialog-actions { flex-direction: column-reverse; }
  .dialog-actions :deep(button) { width: 100%; }
  .task-row {
    flex-wrap: wrap;
  }
  .task-meta-group {
    width: 100%;
    margin-left: 38px;
    justify-content: space-between;
  }
}
</style>
