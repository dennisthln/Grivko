<script setup lang="ts">
import { apiFetch } from '~/services/api'
import { useAuthStore } from '~/stores/auth'
import BackofficeFrame from '~/components/BackofficeFrame.vue'
import UiPageHeader from '~/components/UiPageHeader.vue'
import UiStatCard from '~/components/UiStatCard.vue'
import UiCard from '~/components/UiCard.vue'
import UiButton from '~/components/UiButton.vue'
import UiEmptyState from '~/components/UiEmptyState.vue'
import UiIcon from '~/components/UiIcon.vue'

const auth = useAuthStore()
const stats = ref({
  employees: 0,
  present: 0,
  activeOrders: 0,
  scheduledToday: 0,
  openTasks: 0,
  appointmentsToday: 0,
})
const live = ref<any[]>([])
const loading = ref(true)

async function load() {
  loading.value = true
  try {
    const [overviewData, liveData] = await Promise.all([
      apiFetch<typeof stats.value>('/reports/overview'),
      apiFetch<any[]>('/attendance/live'),
    ])
    stats.value = overviewData
    live.value = liveData
  } catch {
    // Keep baseline data
  } finally {
    loading.value = false
  }
}

onMounted(load)

const todayFormatted = computed(() => {
  return new Intl.DateTimeFormat('de-DE', {
    weekday: 'long',
    day: 'numeric',
    month: 'long',
    year: 'numeric',
  }).format(new Date())
})

const formatDuration = (seconds: number) => {
  const h = Math.floor(seconds / 3600).toString().padStart(2, '0')
  const m = Math.floor((seconds % 3600) / 60).toString().padStart(2, '0')
  return `${h}:${m}`
}
</script>

