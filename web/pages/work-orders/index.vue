<script setup lang="ts">
import { apiFetch } from '~/services/api'
import BackofficeFrame from '~/components/BackofficeFrame.vue'
import UiPageHeader from '~/components/UiPageHeader.vue'
import UiButton from '~/components/UiButton.vue'
import UiIcon from '~/components/UiIcon.vue'
import WorkOrderCard from '~/components/WorkOrderCard.vue'
import UiStatusBadge from '~/components/UiStatusBadge.vue'
import UiEmptyState from '~/components/UiEmptyState.vue'

const orders = ref<any[]>([])
const loading = ref(true)
const error = ref('')
const search = ref('')
const priorityFilter = ref('all')
const draggedOrder = ref<any | null>(null)
const draggedTask = ref<any | null>(null)
const tasks = ref<any[]>([])
const savingStatus = ref('')

const labels: Record<string, string> = {
  Draft: 'Entwurf', Scheduled: 'Geplant', VehicleExpected: 'Fahrzeug erwartet',
  VehicleReceived: 'Fahrzeug angenommen', WaitingForDiagnosis: 'Diagnose ausstehend',
  WaitingForCustomerApproval: 'Kundenfreigabe ausstehend', WaitingForParts: 'Warten auf Teile',
  ReadyForWork: 'Arbeitsbereit', InProgress: 'In Arbeit', QualityControl: 'Qualitätskontrolle',
  ReadyForPickup: 'Abholbereit', Completed: 'Abgeschlossen', Cancelled: 'Storniert'
}

const statusValues = ['Draft', 'Scheduled', 'VehicleExpected', 'VehicleReceived', 'WaitingForDiagnosis', 'WaitingForCustomerApproval', 'WaitingForParts', 'ReadyForWork', 'InProgress', 'QualityControl', 'ReadyForPickup', 'Completed', 'Cancelled']
const priorityValues = ['Low', 'Normal', 'High', 'Urgent']

const columns = [
  { key: 'new', title: 'Neu', hint: 'Auftragseingang', targetStatus: 'Draft', statuses: ['Draft', 'Scheduled', 'VehicleExpected'] },
  { key: 'reception', title: 'Angenommen', hint: 'Fahrzeug ist in der Werkstatt', targetStatus: 'WaitingForDiagnosis', statuses: ['VehicleReceived'] },
  { key: 'diagnosis', title: 'Diagnose', hint: 'Befund erfassen', targetStatus: 'WaitingForCustomerApproval', statuses: ['WaitingForDiagnosis'] },
  { key: 'approval', title: 'Warten auf Freigabe', hint: 'Kundenentscheidung offen', targetStatus: 'ReadyForWork', statuses: ['WaitingForCustomerApproval', 'WaitingForParts'] },
  { key: 'workshop', title: 'In Arbeit', hint: 'Reparatur / Service läuft', targetStatus: 'QualityControl', statuses: ['ReadyForWork', 'InProgress'] },
  { key: 'quality', title: 'Qualität', hint: 'Endkontrolle & Probefahrt', targetStatus: 'QualityControl', statuses: ['QualityControl'] },
  { key: 'pickup', title: 'Abholung', hint: 'Fertig zur Schlüsselübergabe', targetStatus: 'ReadyForPickup', statuses: ['ReadyForPickup'] },
]

const filteredOrders = computed(() => {
  const term = search.value.trim().toLowerCase()
  return orders.value.filter(order => {
    if (order.status === 'Completed' || order.status === 'Cancelled') return false
    const matchesPriority = priorityFilter.value === 'all' || order.priority === priorityFilter.value
    const haystack = `${order.orderNumber} ${order.title} ${order.customerName || ''} ${order.vehicle || ''}`.toLowerCase()
    return matchesPriority && (!term || haystack.includes(term))
  })
})

const filteredTasks = computed(() => {
  const term = search.value.trim().toLowerCase()
  return tasks.value.filter(task => (priorityFilter.value === 'all' || task.priority === priorityFilter.value) && (!term || `${task.title} ${task.description || ''}`.toLowerCase().includes(term)))
})

function ordersFor(column: typeof columns[number]) {
  return filteredOrders.value.filter(order => column.statuses.includes(order.status))
}

