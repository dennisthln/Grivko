<script setup lang="ts">
import UiIcon from './UiIcon.vue'

const props = withDefaults(
  defineProps<{
    to?: string
    variant?: 'primary' | 'secondary' | 'outline' | 'danger' | 'ghost' | 'success'
    size?: 'sm' | 'md' | 'lg'
    icon?: string
    iconRight?: string
    loading?: boolean
    disabled?: boolean
    type?: 'button' | 'submit' | 'reset'
  }>(),
  {
    to: undefined,
    variant: 'primary',
    size: 'md',
    icon: undefined,
    iconRight: undefined,
    loading: false,
    disabled: false,
    type: 'button',
  }
)

const emit = defineEmits<{
  click: [event: MouseEvent]
}>()

function handleClick(event: MouseEvent) {
  if (props.disabled || props.loading) {
    event.preventDefault()
    return
  }
  emit('click', event)
}

const iconSize = computed(() => {
  if (props.size === 'sm') return 14
  if (props.size === 'lg') return 18
  return 16
})
</script>

<template>
  <NuxtLink
    v-if="to"
    :to="to"
    class="ui-button"
    :class="[`variant-${variant}`, `size-${size}`, { 'is-loading': loading, 'is-disabled': disabled }]"
    :aria-disabled="disabled || loading"
    @click="handleClick"
  >
    <span v-if="loading" class="spinner" />
    <UiIcon v-else-if="icon" :name="icon" :size="iconSize" class="btn-icon left" />
    <span class="btn-text"><slot /></span>
    <UiIcon v-if="iconRight && !loading" :name="iconRight" :size="iconSize" class="btn-icon right" />
  </NuxtLink>
  <button
    v-else
    :type="type"
    class="ui-button"
    :class="[`variant-${variant}`, `size-${size}`, { 'is-loading': loading }]"
    :disabled="disabled || loading"
    @click="handleClick"
  >
    <span v-if="loading" class="spinner" />
    <UiIcon v-else-if="icon" :name="icon" :size="iconSize" class="btn-icon left" />
    <span class="btn-text"><slot /></span>
    <UiIcon v-if="iconRight && !loading" :name="iconRight" :size="iconSize" class="btn-icon right" />
  </button>
</template>

<style scoped lang="scss">
.ui-button {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  gap: 8px;
  border-radius: var(--radius-sm);
  font-weight: 600;
  text-decoration: none;
  cursor: pointer;
  transition: all 0.16s ease;
  white-space: nowrap;
  user-select: none;
  line-height: 1;

  &.size-sm {
    padding: 6px 10px;
    font-size: 0.8rem;
    border-radius: var(--radius-xs);
  }

  &.size-md {
    padding: 9px 14px;
    font-size: 0.875rem;
  }

  &.size-lg {
    padding: 12px 18px;
    font-size: 0.95rem;
  }

  /* Variants */
  &.variant-primary {
    background: var(--color-primary);
    color: var(--color-primary-contrast);
    border: 1px solid var(--color-primary-dark);
    box-shadow: 0 1px 2px rgba(2, 132, 199, 0.2);

    &:hover:not(:disabled):not(.is-disabled) {
      background: var(--color-primary-hover);
      box-shadow: 0 2px 4px rgba(2, 132, 199, 0.3);
    }
    &:active:not(:disabled):not(.is-disabled) {
      transform: translateY(1px);
    }
  }

  &.variant-secondary {
    background: var(--color-surface);
    color: var(--color-text-main);
    border: 1px solid var(--color-border);
    box-shadow: var(--shadow-xs);

    &:hover:not(:disabled):not(.is-disabled) {
      background: var(--color-surface-subtle);
      border-color: var(--color-border-strong);
    }
    &:active:not(:disabled):not(.is-disabled) {
      transform: translateY(1px);
    }
  }

  &.variant-outline {
    background: transparent;
    color: var(--color-primary);
    border: 1px solid var(--color-primary);

    &:hover:not(:disabled):not(.is-disabled) {
      background: var(--color-primary-light);
    }
  }

  &.variant-danger {
    background: var(--color-danger);
    color: #ffffff;
    border: 1px solid #b91c1c;

    &:hover:not(:disabled):not(.is-disabled) {
      background: #dc2626;
    }
  }

  &.variant-success {
    background: var(--color-success);
    color: #ffffff;
    border: 1px solid #059669;

    &:hover:not(:disabled):not(.is-disabled) {
      background: #059669;
    }
  }

  &.variant-ghost {
    background: transparent;
    color: var(--color-text-secondary);
    border: 1px solid transparent;

    &:hover:not(:disabled):not(.is-disabled) {
      background: var(--color-surface-subtle);
      color: var(--color-text-main);
    }
  }

  &:disabled,
  &.is-disabled {
    opacity: 0.55;
    cursor: not-allowed;
    box-shadow: none;
    transform: none !important;
  }

  .spinner {
    width: 14px;
    height: 14px;
    border: 2px solid currentColor;
    border-right-color: transparent;
    border-radius: 50%;
    animation: btn-spin 0.65s linear infinite;
  }
}

@keyframes btn-spin {
  to {
    transform: rotate(360deg);
  }
}
</style>
