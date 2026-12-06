<script setup lang="ts">
import UiIcon from './UiIcon.vue'
import UiStatusBadge from './UiStatusBadge.vue'

const props = withDefaults(
  defineProps<{
    order: {
      id: string
      orderNumber: string
      title: string
      customerName?: string | null
      vehicle?: string | null
      licensePlate?: string | null
      priority?: string
      status?: string
      operations?: any[]
      estimatedMinutes?: number
    }
    draggable?: boolean
    saving?: boolean
  }>(),
  {
    draggable: true,
    saving: false,
  }
)

const emit = defineEmits<{
  dragstart: [event: DragEvent]
  dragend: [event: DragEvent]
}>()

function formatDuration(minutes?: number): string {
  if (!minutes) return '0 min'
  const h = Math.floor(minutes / 60)
  const m = minutes % 60
  if (h === 0) return `${m}m`
  if (m === 0) return `${h}h`
  return `${h}h ${m}m`
}
</script>

<template>
  <NuxtLink
    :to="`/work-orders/${order.id}`"
    class="work-order-card"
    :class="{ 'is-saving': saving }"
    :draggable="draggable"
    @dragstart="emit('dragstart', $event)"
    @dragend="emit('dragend', $event)"
  >
    <div class="card-header">
      <span class="order-number mono">{{ order.orderNumber }}</span>
      <UiStatusBadge v-if="order.priority && order.priority !== 'Normal'" :status="order.priority" />
    </div>

    <h4 class="order-title">{{ order.title }}</h4>

    <div class="order-customer">
      <UiIcon name="customers" :size="13" class="meta-icon" />
      <span>{{ order.customerName || 'Ohne Kundenangabe' }}</span>
    </div>

    <div class="order-vehicle">
      <UiIcon name="car" :size="13" class="meta-icon" />
      <span>{{ order.vehicle || 'Ohne Fahrzeugangabe' }}</span>
    </div>

    <div class="card-footer">
      <div class="footer-meta">
        <span class="meta-item">
          <UiIcon name="wrench" :size="12" />
          {{ order.operations?.length || 0 }} Pos.
        </span>
        <span class="meta-item">
          <UiIcon name="clock" :size="12" />
          {{ formatDuration(order.estimatedMinutes) }}
        </span>
      </div>

      <UiStatusBadge v-if="order.status" :status="order.status" />
    </div>

    <div v-if="saving" class="saving-overlay">
      <span>Wird verschoben…</span>
    </div>
  </NuxtLink>
</template>

<style scoped lang="scss">
.work-order-card {
  position: relative;
  display: flex;
  flex-direction: column;
  background: var(--color-surface);
  border: 1px solid var(--color-border);
  border-radius: var(--radius-md);
  padding: 14px;
  text-decoration: none;
  color: var(--color-text-main);
  box-shadow: var(--shadow-xs);
  transition: transform 0.16s ease, box-shadow 0.16s ease, border-color 0.16s ease;
  cursor: grab;

  &:hover {
    border-color: var(--color-primary-light);
    box-shadow: var(--shadow-sm);
    transform: translateY(-2px);
  }

  &:active {
    cursor: grabbing;
  }

  .card-header {
    display: flex;
    justify-content: space-between;
    align-items: center;
    margin-bottom: 8px;
  }

  .order-number {
    font-size: 0.775rem;
    font-weight: 700;
    color: var(--color-primary-dark);
    background: var(--color-primary-light);
    padding: 2px 6px;
    border-radius: var(--radius-xs);
  }

  .order-title {
    margin: 0 0 8px;
    font-size: 0.925rem;
    font-weight: 600;
    line-height: 1.35;
    color: var(--color-text-main);
  }

  .order-customer,
  .order-vehicle {
    display: flex;
    align-items: center;
    gap: 6px;
    font-size: 0.8rem;
    color: var(--color-text-secondary);
    margin-bottom: 4px;
    white-space: nowrap;
    overflow: hidden;
    text-overflow: ellipsis;

    .meta-icon {
      color: var(--color-text-muted);
      flex-shrink: 0;
    }

    span {
      overflow: hidden;
      text-overflow: ellipsis;
    }
  }

  .card-footer {
    display: flex;
    justify-content: space-between;
    align-items: center;
    margin-top: 10px;
    padding-top: 10px;
    border-top: 1px solid var(--color-border-subtle);
  }

  .footer-meta {
    display: flex;
    align-items: center;
    gap: 10px;
  }

  .meta-item {
    display: inline-flex;
    align-items: center;
    gap: 4px;
    font-size: 0.75rem;
    color: var(--color-text-muted);
    font-weight: 500;
  }

  .saving-overlay {
    position: absolute;
    inset: 0;
    background: rgba(255, 255, 255, 0.85);
    border-radius: var(--radius-md);
    display: flex;
    align-items: center;
    justify-content: center;
    font-size: 0.8rem;
    font-weight: 600;
    color: var(--color-primary);
    backdrop-filter: blur(2px);
  }
}
</style>