<template>
  <BackofficeFrame>
    <UiPageHeader
      :eyebrow="todayFormatted"
      :title="`Guten Tag, ${auth.me?.displayName || 'Lukas'}`"
      description="Überblick über aktuelle Werkstattaufträge, Personal und Termine."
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
          to="/work-orders/new"
          variant="primary"
          size="md"
          icon="plus"
        >
          Neuer Auftrag
        </UiButton>
      </template>
    </UiPageHeader>

    <!-- KPI Metric Cards Grid -->
    <div class="kpi-grid">
      <UiStatCard
        title="Anwesend"
        :value="stats.present"
        tone="success"
        icon="attendance"
        trend="positive"
      >
        <template #value>
          {{ stats.present }}<small>/ {{ stats.employees }}</small>
        </template>
        <template #subtext>
          Live aus der Zeiterfassung
        </template>
      </UiStatCard>

      <UiStatCard
        title="Aktive Aufträge"
        :value="stats.activeOrders"
        subtext="In der Werkstattbearbeitung"
        tone="primary"
        icon="work-orders"
      />

      <UiStatCard
        title="Heute geplant"
        :value="stats.scheduledToday"
        :subtext="`${stats.appointmentsToday} Termine im Kalender`"
        tone="info"
        icon="calendar"
      />

      <UiStatCard
        title="Offene Aufgaben"
        :value="stats.openTasks"
        subtext="Offene operative Aufgaben"
        tone="purple"
        icon="tasks"
      />
    </div>

    <!-- Main Dashboard Two-Column Layout -->
    <div class="dashboard-columns">
      <!-- Live Presence Column -->
      <UiCard
        title="Wer ist gerade da?"
        padding="none"
      >
        <template #actions>
          <UiButton to="/attendance" variant="ghost" size="sm" iconRight="chevron-right">
            Zeiterfassung
          </UiButton>
        </template>

        <div v-if="loading" class="panel-loading">
          <span class="loading-spinner" />
          <span>Daten werden aktualisiert…</span>
        </div>

        <div v-else-if="live.length" class="presence-list">
          <div
            v-for="item in live"
            :key="item.employee.id"
            class="presence-row"
          >
            <div class="person-avatar">
              {{ item.employee.firstName[0] }}{{ item.employee.lastName[0] }}
            </div>
            <div class="person-details">
              <strong class="person-name">{{ item.employee.firstName }} {{ item.employee.lastName }}</strong>
              <span class="person-role">{{ item.employee.jobTitle || 'Mitarbeiter' }}</span>
            </div>
            <div class="presence-status">
              <span class="live-pulse" />
              <span>Seit {{ new Date(item.attendance.startedAt).toLocaleTimeString('de-DE', { hour: '2-digit', minute: '2-digit' }) }} Uhr</span>
            </div>
            <div class="presence-duration mono">
              {{ formatDuration(item.attendance.netSeconds) }} h
            </div>
          </div>
        </div>

        <div v-else class="panel-empty-wrap">
          <UiEmptyState
            title="Niemand eingestempelt"
            description="Aktuell hat kein Mitarbeiter eine aktive Arbeitszeiterfassung gestartet."
            icon="clock"
          />
        </div>
      </UiCard>

      <!-- Quick Actions Column -->
      <UiCard
        title="Schnellzugriff"
        eyebrow="Werkstattsteuerung"
        subtitle="Häufig benötigte Funktionen"
        padding="sm"
      >
        <div class="actions-grid">
          <NuxtLink to="/work-orders" class="action-card">
            <div class="action-icon-box blue">
              <UiIcon name="work-orders" :size="20" />
            </div>
            <div class="action-copy">
              <strong>Auftragsboard</strong>
              <span>Kanban-Steuerung der Werkstatt</span>
            </div>
          </NuxtLink>

          <NuxtLink to="/calendar" class="action-card">
            <div class="action-icon-box teal">
              <UiIcon name="calendar" :size="20" />
            </div>
            <div class="action-copy">
              <strong>Kalender</strong>
              <span>Werkstatttermine & Annahmen</span>
            </div>
          </NuxtLink>

          <NuxtLink to="/customers" class="action-card">
            <div class="action-icon-box purple">
              <UiIcon name="customers" :size="20" />
            </div>
            <div class="action-copy">
              <strong>Kunden & Fahrzeuge</strong>
              <span>Kundenstamm und Fahrzeugakten</span>
            </div>
          </NuxtLink>

          <NuxtLink to="/quality-control" class="action-card">
            <div class="action-icon-box green">
              <UiIcon name="quality" :size="20" />
            </div>
            <div class="action-copy">
              <strong>Qualitätskontrolle</strong>
              <span>Prüfprotokolle vor Übergabe</span>
            </div>
          </NuxtLink>

          <NuxtLink to="/staff" class="action-card">
            <div class="action-icon-box amber">
              <UiIcon name="staff" :size="20" />
            </div>
            <div class="action-copy">
              <strong>Team verwalten</strong>
              <span>Mitarbeiter, Rollen und RFID</span>
            </div>
          </NuxtLink>

          <NuxtLink to="/invoices" class="action-card">
            <div class="action-icon-box slate">
              <UiIcon name="invoices" :size="20" />
            </div>
            <div class="action-copy">
              <strong>Rechnungen</strong>
              <span>Abrechnung und Finanzübersicht</span>
            </div>
          </NuxtLink>
        </div>
      </UiCard>
    </div>
  </BackofficeFrame>
</template>

<style scoped lang="scss">
.kpi-grid {
  display: grid;
  grid-template-columns: repeat(4, 1fr);
  gap: 16px;
  margin-bottom: 24px;

  @media (max-width: 1100px) {
    grid-template-columns: repeat(2, 1fr);
  }

  @media (max-width: 640px) {
    grid-template-columns: 1fr;
  }
}

.dashboard-columns {
  display: grid;
  grid-template-columns: 1.35fr 1fr;
  gap: 20px;

  @media (max-width: 1024px) {
    grid-template-columns: 1fr;
  }
}

/* Presence list styling */
.presence-list {
  display: flex;
  flex-direction: column;
}

