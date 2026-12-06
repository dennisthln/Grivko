<script setup lang="ts">
defineProps<{
  label?: string
  id?: string
  required?: boolean
  hint?: string
  error?: string
}>()
</script>

<template>
  <div class="ui-form-field" :class="{ 'has-error': !!error }">
    <div v-if="label" class="field-label-row">
      <label :for="id" class="field-label">
        {{ label }}
        <span v-if="required" class="required-star" aria-hidden="true">*</span>
      </label>
      <span v-if="hint" class="field-hint">{{ hint }}</span>
    </div>
    <div class="field-control">
      <slot :id="id" :has-error="!!error" />
    </div>
    <p v-if="error" class="field-error" role="alert">{{ error }}</p>
  </div>
</template>

<style scoped lang="scss">
.ui-form-field {
  display: flex;
  flex-direction: column;
  gap: 6px;
  width: 100%;

  .field-label-row {
    display: flex;
    justify-content: space-between;
    align-items: baseline;
    font-size: 0.8rem;
  }

  .field-label {
    font-weight: 700;
    color: var(--color-text-secondary);
    display: inline-flex;
    align-items: center;
    gap: 3px;
  }

  .required-star {
    color: var(--color-danger);
    font-weight: 800;
  }

  .field-hint {
    color: var(--color-text-muted);
    font-size: 0.75rem;
  }

  .field-control {
    position: relative;
    width: 100%;

    :deep(input),
    :deep(select),
    :deep(textarea) {
      width: 100%;
      padding: 9px 12px;
      font-size: 0.875rem;
      border: 1px solid var(--color-border);
      border-radius: var(--radius-sm);
      background-color: var(--color-surface);
      color: var(--color-text-main);
      transition: border-color 0.15s ease, box-shadow 0.15s ease;

      &::placeholder {
        color: var(--color-text-muted);
      }

      &:focus {
        border-color: var(--color-primary);
        box-shadow: 0 0 0 3px var(--color-primary-light);
        outline: none;
      }
    }
  }

  &.has-error {
    .field-label {
      color: var(--color-danger);
    }
    .field-control :deep(input),
    .field-control :deep(select),
    .field-control :deep(textarea) {
      border-color: var(--color-danger);
      &:focus {
        box-shadow: 0 0 0 3px var(--color-danger-bg);
      }
    }
  }

  .field-error {
    margin: 2px 0 0;
    font-size: 0.775rem;
    color: var(--color-danger);
    font-weight: 500;
  }
}
</style>
