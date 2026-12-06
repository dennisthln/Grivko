<script setup lang="ts">
import UiIcon from './UiIcon.vue'

withDefaults(
  defineProps<{
    title: string
    eyebrow?: string
    description?: string
    backTo?: string
    backLabel?: string
  }>(),
  {
    eyebrow: undefined,
    description: undefined,
    backTo: undefined,
    backLabel: 'Zurück',
  }
)
</script>

<template>
  <header class="ui-page-header">
    <div class="header-content">
      <NuxtLink v-if="backTo" :to="backTo" class="back-link">
        <UiIcon name="chevron-left" :size="16" />
        <span>{{ backLabel }}</span>
      </NuxtLink>

      <div class="title-group">
        <span v-if="eyebrow" class="eyebrow">{{ eyebrow }}</span>
        <div class="heading-row">
          <h1 class="page-title">{{ title }}</h1>
          <slot name="badge" />
        </div>
        <p v-if="description" class="page-description">{{ description }}</p>
      </div>
    </div>

    <div v-if="$slots.actions" class="header-actions">
      <slot name="actions" />
    </div>
  </header>
</template>

<style scoped lang="scss">
.ui-page-header {
  display: flex;
  align-items: flex-end;
  justify-content: space-between;
  gap: 20px;
  margin-bottom: 24px;

  .header-content {
    display: flex;
    flex-direction: column;
    min-width: 0;
  }

  .back-link {
    display: inline-flex;
    align-items: center;
    gap: 4px;
    font-size: 0.8rem;
    font-weight: 600;
    color: var(--color-primary);
    margin-bottom: 8px;
    transition: transform 0.15s ease;

    &:hover {
      transform: translateX(-2px);
    }
  }

  .eyebrow {
    display: inline-block;
    font-size: 0.725rem;
    font-weight: 700;
    text-transform: uppercase;
    letter-spacing: 0.1em;
    color: var(--color-text-muted);
    margin-bottom: 4px;
  }

  .heading-row {
    display: flex;
    align-items: center;
    gap: 12px;
    flex-wrap: wrap;
  }

  .page-title {
    margin: 0;
    font-size: 1.85rem;
    font-weight: 800;
    letter-spacing: -0.035em;
    color: var(--color-text-main);
    line-height: 1.2;
  }

  .page-description {
    margin: 6px 0 0;
    font-size: 0.9rem;
    color: var(--color-text-secondary);
    line-height: 1.45;
  }

  .header-actions {
    display: flex;
    align-items: center;
    gap: 10px;
    flex-shrink: 0;
  }

  @media (max-width: 768px) {
    flex-direction: column;
    align-items: flex-start;
    gap: 16px;

    .page-title {
      font-size: 1.5rem;
    }

    .header-actions {
      width: 100%;
      flex-wrap: wrap;

      :deep(button),
      :deep(a) {
        flex: 1;
        justify-content: center;
      }
    }
  }
}
</style>
