<script setup lang="ts">
import { apiFetch } from '~/services/api'
import BackofficeFrame from '~/components/BackofficeFrame.vue'
import UiPageHeader from '~/components/UiPageHeader.vue'
import UiButton from '~/components/UiButton.vue'
import UiCard from '~/components/UiCard.vue'
import UiEmptyState from '~/components/UiEmptyState.vue'
import UiIcon from '~/components/UiIcon.vue'

const customers = ref<any[]>([])
const search = ref('')
const loading = ref(true)

async function load() {
  loading.value = true
  try {
    const result = await apiFetch<{ items: any[] }>(
      `/customers?pageSize=50${search.value ? `&search=${encodeURIComponent(search.value)}` : ''}`
    )
    customers.value = result.items || []
  } catch {
    customers.value = []
  } finally {
    loading.value = false
  }
}

onMounted(load)
watch(search, load)
</script>

<template>
  <BackofficeFrame>
    <UiPageHeader
      eyebrow="CRM & Kundendienst"
      title="Kunden & Fahrzeuge"
      description="Kundenstamm, Kontaktdaten und zugeordnete Fahrzeuge der Werkstatt zentral verwalten."
    >
      <template #actions>
        <UiButton
          to="/customers/new"
          variant="primary"
          size="md"
          icon="plus"
        >
          Neuer Kunde
        </UiButton>
      </template>
    </UiPageHeader>

    <div class="customer-toolbar">
      <div class="search-wrap">
        <UiIcon name="search" :size="16" class="search-icon" />
        <input
          v-model="search"
          placeholder="Kunde, Firma oder Kundennummer suchen…"
        >
      </div>
      <span class="count-tag">{{ customers.length }} Kunden</span>
    </div>

    <UiCard padding="none">
      <div v-if="loading" class="customer-loading">
        <span class="spinner" />
        <span>Kundenliste wird geladen…</span>
      </div>

      <div v-else-if="!customers.length" class="empty-wrap">
        <UiEmptyState
          title="Keine Kunden gefunden"
          description="Lege einen neuen Kunden an oder passe deinen Suchbegriff an."
          icon="customers"
          action-label="Kunden anlegen"
          action-to="/customers/new"
        />
      </div>

      <div v-else class="customer-list">
        <div
          v-for="customer in customers"
          :key="customer.id"
          class="customer-row"
        >
          <div class="avatar-badge">
            {{ (customer.companyName || customer.firstName || '?')[0].toUpperCase() }}
          </div>

          <div class="customer-primary-info">
            <strong class="customer-name">
              {{ customer.companyName || `${customer.firstName || ''} ${customer.lastName || ''}`.trim() }}
            </strong>
            <span class="customer-meta">
              <span class="customer-number mono">{{ customer.customerNumber }}</span>
              <span class="meta-sep">·</span>
              <span>{{ customer.email || 'Keine E-Mail hinterlegt' }}</span>
            </span>
          </div>

          <div class="customer-contact">
            <span v-if="customer.phone || customer.mobilePhone" class="phone-item">
              <UiIcon name="wrench" :size="13" class="contact-icon" />
              {{ customer.phone || customer.mobilePhone }}
            </span>
            <span v-else class="muted-text">—</span>
          </div>

          <div class="customer-action">
            <UiButton
              :to="`/customers/${customer.id}`"
              variant="secondary"
              size="sm"
              iconRight="chevron-right"
            >
              Kundenakte
            </UiButton>
          </div>
        </div>
      </div>
    </UiCard>
  </BackofficeFrame>
</template>

<style scoped lang="scss">
.customer-toolbar {
  display: flex;
  align-items: center;
  gap: 14px;
  margin-bottom: 20px;
}

.search-wrap {
  display: flex;
  align-items: center;
  gap: 8px;
  flex: 1;
  background: var(--color-surface);
  border: 1px solid var(--color-border);
  border-radius: var(--radius-sm);
  padding: 8px 14px;
  box-shadow: var(--shadow-xs);

  .search-icon {
    color: var(--color-text-muted);
  }

  input {
    border: none;
    background: transparent;
    outline: none;
    width: 100%;
    font-size: 0.875rem;
    color: var(--color-text-main);

    &::placeholder {
      color: var(--color-text-muted);
    }
  }
}

.count-tag {
  font-size: 0.8rem;
  font-weight: 700;
  color: var(--color-text-secondary);
  background: var(--color-surface-subtle);
  border: 1px solid var(--color-border);
  padding: 8px 14px;
  border-radius: var(--radius-sm);
}

.customer-loading {
  display: flex;
  align-items: center;
  justify-content: center;
  gap: 10px;
  padding: 50px 20px;
  color: var(--color-text-muted);
  font-size: 0.875rem;

  .spinner {
    width: 18px;
    height: 18px;
    border: 2px solid var(--color-primary);
    border-right-color: transparent;
    border-radius: 50%;
    animation: cust-spin 0.65s linear infinite;
  }
}

.empty-wrap {
  padding: 30px 20px;
}

.customer-list {
  display: flex;
  flex-direction: column;
}

.customer-row {
  display: flex;
  align-items: center;
  gap: 16px;
  padding: 16px 22px;
  border-bottom: 1px solid var(--color-border-subtle);
  transition: background-color 0.15s ease;

  &:last-child {
    border-bottom: none;
  }

  &:hover {
    background-color: var(--color-surface-subtle);
  }
}

.avatar-badge {
  width: 38px;
  height: 38px;
  border-radius: 50%;
  background: var(--color-primary-light);
  color: var(--color-primary-dark);
  font-weight: 800;
  font-size: 0.85rem;
  display: flex;
  align-items: center;
  justify-content: center;
  flex-shrink: 0;
}

.customer-primary-info {
  display: flex;
  flex-direction: column;
  flex: 1;
  min-width: 0;

  .customer-name {
    font-size: 0.95rem;
    font-weight: 700;
    color: var(--color-text-main);
  }

  .customer-meta {
    font-size: 0.8rem;
    color: var(--color-text-muted);
    margin-top: 2px;
    display: flex;
    align-items: center;
    gap: 6px;
  }

  .customer-number {
    font-weight: 600;
    color: var(--color-text-secondary);
  }

  .meta-sep {
    color: var(--color-border-strong);
  }
}

.customer-contact {
  font-size: 0.85rem;
  color: var(--color-text-secondary);
  min-width: 150px;

  .phone-item {
    display: inline-flex;
    align-items: center;
    gap: 5px;
  }

  .contact-icon {
    color: var(--color-text-muted);
  }

  .muted-text {
    color: var(--color-text-muted);
  }
}

.customer-action {
  flex-shrink: 0;
}

@keyframes cust-spin {
  to { transform: rotate(360deg); }
}

@media (max-width: 768px) {
  .customer-contact {
    display: none;
  }
}
</style>