function tasksFor(column: typeof columns[number]) {
  const statuses: Record<string, string[]> = {
    new: ['Open', 'Planned'],
    reception: [],
    clarification: ['Blocked'],
    workshop: ['InProgress'],
    quality: [],
    pickup: ['Completed']
  }
  return filteredTasks.value.filter(task => statuses[column.key]?.includes(task.status))
}

async function load() {
  loading.value = true
  error.value = ''
  try {
    const [result, taskResult] = await Promise.all([apiFetch<any[]>('/work-orders'), apiFetch<any[]>('/tasks')])
    orders.value = result.map(order => ({
      ...order,
      status: typeof order.status === 'number' ? statusValues[order.status] || 'Draft' : order.status,
      priority: typeof order.priority === 'number' ? priorityValues[order.priority] || 'Normal' : order.priority,
      operations: (order.operations || []).map((operation: any) => ({
        ...operation,
        status: typeof operation.status === 'number' ? ['Planned', 'InProgress', 'Completed'][operation.status] || 'Planned' : operation.status
      }))
    }))
    tasks.value = taskResult.map(task => ({
      ...task,
      status: typeof task.status === 'number' ? ['Open', 'Planned', 'InProgress', 'Blocked', 'Completed', 'Cancelled'][task.status] || 'Open' : task.status,
      priority: typeof task.priority === 'number' ? priorityValues[task.priority] || 'Normal' : task.priority
    })).filter(task => task.status !== 'Cancelled')
  } catch (e: any) {
    error.value = e.message || 'Aufträge konnten nicht geladen werden.'
  } finally {
    loading.value = false
  }
}

function startTaskDrag(task: any) { draggedTask.value = task }

async function dropTask(column: typeof columns[number]) {
  if (!draggedTask.value) return
  const task = draggedTask.value
  draggedTask.value = null
  const targetStatus: Record<string, string> = { new: 'Open', reception: 'InProgress', clarification: 'Blocked', workshop: 'InProgress', quality: 'Completed', pickup: 'Completed' }
  if (task.status === targetStatus[column.key]) return
  savingStatus.value = task.id
  error.value = ''
  try {
    await apiFetch(`/tasks/${task.id}/status`, { method: 'POST', body: { status: targetStatus[column.key] } })
    task.status = targetStatus[column.key]
  } catch (e: any) {
    error.value = e.message || 'Aufgabenstatus konnte nicht geändert werden.'
  } finally {
    savingStatus.value = ''
  }
}

function startDrag(order: any) {
  draggedOrder.value = order
}

async function dropOn(column: typeof columns[number]) {
  if (draggedTask.value) {
    await dropTask(column)
    return
  }
  if (!draggedOrder.value || draggedOrder.value.status === column.targetStatus) {
    draggedOrder.value = null
    return
  }
  const order = draggedOrder.value
  draggedOrder.value = null
  savingStatus.value = order.id
  error.value = ''
  try {
    await apiFetch(`/work-orders/${order.id}/status`, { method: 'POST', body: { status: column.targetStatus } })
    order.status = column.targetStatus
  } catch (e: any) {
    error.value = e.message || 'Status konnte nicht geändert werden.'
  } finally {
    savingStatus.value = ''
  }
}

onMounted(load)
</script>

