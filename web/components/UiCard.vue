<script setup lang="ts">
import UiIcon from './UiIcon.vue'

withDefaults(
  defineProps<{
    title?: string
    eyebrow?: string
    subtitle?: string
    icon?: string
    padding?: 'none' | 'sm' | 'md' | 'lg'
  }>(),
  {
    title: undefined,
    eyebrow: undefined,
    subtitle: undefined,
    icon: undefined,
    padding: 'md',
  }
)
</script>

<template>
  <section class="ui-card" :class="`padding-${padding}`">
    <header v-if="title || eyebrow || subtitle || icon || $slots.header || $slots.actions" class="card-header">
      <slot name="header">
        <div class="header-main">
          <span v-if="eyebrow" class="eyebrow">{{ eyebrow }}</span>
          <div class="title-row">
            <UiIcon v-if="icon" :name="icon" :size="18" class="header-icon" />
            <h3 v-if="title" class="title">{{ title }}</h3>
          </div>
          <p v-if="subtitle" class="subtitle">{{ subtitle }}</p>
        </div>
        <div v-if="$slots.actions" class="card-actions">
          <slot name="actions" />
        </div>
      </slot>
    </header>

    <div class="card-body">
      <slot />
    </div>

    <footer v-if="$slots.footer" class="card-footer">
      <slot name="footer" />
    </footer>
  </section>
</template>

<style scoped lang="scss">
.ui-card {
  background: var(--color-surface);
  border: 1px solid var(--color-border);
  border-radius: var(--radius-lg);
  box-shadow: var(--shadow-xs);
  overflow: hidden;
  transition: box-shadow 0.16s ease, border-color 0.16s ease;

  .card-header {
    display: flex;
    align-items: flex-start;
    justify-content: space-between;
    gap: 16px;
    padding: 18px 22px;
    border-bottom: 1px solid var(--color-border-subtle);
  }

  .header-main {
    display: flex;
    flex-direction: column;
    min-width: 0;
  }

  .eyebrow {
    font-size: 0.725rem;
    font-weight: 700;
    text-transform: uppercase;
    letter-spacing: 0.08em;
    color: var(--color-text-muted);
    margin-bottom: 4px;
  }

  .title-row {
    display: flex;
    align-items: center;
    gap: 8px;
  }

  .header-icon {
    color: var(--color-primary);
  }

  .title {
    margin: 0;
    font-size: 1.05rem;
    font-weight: 700;
    letter-spacing: -0.015em;
    color: var(--color-text-main);
  }

  .subtitle {
    margin: 4px 0 0;
    font-size: 0.825rem;
    color: var(--color-text-secondary);
    line-height: 1.4;
  }

  .card-actions {
    display: flex;
    align-items: center;
    gap: 8px;
    flex-shrink: 0;
  }

  .card-body {
    width: 100%;
  }

  &.padding-none .card-body { padding: 0; }
  &.padding-sm .card-body { padding: 14px; }
  &.padding-md .card-body { padding: 22px; }
  &.padding-lg .card-body { padding: 30px; }

  .card-footer {
    padding: 14px 22px;
    background: var(--color-surface-subtle);
    border-top: 1px solid var(--color-border-subtle);
    display: flex;
    align-items: center;
    justify-content: space-between;
  }
}
</style>
