<script setup lang="ts">
const props = withDefaults(
  defineProps<{
    label?: string
    status?: string
    tone?: 'neutral' | 'success' | 'warning' | 'danger' | 'info' | 'purple'
    pulse?: boolean
  }>(),
  {
    label: undefined,
    status: undefined,
    tone: undefined,
    pulse: false,
  }
)

const statusConfig: Record<string, { label: string; tone: 'neutral' | 'success' | 'warning' | 'danger' | 'info' | 'purple' }> = {
  Draft: { label: 'Entwurf', tone: 'neutral' },
  Scheduled: { label: 'Geplant', tone: 'neutral' },
  VehicleExpected: { label: 'Fahrzeug erwartet', tone: 'neutral' },
  VehicleReceived: { label: 'Fahrzeug angenommen', tone: 'info' },
  WaitingForDiagnosis: { label: 'Diagnose ausstehend', tone: 'warning' },
  WaitingForCustomerApproval: { label: 'Kundenfreigabe ausstehend', tone: 'warning' },
  WaitingForParts: { label: 'Warten auf Teile', tone: 'warning' },
  ReadyForWork: { label: 'Arbeitsbereit', tone: 'info' },
  InProgress: { label: 'In Arbeit', tone: 'info' },
  QualityControl: { label: 'Qualitätskontrolle', tone: 'purple' },
  ReadyForPickup: { label: 'Abholbereit', tone: 'success' },
  Completed: { label: 'Abgeschlossen', tone: 'success' },
  Cancelled: { label: 'Storniert', tone: 'danger' },

  // Priorities
  Urgent: { label: 'Dringend', tone: 'danger' },
  High: { label: 'Hoch', tone: 'warning' },
  Normal: { label: 'Normal', tone: 'neutral' },
  Low: { label: 'Niedrig', tone: 'neutral' },

  // Tasks
  Open: { label: 'Offen', tone: 'neutral' },
  Planned: { label: 'Geplant', tone: 'neutral' },
  Blocked: { label: 'Blockiert', tone: 'danger' },
}

const resolvedLabel = computed(() => {
  if (props.label) return props.label
  if (props.status) {
    const found = statusConfig[props.status]
    if (found) return found.label
  }
  return props.status || ''
})

const resolvedTone = computed(() => {
  if (props.tone) return props.tone
  if (props.status) {
    const found = statusConfig[props.status]
    if (found) return found.tone
  }
  return 'neutral'
})
</script>

<template>
  <span class="ui-status-badge" :class="[`tone-${resolvedTone}`, { 'has-pulse': pulse }]">
    <span class="badge-dot" />
    <span class="badge-text">{{ resolvedLabel }}</span>
  </span>
</template>

<style scoped lang="scss">
.ui-status-badge {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  border-radius: var(--radius-full);
  padding: 3px 9px;
  font-size: 0.75rem;
  font-weight: 600;
  line-height: 1.25;
  white-space: nowrap;
  letter-spacing: 0.01em;

  .badge-dot {
    width: 6px;
    height: 6px;
    border-radius: 50%;
    background-color: currentColor;
    flex-shrink: 0;
  }

  &.has-pulse .badge-dot {
    position: relative;
    &::after {
      content: '';
      position: absolute;
      inset: -3px;
      border-radius: 50%;
      background: currentColor;
      opacity: 0.4;
      animation: badge-pulse 1.8s infinite ease-out;
    }
  }

  &.tone-neutral {
    background: var(--color-surface-subtle);
    color: var(--color-text-secondary);
    border: 1px solid var(--color-border);
  }

  &.tone-success {
    background: var(--color-success-bg);
    color: var(--color-success-text);
    border: 1px solid #bbf7d0;
  }

  &.tone-warning {
    background: var(--color-warning-bg);
    color: var(--color-warning-text);
    border: 1px solid #fde68a;
  }

  &.tone-danger {
    background: var(--color-danger-bg);
    color: var(--color-danger-text);
    border: 1px solid #fecaca;
  }

  &.tone-info {
    background: var(--color-info-bg);
    color: var(--color-info-text);
    border: 1px solid #bae6fd;
  }

  &.tone-purple {
    background: var(--color-purple-bg);
    color: var(--color-purple-text);
    border: 1px solid #ddd6fe;
  }
}

@keyframes badge-pulse {
  0% { transform: scale(0.9); opacity: 0.6; }
  50% { transform: scale(1.6); opacity: 0; }
  100% { transform: scale(0.9); opacity: 0; }
}
</style>