<template>
  <BackofficeFrame>
    <UiPageHeader
      eyebrow="Werkstattsteuerung"
      title="Arbeitsaufträge"
      description="Visuelle Steuerung aller aktiven Aufträge und Werkstatt-TODOs im Reparaturprozess."
    >
      <template #actions>
        <UiButton
          to="/work-orders/new"
          variant="primary"
          size="md"
          icon="plus"
        >
          Neuer Auftrag
        </UiButton>
      </template>
    </UiPageHeader>

    <!-- Toolbar: Search & Filter -->
    <div class="board-toolbar">
      <div class="search-box">
        <UiIcon name="search" :size="16" class="search-box-icon" />
        <input
          v-model="search"
          placeholder="Auftrag, Kunde, Kennzeichen oder Fahrzeug suchen…"
        >
      </div>

      <div class="filter-group">
        <select v-model="priorityFilter" class="priority-select">
          <option value="all">Alle Prioritäten</option>
          <option value="Urgent">Dringend</option>
          <option value="High">Hoch</option>
          <option value="Normal">Normal</option>
          <option value="Low">Niedrig</option>
        </select>

        <UiButton
          variant="secondary"
          size="md"
          icon="refresh"
          :loading="loading"
          @click="load"
        >
          Aktualisieren
        </UiButton>
      </div>

      <div class="counter-badge">
        <span>{{ filteredOrders.length }} Aufträge</span>
        <span class="sep">·</span>
        <span>{{ filteredTasks.length }} TODOs</span>
      </div>
    </div>

    <!-- Error Banner -->
    <div v-if="error" class="error-banner">
      <UiIcon name="alert" :size="18" />
      <span>{{ error }}</span>
    </div>

    <!-- Kanban Board -->
    <div v-if="loading" class="board-loading">
      <UiEmptyState
        title="Aufträge werden geladen…"
        description="Verbindung zur Werkstattdatenbank wird aufgebaut."
        icon="refresh"
      />
    </div>

    <div v-else class="kanban-board">
      <div
        v-for="column in columns"
        :key="column.key"
        class="kanban-col"
        @dragover.prevent
        @drop="dropOn(column)"
      >
        <header class="col-header">
          <div class="col-title-wrap">
            <h3 class="col-title">{{ column.title }}</h3>
            <span class="col-hint">{{ column.hint }}</span>
          </div>
          <span class="col-count-badge">
            {{ ordersFor(column).length + tasksFor(column).length }}
          </span>
        </header>

        <div class="col-body">
          <!-- Work Orders in Column -->
          <WorkOrderCard
            v-for="order in ordersFor(column)"
            :key="order.id"
            :order="order"
            :saving="savingStatus === order.id"
            @dragstart="startDrag(order)"
            @dragend="draggedOrder = null"
          />

          <!-- Operational Tasks in Column -->
          <article
            v-for="task in tasksFor(column)"
            :key="task.id"
            class="task-card"
            draggable="true"
            @dragstart="startTaskDrag(task)"
            @dragend="draggedTask = null"
          >
            <div class="task-head">
              <span class="task-badge">TODO</span>
              <UiStatusBadge v-if="task.priority && task.priority !== 'Normal'" :status="task.priority" />
            </div>
            <h4 class="task-title">{{ task.title }}</h4>
            <p v-if="task.description" class="task-desc">{{ task.description }}</p>
            <div class="task-foot">
              <span v-if="task.estimatedMinutes">
                <UiIcon name="clock" :size="11" />
                {{ task.estimatedMinutes }}m
              </span>
              <span v-if="task.dueAt">Fällig {{ new Date(task.dueAt).toLocaleDateString('de-DE') }}</span>
            </div>
          </article>

          <!-- Empty Column State -->
          <div
            v-if="!ordersFor(column).length && !tasksFor(column).length"
            class="col-empty"
          >
            <span>Keine Aufträge</span>
          </div>
        </div>
      </div>
    </div>
  </BackofficeFrame>
</template>

<style scoped lang="scss">
.board-toolbar {
  display: flex;
  align-items: center;
  gap: 12px;
  padding: 12px 16px;
  background: var(--color-surface);
  border: 1px solid var(--color-border);
  border-radius: var(--radius-lg);
  box-shadow: var(--shadow-xs);
  margin-bottom: 20px;
  flex-wrap: wrap;

  .search-box {
    display: flex;
    align-items: center;
    gap: 8px;
    flex: 1;
    min-width: 260px;
    background: var(--color-surface-subtle);
    border: 1px solid var(--color-border);
    border-radius: var(--radius-sm);
    padding: 7px 12px;

    .search-box-icon {
      color: var(--color-text-muted);
    }

    input {
      border: none;
      background: transparent;
      outline: none;
      width: 100%;
      font-size: 0.85rem;
      color: var(--color-text-main);

      &::placeholder {
        color: var(--color-text-muted);
      }
    }
  }

  .filter-group {
    display: flex;
    align-items: center;
    gap: 10px;
  }

  .priority-select {
    padding: 7px 12px;
    background: var(--color-surface);
    border: 1px solid var(--color-border);
    border-radius: var(--radius-sm);
    font-size: 0.825rem;
    color: var(--color-text-secondary);
    outline: none;
    cursor: pointer;

    &:focus {
      border-color: var(--color-primary);
    }
  }

  .counter-badge {
    margin-left: auto;
    font-size: 0.8rem;
    font-weight: 700;
    color: var(--color-text-secondary);
    background: var(--color-surface-subtle);
    padding: 6px 12px;
    border-radius: var(--radius-full);
    display: flex;
    align-items: center;
    gap: 6px;

    .sep {
      color: var(--color-border-strong);
    }
  }
}

