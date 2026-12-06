<script setup lang="ts">
import UiButton from './UiButton.vue'
import UiIcon from './UiIcon.vue'

const props = withDefaults(
  defineProps<{
    open: boolean
    title: string
    message: string
    confirmText?: string
    cancelText?: string
    danger?: boolean
    loading?: boolean
  }>(),
  {
    confirmText: 'Bestätigen',
    cancelText: 'Abbrechen',
    danger: false,
    loading: false,
  }
)

const emit = defineEmits<{
  confirm: []
  cancel: []
}>()

function onKeydown(e: KeyboardEvent) {
  if (props.open && e.key === 'Escape') {
    emit('cancel')
  }
}

onMounted(() => window.addEventListener('keydown', onKeydown))
onBeforeUnmount(() => window.removeEventListener('keydown', onKeydown))
</script>

<template>
  <Teleport to="body">
    <div v-if="open" class="dialog-overlay" @click.self="emit('cancel')">
      <div class="dialog-panel" role="dialog" aria-modal="true">
        <div class="dialog-header">
          <div class="icon-circle" :class="{ 'is-danger': danger }">
            <UiIcon :name="danger ? 'alert' : 'wrench'" :size="20" />
          </div>
          <div class="header-text">
            <h3>{{ title }}</h3>
            <p>{{ message }}</p>
          </div>
        </div>
        <div class="dialog-actions">
          <UiButton
            variant="secondary"
            size="md"
            :disabled="loading"
            @click="emit('cancel')"
          >
            {{ cancelText }}
          </UiButton>
          <UiButton
            :variant="danger ? 'danger' : 'primary'"
            size="md"
            :loading="loading"
            @click="emit('confirm')"
          >
            {{ confirmText }}
          </UiButton>
        </div>
      </div>
    </div>
  </Teleport>
</template>

<style scoped lang="scss">
.dialog-overlay {
  position: fixed;
  inset: 0;
  z-index: 100;
  background: rgba(15, 23, 42, 0.45);
  backdrop-filter: blur(4px);
  display: flex;
  align-items: center;
  justify-content: center;
  padding: 16px;
  animation: fadeIn 0.15s ease-out;
}

.dialog-panel {
  background: var(--color-surface);
  border: 1px solid var(--color-border);
  border-radius: var(--radius-lg);
  box-shadow: var(--shadow-xl);
  width: 100%;
  max-width: 440px;
  padding: 24px;
  display: flex;
  flex-direction: column;
  gap: 20px;
  animation: scaleIn 0.15s ease-out;
}

.dialog-header {
  display: flex;
  gap: 16px;
  align-items: flex-start;

  .icon-circle {
    display: flex;
    align-items: center;
    justify-content: center;
    width: 42px;
    height: 42px;
    border-radius: 50%;
    background: var(--color-primary-light);
    color: var(--color-primary);
    flex-shrink: 0;

    &.is-danger {
      background: var(--color-danger-bg);
      color: var(--color-danger);
    }
  }

  .header-text {
    h3 {
      margin: 0;
      font-size: 1.1rem;
      font-weight: 700;
      color: var(--color-text-main);
    }
    p {
      margin: 6px 0 0;
      font-size: 0.875rem;
      color: var(--color-text-secondary);
      line-height: 1.45;
    }
  }
}

.dialog-actions {
  display: flex;
  justify-content: flex-end;
  gap: 10px;
}

@keyframes fadeIn {
  from { opacity: 0; }
  to { opacity: 1; }
}

@keyframes scaleIn {
  from { opacity: 0; transform: scale(0.96); }
  to { opacity: 1; transform: scale(1); }
}
</style>