.presence-row {
  display: flex;
  align-items: center;
  gap: 10px;
  padding: 8px 16px;
  border-bottom: 1px solid var(--color-border-subtle);
  transition: background-color 0.15s ease;

  &:last-child {
    border-bottom: none;
  }

  &:hover {
    background-color: var(--color-surface-subtle);
  }
}

.person-avatar {
  width: 30px;
  height: 30px;
  border-radius: 50%;
  background: var(--color-primary-light);
  color: var(--color-primary-dark);
  font-weight: 700;
  font-size: 0.8rem;
  display: flex;
  align-items: center;
  justify-content: center;
  flex-shrink: 0;
}

.person-details {
  display: flex;
  align-items: baseline;
  gap: 6px;
  min-width: 0;
  flex: 1;

  .person-name {
    font-size: 0.825rem;
    font-weight: 700;
    color: var(--color-text-main);
    white-space: nowrap;
    overflow: hidden;
    text-overflow: ellipsis;
  }

  .person-role {
    font-size: 0.7rem;
    color: var(--color-text-muted);
    white-space: nowrap;
  }
}

.presence-status {
  display: flex;
  align-items: center;
  gap: 7px;
  font-size: 0.75rem;
  color: var(--color-text-secondary);

  .live-pulse {
    width: 8px;
    height: 8px;
    border-radius: 50%;
    background-color: var(--color-success);
    box-shadow: 0 0 0 3px rgba(16, 185, 129, 0.25);
    flex-shrink: 0;
  }
}

.presence-duration {
  font-size: 0.78rem;
  font-weight: 700;
  color: var(--color-primary-dark);
  background: var(--color-primary-light);
  padding: 3px 8px;
  border-radius: var(--radius-xs);
}

.panel-loading {
  display: flex;
  align-items: center;
  justify-content: center;
  gap: 10px;
  padding: 20px 16px;
  color: var(--color-text-muted);
  font-size: 0.85rem;

  .loading-spinner {
    width: 16px;
    height: 16px;
    border: 2px solid var(--color-primary);
    border-right-color: transparent;
    border-radius: 50%;
    animation: dash-spin 0.65s linear infinite;
  }
}

.panel-empty-wrap {
  padding: 8px 12px;
}

@media (max-width: 640px) {
  .presence-row {
    flex-wrap: wrap;
  }

  .presence-status {
    flex: 1 1 auto;
  }

  .presence-duration {
    margin-left: auto;
  }
}

/* Quick Actions Grid */
.actions-grid {
  display: grid;
  grid-template-columns: repeat(2, 1fr);
  gap: 12px;

  @media (max-width: 600px) {
    grid-template-columns: 1fr;
  }
}

.action-card {
  display: flex;
  align-items: flex-start;
  gap: 12px;
  padding: 14px;
  background: var(--color-surface);
  border: 1px solid var(--color-border);
  border-radius: var(--radius-md);
  text-decoration: none;
  color: inherit;
  transition: all 0.16s ease;

  &:hover {
    border-color: var(--color-primary);
    box-shadow: var(--shadow-sm);
    transform: translateY(-2px);
  }

  .action-icon-box {
    width: 38px;
    height: 38px;
    border-radius: var(--radius-sm);
    display: flex;
    align-items: center;
    justify-content: center;
    flex-shrink: 0;

    &.blue { background: #e0f2fe; color: #0284c7; }
    &.teal { background: #ccfbf1; color: #0d9488; }
    &.purple { background: #f3e8ff; color: #9333ea; }
    &.green { background: #dcfce7; color: #16a34a; }
    &.amber { background: #fef3c7; color: #d97706; }
    &.slate { background: #f1f5f9; color: #475569; }
  }

  .action-copy {
    display: flex;
    flex-direction: column;
    min-width: 0;

    strong {
      font-size: 0.85rem;
      font-weight: 700;
      color: var(--color-text-main);
      margin-bottom: 2px;
    }

    span {
      font-size: 0.75rem;
      color: var(--color-text-muted);
      line-height: 1.3;
    }
  }
}

@keyframes dash-spin {
  to { transform: rotate(360deg); }
}
</style>