.error-banner {
  display: flex;
  align-items: center;
  gap: 10px;
  background: var(--color-danger-bg);
  border: 1px solid #fecaca;
  color: var(--color-danger-text);
  padding: 12px 16px;
  border-radius: var(--radius-md);
  margin-bottom: 16px;
  font-size: 0.85rem;
}

.board-loading {
  padding: 40px 0;
}

/* Kanban Board Columns */
.kanban-board {
  display: grid;
  grid-template-columns: repeat(6, minmax(260px, 1fr));
  gap: 14px;
  overflow-x: auto;
  padding-bottom: 14px;
  align-items: flex-start;
}

.kanban-col {
  background: var(--color-surface-subtle);
  border: 1px solid var(--color-border);
  border-radius: var(--radius-lg);
  padding: 12px;
  min-height: 600px;
  display: flex;
  flex-direction: column;
}

.col-header {
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
  margin-bottom: 12px;
  padding: 4px 6px;

  .col-title-wrap {
    display: flex;
    flex-direction: column;
  }

  .col-title {
    margin: 0;
    font-size: 0.95rem;
    font-weight: 700;
    color: var(--color-text-main);
  }

  .col-hint {
    font-size: 0.725rem;
    color: var(--color-text-muted);
    margin-top: 2px;
  }

  .col-count-badge {
    display: flex;
    align-items: center;
    justify-content: center;
    min-width: 24px;
    height: 24px;
    padding: 0 6px;
    border-radius: var(--radius-full);
    background: var(--color-surface);
    border: 1px solid var(--color-border);
    font-size: 0.75rem;
    font-weight: 700;
    color: var(--color-primary-dark);
  }
}

.col-body {
  display: flex;
  flex-direction: column;
  gap: 10px;
  flex: 1;
}

/* Task Card inside Kanban */
.task-card {
  background: var(--color-surface);
  border: 1px solid var(--color-border);
  border-left: 3px solid var(--color-purple);
  border-radius: var(--radius-md);
  padding: 12px;
  box-shadow: var(--shadow-xs);
  cursor: grab;
  transition: transform 0.15s ease, box-shadow 0.15s ease;

  &:hover {
    box-shadow: var(--shadow-sm);
    transform: translateY(-2px);
  }

  .task-head {
    display: flex;
    justify-content: space-between;
    align-items: center;
    margin-bottom: 6px;
  }

  .task-badge {
    font-size: 0.7rem;
    font-weight: 800;
    color: var(--color-purple-text);
    background: var(--color-purple-bg);
    padding: 2px 6px;
    border-radius: var(--radius-xs);
  }

  .task-title {
    margin: 0 0 4px;
    font-size: 0.875rem;
    font-weight: 600;
    color: var(--color-text-main);
  }

  .task-desc {
    margin: 0 0 8px;
    font-size: 0.775rem;
    color: var(--color-text-secondary);
    display: -webkit-box;
    -webkit-line-clamp: 2;
    -webkit-box-orient: vertical;
    overflow: hidden;
  }

  .task-foot {
    display: flex;
    justify-content: space-between;
    font-size: 0.725rem;
    color: var(--color-text-muted);
    border-top: 1px solid var(--color-border-subtle);
    padding-top: 6px;

    span {
      display: inline-flex;
      align-items: center;
      gap: 3px;
    }
  }
}

.col-empty {
  display: flex;
  align-items: center;
  justify-content: center;
  padding: 30px 12px;
  border: 1px dashed var(--color-border-strong);
  border-radius: var(--radius-md);
  color: var(--color-text-muted);
  font-size: 0.8rem;
  font-weight: 500;
}
</style>
