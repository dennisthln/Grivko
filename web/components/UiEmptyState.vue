<script setup lang="ts">
import UiIcon from './UiIcon.vue'
import UiButton from './UiButton.vue'

withDefaults(
  defineProps<{
    title: string
    description?: string
    icon?: string
    actionLabel?: string
    actionTo?: string
  }>(),
  {
    description: undefined,
    icon: 'search',
    actionLabel: undefined,
    actionTo: undefined,
  }
)

const emit = defineEmits<{
  action: []
}>()
</script>

<template>
  <div class="ui-empty-state">
    <div class="icon-wrap">
      <UiIcon :name="icon" :size="26" />
    </div>
    <h3 class="empty-title">{{ title }}</h3>
    <p v-if="description" class="empty-desc">{{ description }}</p>
    <div v-if="actionLabel || $slots.default" class="empty-actions">
      <slot>
        <UiButton
          v-if="actionLabel"
          :to="actionTo"
          variant="primary"
          size="sm"
          @click="emit('action')"
        >
          {{ actionLabel }}
        </UiButton>
      </slot>
    </div>
  </div>
</template>

<style scoped lang="scss">
.ui-empty-state {
  display: flex;
  flex-direction: column;
  align-items: center;
  justify-content: center;
  text-align: center;
  padding: 40px 20px;
  background: var(--color-surface);
  border: 1px dashed var(--color-border-strong);
  border-radius: var(--radius-lg);

  .icon-wrap {
    display: inline-flex;
    align-items: center;
    justify-content: center;
    width: 52px;
    height: 52px;
    border-radius: 50%;
    background: var(--color-surface-subtle);
    color: var(--color-text-muted);
    margin-bottom: 14px;
  }

  .empty-title {
    margin: 0;
    font-size: 1rem;
    font-weight: 700;
    color: var(--color-text-main);
  }

  .empty-desc {
    margin: 6px 0 0;
    font-size: 0.85rem;
    color: var(--color-text-secondary);
    max-width: 420px;
    line-height: 1.45;
  }

  .empty-actions {
    margin-top: 18px;
    display: flex;
    gap: 10px;
  }
}
</style>
