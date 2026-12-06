<script setup lang="ts">
import UiIcon from './UiIcon.vue'

withDefaults(
  defineProps<{
    title: string
    value: string | number
    subtext?: string
    trend?: 'positive' | 'negative' | 'neutral'
    icon?: string
    tone?: 'primary' | 'success' | 'warning' | 'danger' | 'info' | 'purple'
  }>(),
  {
    subtext: undefined,
    trend: 'neutral',
    icon: undefined,
    tone: 'primary',
  }
)
</script>

<template>
  <div class="ui-stat-card" :class="`tone-${tone}`">
    <div class="stat-main">
      <span class="stat-title">{{ title }}</span>
      <div class="stat-value">
        <slot name="value">{{ value }}</slot>
      </div>
      <p v-if="subtext || $slots.subtext" class="stat-subtext" :class="`trend-${trend}`">
        <slot name="subtext">{{ subtext }}</slot>
      </p>
    </div>
    <div v-if="icon" class="stat-icon-wrap">
      <UiIcon :name="icon" :size="22" />
    </div>
  </div>
</template>

<style scoped lang="scss">
.ui-stat-card {
  position: relative;
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
  padding: 20px;
  background: var(--color-surface);
  border: 1px solid var(--color-border);
  border-radius: var(--radius-lg);
  box-shadow: var(--shadow-xs);
  transition: box-shadow 0.16s ease, border-color 0.16s ease;

  &:hover {
    border-color: var(--color-border-strong);
    box-shadow: var(--shadow-sm);
  }

  .stat-main {
    display: flex;
    flex-direction: column;
    min-width: 0;
  }

  .stat-title {
    font-size: 0.775rem;
    font-weight: 700;
    text-transform: uppercase;
    letter-spacing: 0.05em;
    color: var(--color-text-secondary);
    margin-bottom: 8px;
  }

  .stat-value {
    font-size: 1.85rem;
    font-weight: 800;
    line-height: 1.1;
    color: var(--color-text-main);
    letter-spacing: -0.03em;
    font-feature-settings: "tnum";
    font-variant-numeric: tabular-nums;

    :deep(small) {
      font-size: 0.875rem;
      font-weight: 500;
      color: var(--color-text-muted);
      letter-spacing: 0;
      margin-left: 2px;
    }
  }

  .stat-subtext {
    margin: 8px 0 0;
    font-size: 0.8rem;
    color: var(--color-text-secondary);
    line-height: 1.35;

    &.trend-positive {
      color: var(--color-success-text);
      font-weight: 600;
    }
    &.trend-negative {
      color: var(--color-danger-text);
      font-weight: 600;
    }
  }

  .stat-icon-wrap {
    display: flex;
    align-items: center;
    justify-content: center;
    width: 44px;
    height: 44px;
    border-radius: var(--radius-md);
    background: var(--color-surface-subtle);
    color: var(--color-primary);
    flex-shrink: 0;
  }

  &.tone-primary .stat-icon-wrap {
    background: var(--color-primary-light);
    color: var(--color-primary-dark);
  }
  &.tone-success .stat-icon-wrap {
    background: var(--color-success-bg);
    color: var(--color-success-text);
  }
  &.tone-warning .stat-icon-wrap {
    background: var(--color-warning-bg);
    color: var(--color-warning-text);
  }
  &.tone-danger .stat-icon-wrap {
    background: var(--color-danger-bg);
    color: var(--color-danger-text);
  }
  &.tone-purple .stat-icon-wrap {
    background: var(--color-purple-bg);
    color: var(--color-purple-text);
  }
}
</style>
