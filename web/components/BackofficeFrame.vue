<script setup lang="ts">
import { useAuthStore } from '~/stores/auth'
import { apiFetch } from '~/services/api'
import UiIcon from './UiIcon.vue'

const auth = useAuthStore()
const route = useRoute()

const mobileMenuOpen = ref(false)
const searchOpen = ref(false)
const searchQuery = ref('')
const searchLoading = ref(false)
const searchResults = reactive({
  customers: [] as any[],
  vehicles: [] as any[],
  orders: [] as any[],
})

const expandedGroups = reactive<Record<string, boolean>>({
  Betrieb: true,
  Werkstatt: true,
  'Kunden & Fahrzeuge': true,
  Team: false,
  Finanzen: false,
  System: false,
})

const groups = [
  {
    label: 'Betrieb',
    icon: 'work-orders',
    links: [
      { label: 'Einsätze', to: '/service-jobs', icon: 'calendar' },
      { label: 'Kalender', to: '/calendar', icon: 'calendar' },
      { label: 'Aufgaben', to: '/tasks', icon: 'tasks' },
    ],
  },
  {
    label: 'Werkstatt',
    icon: 'work-orders',
    links: [
      { label: 'Werkstattaufträge', to: '/work-orders', icon: 'work-orders' },
      { label: 'Fahrzeuge', to: '/vehicles', icon: 'vehicles' },
      { label: 'Qualitätskontrolle', to: '/quality-control', icon: 'quality' },
      { label: 'Ressourcen', to: '/resources', icon: 'resources' },
    ],
  },
  {
    label: 'Kunden',
    icon: 'customers',
    links: [
      { label: 'Kunden', to: '/customers', icon: 'customers' },
    ],
  },
  {
    label: 'Team',
    icon: 'staff',
    links: [
      { label: 'Mitarbeitende', to: '/staff', icon: 'staff' },
      { label: 'Anwesenheit', to: '/attendance', icon: 'attendance' },
      { label: 'Urlaub & Abwesenheit', to: '/leave', icon: 'calendar' },
    ],
  },
  {
    label: 'Finanzen',
    icon: 'invoices',
    links: [
      { label: 'Lager & Teile', to: '/inventory', icon: 'inventory' },
      { label: 'Rechnungen', to: '/invoices', icon: 'invoices' },
      { label: 'Angebote', to: '/offers', icon: 'invoices' },
      { label: 'Berichte', to: '/reports', icon: 'reports' },
    ],
  },
  {
    label: 'System',
    icon: 'settings',
    links: [
      { label: 'Benachrichtigungen', to: '/notifications', icon: 'notifications' },
      { label: 'Werkstattprofil', to: '/workshop-profile', icon: 'settings' },
      { label: 'Stempeluhren', to: '/time-clocks', icon: 'settings' },
      { label: 'Rollen & Berechtigungen', to: '/roles', icon: 'settings' },
    ],
  },
  {
    label: 'Kommunikation',
    icon: 'notifications',
    links: [
      { label: 'Briefe', to: '/letters', icon: 'work-orders' },
      { label: 'Dokumente', to: '/documents', icon: 'work-orders' },
    ],
  },
]

const visibleGroups = computed(() => {
  if (auth.isAdmin) return groups
  return groups
    .map(group => ({
      ...group,
      links: group.links.filter(link =>
        ['/service-jobs', '/work-orders', '/calendar', '/tasks', '/quality-control', '/resources', '/customers', '/vehicles', '/notifications', '/leave', '/letters', '/documents'].includes(link.to)
      ),
    }))
    .filter(group => group.links.length > 0)
})

function isLinkActive(to: string) {
  if (to === '/dashboard') return route.path === '/dashboard'
  return route.path === to || route.path.startsWith(`${to}/`)
}

function isGroupActive(group: typeof groups[number]) {
  return group.links.some(link => isLinkActive(link.to))
}

function toggleGroup(label: string) {
  expandedGroups[label] = !expandedGroups[label]
}

// Global Spotlight Search
let searchTimer: ReturnType<typeof setTimeout> | undefined
async function runSearch() {
  const term = searchQuery.value.trim()
  if (!term) {
    searchResults.customers = []
    searchResults.vehicles = []
    searchResults.orders = []
    return
  }
  searchLoading.value = true
  try {
    const encoded = encodeURIComponent(term)
    const [customers, vehicles, orders] = await Promise.all([
      apiFetch<any>(`/customers?search=${encoded}&pageSize=6`).catch(() => ({ items: [] })),
      apiFetch<any[]>(`/vehicles?search=${encoded}`).catch(() => []),
      apiFetch<any[]>(`/work-orders?search=${encoded}`).catch(() => []),
    ])
    searchResults.customers = customers.items || []
    searchResults.vehicles = (vehicles || []).slice(0, 6)
    searchResults.orders = (orders || []).slice(0, 6)
  } catch {
    // Gracefully keep current results
  } finally {
    searchLoading.value = false
  }
}

watch(searchQuery, () => {
  if (searchTimer) clearTimeout(searchTimer)
  searchTimer = setTimeout(runSearch, 200)
})

function openSearch() {
  searchOpen.value = true
  nextTick(() => {
    document.querySelector<HTMLInputElement>('.spotlight-input')?.focus()
  })
}

function closeSearch() {
  searchOpen.value = false
  searchQuery.value = ''
  searchResults.customers = []
  searchResults.vehicles = []
  searchResults.orders = []
}

function onShortcut(event: KeyboardEvent) {
  if ((event.metaKey || event.ctrlKey) && event.key.toLowerCase() === 'k') {
    event.preventDefault()
    if (searchOpen.value) {
      closeSearch()
    } else {
      openSearch()
    }
  }
  if (event.key === 'Escape' && searchOpen.value) {
    closeSearch()
  }
}

watch(() => route.path, () => {
  mobileMenuOpen.value = false
})

onMounted(() => window.addEventListener('keydown', onShortcut))
onBeforeUnmount(() => window.removeEventListener('keydown', onShortcut))

const userInitials = computed(() => {
  const name = auth.me?.displayName || 'Lukas'
  const parts = name.trim().split(/\s+/)
  const p0 = parts[0]
  const p1 = parts[1]
  if (p0 && p1) return `${p0.charAt(0)}${p1.charAt(0)}`.toUpperCase()
  return name.slice(0, 2).toUpperCase()
})
</script>

<template>
  <div class="bo-layout">
    <!-- Backdrop for mobile drawer -->
    <div
      v-if="mobileMenuOpen"
      class="mobile-backdrop"
      @click="mobileMenuOpen = false"
    />

    <!-- Sidebar Navigation -->
    <aside class="bo-sidebar" :class="{ 'is-mobile-open': mobileMenuOpen }">
      <!-- App Brand Header -->
      <div class="sidebar-header">
        <NuxtLink to="/dashboard" class="brand-link">
          <div class="brand-emblem">
            <svg viewBox="0 0 24 24" width="20" height="20" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round">
              <path d="M14.7 6.3a1 1 0 0 0 0 1.4l1.6 1.6a1 1 0 0 0 1.4 0l3.77-3.77a6 6 0 0 1-7.94 7.94l-6.91 6.91a2.12 2.12 0 0 1-3-3l6.91-6.91a6 6 0 0 1 7.94-7.94l-3.76 3.76z" />
            </svg>
          </div>
          <div class="brand-text">
            <span class="brand-title">Grivko</span>
            <span class="brand-tag">PRO WORKSHOP</span>
          </div>
        </NuxtLink>
        <button class="mobile-close-btn" @click="mobileMenuOpen = false" aria-label="Menü schließen">
          <UiIcon name="close" :size="18" />
        </button>
      </div>

      <!-- Navigation Links -->
      <nav class="sidebar-nav">
        <!-- Dashboard Item -->
        <NuxtLink
          to="/dashboard"
          class="nav-item root-item"
          :class="{ 'is-active': isLinkActive('/dashboard') }"
        >
          <UiIcon name="dashboard" :size="18" class="nav-icon" />
          <span class="nav-text">Dashboard</span>
        </NuxtLink>

        <!-- Groups -->
        <div v-for="group in visibleGroups" :key="group.label" class="nav-group">
          <button
            type="button"
            class="group-toggle"
            :class="{ 'is-group-active': isGroupActive(group) }"
            @click="toggleGroup(group.label)"
          >
            <UiIcon :name="group.icon" :size="18" class="group-icon" />
            <span class="group-label">{{ group.label }}</span>
            <UiIcon
              :name="expandedGroups[group.label] || isGroupActive(group) ? 'chevron-up' : 'chevron-down'"
              :size="14"
              class="group-chevron"
            />
          </button>

          <div
            v-show="expandedGroups[group.label] || isGroupActive(group)"
            class="group-submenu"
          >
            <NuxtLink
              v-for="link in group.links"
              :key="link.to"
              :to="link.to"
              class="sub-item"
              :class="{ 'is-active': isLinkActive(link.to) }"
            >
              <span class="sub-dot" />
              <span>{{ link.label }}</span>
            </NuxtLink>
          </div>
        </div>
      </nav>

      <!-- Sidebar Footer / User Profile -->
      <div class="sidebar-footer">
        <NuxtLink
          v-if="auth.isAdmin"
          to="/settings"
          class="settings-link"
          :class="{ 'is-active': isLinkActive('/settings') }"
        >
          <UiIcon name="settings" :size="17" />
          <span>Einstellungen</span>
        </NuxtLink>

        <div class="user-card">
          <div class="user-avatar">
            {{ userInitials }}
          </div>
          <div class="user-info">
            <span class="user-name">{{ auth.me?.displayName || 'Administrator' }}</span>
            <span class="user-role">{{ auth.isAdmin ? 'Administrator' : 'Mitarbeiter' }}</span>
          </div>
          <button
            class="logout-btn"
            title="Abmelden"
            aria-label="Abmelden"
            @click="auth.logout"
          >
            <UiIcon name="logout" :size="16" />
          </button>
        </div>
      </div>
    </aside>

    <!-- Main Workspace -->
    <div class="bo-main">
      <!-- Slim Topbar -->
      <header class="bo-topbar">
        <div class="topbar-left">
          <button
            class="hamburger-btn"
            aria-label="Menü öffnen"
            @click="mobileMenuOpen = true"
          >
            <UiIcon name="menu" :size="20" />
          </button>

          <div class="topbar-breadcrumb">
            <span class="breadcrumb-kicker">Grivko</span>
            <span class="breadcrumb-sep">/</span>
            <span class="breadcrumb-active">{{ auth.isAdmin ? 'Backoffice' : 'Mitarbeiterbereich' }}</span>
          </div>
        </div>

        <div class="topbar-right">
          <!-- Spotlight Search Trigger -->
          <button class="search-trigger" @click="openSearch">
            <UiIcon name="search" :size="15" class="search-icon" />
            <span class="search-placeholder">Kunde, Kennzeichen, Auftrag suchen…</span>
            <kbd class="search-kbd">⌘K</kbd>
          </button>

          <!-- Notification Bell -->
          <NuxtLink
            to="/notifications"
            class="icon-action-btn"
            title="Benachrichtigungen"
            aria-label="Benachrichtigungen"
          >
            <UiIcon name="notifications" :size="18" />
          </NuxtLink>

          <!-- Quick Action Button -->
          <NuxtLink
            to="/work-orders/new"
            class="topbar-cta-btn"
          >
            <UiIcon name="plus" :size="15" />
            <span>Neuer Auftrag</span>
          </NuxtLink>
        </div>
      </header>

      <!-- Content Area -->
      <main class="bo-content">
        <div class="content-container">
          <slot />
        </div>
      </main>
    </div>

    <!-- Spotlight Quick Search Modal -->
    <Teleport to="body">
      <div
        v-if="searchOpen"
        class="spotlight-overlay"
        @click.self="closeSearch"
      >
        <div class="spotlight-modal" role="dialog" aria-modal="true">
          <div class="spotlight-input-row">
            <UiIcon name="search" :size="18" class="spotlight-search-icon" />
            <input
              v-model="searchQuery"
              class="spotlight-input"
              placeholder="Suchbegriff eingeben (z. B. Kennzeichen, Name, FIN, Auftragsnr.)…"
              autofocus
            >
            <span v-if="searchLoading" class="spotlight-loader" />
            <button class="spotlight-esc" @click="closeSearch">ESC</button>
          </div>

          <div class="spotlight-results">
            <!-- Empty query hint -->
            <div v-if="!searchQuery.trim()" class="spotlight-hint">
              <UiIcon name="wrench" :size="20" />
              <p>Suche nach <strong>Kunden</strong>, <strong>Anlagen</strong> oder <strong>Aufträgen</strong> in deinem Betrieb.</p>
            </div>

            <!-- Loading state -->
            <div v-else-if="searchLoading" class="spotlight-empty">
              <span>Suche in den Betriebsdaten läuft…</span>
            </div>

            <!-- No results -->
            <div
              v-else-if="!searchResults.customers.length && !searchResults.vehicles.length && !searchResults.orders.length"
              class="spotlight-empty"
            >
              <UiIcon name="alert" :size="20" />
              <span>Keine Treffer für „{{ searchQuery }}“ gefunden.</span>
            </div>

            <!-- Results grid -->
            <div v-else class="spotlight-groups">
              <!-- Customers -->
              <div v-if="searchResults.customers.length" class="result-section">
                <div class="section-title">
                  <UiIcon name="customers" :size="14" />
                  <span>Kunden ({{ searchResults.customers.length }})</span>
                </div>
                <NuxtLink
                  v-for="item in searchResults.customers"
                  :key="item.id"
                  :to="`/customers/${item.id}`"
                  class="result-item"
                  @click="closeSearch"
                >
                  <div class="item-icon-box">
                    {{ (item.companyName || item.firstName || 'K')[0] }}
                  </div>
                  <div class="item-info">
                    <strong class="item-primary">{{ item.companyName || `${item.firstName || ''} ${item.lastName || ''}`.trim() }}</strong>
                    <span class="item-secondary">{{ item.customerNumber }} · {{ item.email || item.phone || 'Kundenakte' }}</span>
                  </div>
                </NuxtLink>
              </div>

              <!-- Vehicles -->
              <div v-if="searchResults.vehicles.length" class="result-section">
                <div class="section-title">
                  <UiIcon name="vehicles" :size="14" />
                  <span>Fahrzeuge ({{ searchResults.vehicles.length }})</span>
                </div>
                <NuxtLink
                  v-for="item in searchResults.vehicles"
                  :key="item.id"
                  :to="`/vehicles/${item.id}`"
                  class="result-item"
                  @click="closeSearch"
                >
                  <div class="item-icon-box vehicle">
                    <UiIcon name="car" :size="14" />
                  </div>
                  <div class="item-info">
                    <strong class="item-primary">{{ item.licensePlate || 'Ohne Kennzeichen' }}</strong>
                    <span class="item-secondary">{{ [item.manufacturer, item.model, item.vin].filter(Boolean).join(' · ') }}</span>
                  </div>
                </NuxtLink>
              </div>

              <!-- Orders -->
              <div v-if="searchResults.orders.length" class="result-section">
                <div class="section-title">
                  <UiIcon name="work-orders" :size="14" />
                  <span>Aufträge ({{ searchResults.orders.length }})</span>
                </div>
                <NuxtLink
                  v-for="item in searchResults.orders"
                  :key="item.id"
                  :to="`/work-orders/${item.id}`"
                  class="result-item"
                  @click="closeSearch"
                >
                  <div class="item-icon-box order">
                    <UiIcon name="work-orders" :size="14" />
                  </div>
                  <div class="item-info">
                    <strong class="item-primary">{{ item.orderNumber }} · {{ item.title }}</strong>
                    <span class="item-secondary">{{ item.customerName || 'Ohne Kunde' }} · {{ item.vehicle || 'Ohne Fahrzeug' }}</span>
                  </div>
                </NuxtLink>
              </div>
            </div>
          </div>
        </div>
      </div>
    </Teleport>
  </div>
</template>

<style scoped lang="scss">
.bo-layout {
  display: flex;
  min-height: 100vh;
  background-color: var(--color-canvas);
  color: var(--color-text-main);
}

/* Sidebar Styling */
.bo-sidebar {
  width: 260px;
  background-color: var(--color-surface);
  border-right: 1px solid var(--color-border);
  display: flex;
  flex-direction: column;
  flex-shrink: 0;
  position: sticky;
  top: 0;
  height: 100vh;
  z-index: 40;
  transition: transform 0.25s cubic-bezier(0.16, 1, 0.3, 1);
}

.sidebar-header {
  display: flex;
  align-items: center;
  justify-content: space-between;
  padding: 20px 18px 16px;
}

.brand-link {
  display: flex;
  align-items: center;
  gap: 10px;
  text-decoration: none;
  color: inherit;
}

.brand-emblem {
  display: flex;
  align-items: center;
  justify-content: center;
  width: 34px;
  height: 34px;
  border-radius: var(--radius-md);
  background: linear-gradient(135deg, #0284c7 0%, #0369a1 100%);
  color: #ffffff;
  box-shadow: 0 2px 6px rgba(2, 132, 199, 0.3);
}

.brand-text {
  display: flex;
  flex-direction: column;
}

.brand-title {
  font-size: 1.15rem;
  font-weight: 800;
  letter-spacing: -0.03em;
  color: var(--color-text-main);
}

.brand-accent {
  color: var(--color-primary);
}

.brand-tag {
  font-size: 0.6rem;
  font-weight: 800;
  letter-spacing: 0.1em;
  color: var(--color-text-muted);
}

.mobile-close-btn {
  display: none;
  padding: 6px;
  color: var(--color-text-secondary);
  border-radius: var(--radius-sm);

  &:hover {
    background: var(--color-surface-subtle);
  }
}

/* Tenant Pill */
.tenant-pill {
  display: flex;
  align-items: center;
  gap: 8px;
  margin: 0 14px 14px;
  padding: 8px 12px;
  background: var(--color-surface-subtle);
  border: 1px solid var(--color-border);
  border-radius: var(--radius-sm);
  font-size: 0.775rem;

  .tenant-dot {
    width: 7px;
    height: 7px;
    border-radius: 50%;
    background: var(--color-success);
    box-shadow: 0 0 0 2px rgba(16, 185, 129, 0.2);
  }

  .tenant-name {
    font-weight: 600;
    color: var(--color-text-main);
    overflow: hidden;
    text-overflow: ellipsis;
    white-space: nowrap;
    flex: 1;
  }

  .tenant-status {
    font-size: 0.7rem;
    font-weight: 700;
    color: var(--color-success-text);
  }
}

/* Navigation Items */
.sidebar-nav {
  flex: 1;
  overflow-y: auto;
  padding: 0 10px;
  display: flex;
  flex-direction: column;
  gap: 3px;
}

.nav-item {
  display: flex;
  align-items: center;
  gap: 10px;
  padding: 8px 12px;
  border-radius: var(--radius-sm);
  color: var(--color-text-secondary);
  font-size: 0.85rem;
  font-weight: 600;
  text-decoration: none;
  transition: all 0.15s ease;

  .nav-icon {
    color: var(--color-text-muted);
    transition: color 0.15s ease;
  }

  &:hover {
    background-color: var(--color-surface-subtle);
    color: var(--color-text-main);

    .nav-icon {
      color: var(--color-text-main);
    }
  }

  &.is-active {
    background-color: var(--color-primary-light);
    color: var(--color-primary-dark);

    .nav-icon {
      color: var(--color-primary-dark);
    }
  }
}

.root-item {
  margin-bottom: 6px;
}

.nav-group {
  display: flex;
  flex-direction: column;
  margin-bottom: 4px;
}

.group-toggle {
  display: flex;
  align-items: center;
  gap: 10px;
  width: 100%;
  padding: 8px 12px;
  border-radius: var(--radius-sm);
  color: var(--color-text-secondary);
  font-size: 0.85rem;
  font-weight: 600;
  transition: all 0.15s ease;

  .group-icon {
    color: var(--color-text-muted);
  }

  .group-label {
    flex: 1;
    text-align: left;
  }

  .group-chevron {
    color: var(--color-text-muted);
    transition: transform 0.15s ease;
  }

  &:hover {
    background-color: var(--color-surface-subtle);
    color: var(--color-text-main);

    .group-icon, .group-chevron {
      color: var(--color-text-main);
    }
  }

  &.is-group-active {
    color: var(--color-primary-dark);
    .group-icon {
      color: var(--color-primary);
    }
  }
}

.group-submenu {
  display: flex;
  flex-direction: column;
  gap: 2px;
  padding-left: 28px;
  margin-top: 2px;
}

.sub-item {
  display: flex;
  align-items: center;
  gap: 8px;
  padding: 6px 12px;
  border-radius: var(--radius-xs);
  color: var(--color-text-secondary);
  font-size: 0.825rem;
  font-weight: 500;
  text-decoration: none;
  transition: all 0.15s ease;

  .sub-dot {
    width: 4px;
    height: 4px;
    border-radius: 50%;
    background-color: var(--color-border-strong);
    transition: background-color 0.15s ease;
  }

  &:hover {
    color: var(--color-text-main);
    background-color: var(--color-surface-subtle);

    .sub-dot {
      background-color: var(--color-primary);
    }
  }

  &.is-active {
    color: var(--color-primary-dark);
    font-weight: 700;
    background-color: var(--color-primary-light);

    .sub-dot {
      background-color: var(--color-primary-dark);
      transform: scale(1.3);
    }
  }
}

/* Sidebar Footer */
.sidebar-footer {
  padding: 12px 14px;
  border-top: 1px solid var(--color-border);
  display: flex;
  flex-direction: column;
  gap: 10px;
}

.settings-link {
  display: flex;
  align-items: center;
  gap: 9px;
  padding: 7px 10px;
  border-radius: var(--radius-sm);
  font-size: 0.8rem;
  font-weight: 600;
  color: var(--color-text-secondary);
  text-decoration: none;
  transition: all 0.15s ease;

  &:hover {
    background: var(--color-surface-subtle);
    color: var(--color-text-main);
  }

  &.is-active {
    background: var(--color-primary-light);
    color: var(--color-primary-dark);
  }
}

.user-card {
  display: flex;
  align-items: center;
  gap: 10px;
  padding: 8px 10px;
  background: var(--color-surface-subtle);
  border-radius: var(--radius-md);
}

.user-avatar {
  width: 32px;
  height: 32px;
  border-radius: 50%;
  background: linear-gradient(135deg, #e0f2fe 0%, #bae6fd 100%);
  color: var(--color-primary-dark);
  font-size: 0.75rem;
  font-weight: 800;
  display: flex;
  align-items: center;
  justify-content: center;
  flex-shrink: 0;
}

.user-info {
  display: flex;
  flex-direction: column;
  min-width: 0;
  flex: 1;

  .user-name {
    font-size: 0.8rem;
    font-weight: 700;
    color: var(--color-text-main);
    overflow: hidden;
    text-overflow: ellipsis;
    white-space: nowrap;
  }

  .user-role {
    font-size: 0.7rem;
    color: var(--color-text-muted);
  }
}

.logout-btn {
  display: flex;
  align-items: center;
  justify-content: center;
  padding: 6px;
  border-radius: var(--radius-xs);
  color: var(--color-text-muted);
  transition: all 0.15s ease;

  &:hover {
    color: var(--color-danger);
    background: var(--color-danger-bg);
  }
}

/* Workspace Main */
.bo-main {
  flex: 1;
  display: flex;
  flex-direction: column;
  min-width: 0;
}

/* Topbar */
.bo-topbar {
  height: 60px;
  background-color: var(--color-surface);
  border-bottom: 1px solid var(--color-border);
  display: flex;
  align-items: center;
  justify-content: space-between;
  padding: 0 28px;
  position: sticky;
  top: 0;
  z-index: 30;
}

.topbar-left {
  display: flex;
  align-items: center;
  gap: 14px;
}

.hamburger-btn {
  display: none;
  padding: 6px;
  color: var(--color-text-secondary);
  border-radius: var(--radius-sm);

  &:hover {
    background: var(--color-surface-subtle);
  }
}

.topbar-breadcrumb {
  display: flex;
  align-items: center;
  gap: 8px;
  font-size: 0.8rem;

  .breadcrumb-kicker {
    font-weight: 700;
    color: var(--color-text-muted);
    text-transform: uppercase;
    letter-spacing: 0.05em;
  }

  .breadcrumb-sep {
    color: var(--color-border-strong);
  }

  .breadcrumb-active {
    font-weight: 600;
    color: var(--color-text-secondary);
  }
}

.topbar-right {
  display: flex;
  align-items: center;
  gap: 10px;
}

.search-trigger {
  display: flex;
  align-items: center;
  gap: 9px;
  padding: 7px 12px;
  background: var(--color-canvas);
  border: 1px solid var(--color-border);
  border-radius: var(--radius-sm);
  color: var(--color-text-muted);
  font-size: 0.8rem;
  width: 270px;
  transition: all 0.15s ease;

  &:hover {
    border-color: var(--color-primary);
    background: var(--color-surface);
    color: var(--color-text-secondary);
  }

  .search-placeholder {
    flex: 1;
    text-align: left;
    white-space: nowrap;
    overflow: hidden;
    text-overflow: ellipsis;
  }

  .search-kbd {
    background: var(--color-surface);
    border: 1px solid var(--color-border-strong);
    border-radius: 4px;
    padding: 1px 5px;
    font-size: 0.7rem;
    font-family: inherit;
    font-weight: 700;
    color: var(--color-text-secondary);
  }
}

.icon-action-btn {
  display: flex;
  align-items: center;
  justify-content: center;
  width: 36px;
  height: 36px;
  border-radius: var(--radius-sm);
  border: 1px solid var(--color-border);
  background: var(--color-surface);
  color: var(--color-text-secondary);
  transition: all 0.15s ease;

  &:hover {
    background: var(--color-surface-subtle);
    color: var(--color-text-main);
  }
}

.topbar-cta-btn {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  padding: 8px 14px;
  background: var(--color-primary);
  color: #ffffff;
  border-radius: var(--radius-sm);
  font-size: 0.825rem;
  font-weight: 700;
  text-decoration: none;
  box-shadow: 0 1px 2px rgba(2, 132, 199, 0.25);
  transition: all 0.15s ease;

  &:hover {
    background: var(--color-primary-hover);
    box-shadow: 0 2px 4px rgba(2, 132, 199, 0.35);
  }
}

/* Content */
.bo-content {
  flex: 1;
  padding: 28px;
}

.content-container {
  max-width: 1440px;
  margin: 0 auto;
}

/* Spotlight Search Overlay */
.spotlight-overlay {
  position: fixed;
  inset: 0;
  z-index: 100;
  background: rgba(15, 23, 42, 0.5);
  backdrop-filter: blur(4px);
  display: flex;
  align-items: flex-start;
  justify-content: center;
  padding: 80px 16px 20px;
}

.spotlight-modal {
  width: 100%;
  max-width: 640px;
  background: var(--color-surface);
  border: 1px solid var(--color-border);
  border-radius: var(--radius-lg);
  box-shadow: var(--shadow-xl);
  overflow: hidden;
  display: flex;
  flex-direction: column;
}

.spotlight-input-row {
  display: flex;
  align-items: center;
  gap: 12px;
  padding: 14px 18px;
  border-bottom: 1px solid var(--color-border);

  .spotlight-search-icon {
    color: var(--color-primary);
  }

  .spotlight-input {
    flex: 1;
    border: none;
    outline: none;
    font-size: 0.95rem;
    color: var(--color-text-main);
    background: transparent;

    &::placeholder {
      color: var(--color-text-muted);
    }
  }

  .spotlight-loader {
    width: 14px;
    height: 14px;
    border: 2px solid var(--color-primary);
    border-right-color: transparent;
    border-radius: 50%;
    animation: spotlight-spin 0.65s linear infinite;
  }

  .spotlight-esc {
    font-size: 0.7rem;
    font-weight: 700;
    color: var(--color-text-muted);
    background: var(--color-surface-subtle);
    border: 1px solid var(--color-border);
    border-radius: 4px;
    padding: 2px 6px;
  }
}

.spotlight-results {
  max-height: 480px;
  overflow-y: auto;
  padding: 12px;
}

.spotlight-hint,
.spotlight-empty {
  display: flex;
  align-items: center;
  justify-content: center;
  gap: 10px;
  padding: 36px 20px;
  color: var(--color-text-muted);
  font-size: 0.85rem;
  text-align: center;
}

.spotlight-groups {
  display: flex;
  flex-direction: column;
  gap: 16px;
}

.result-section {
  display: flex;
  flex-direction: column;
  gap: 4px;

  .section-title {
    display: flex;
    align-items: center;
    gap: 6px;
    font-size: 0.725rem;
    font-weight: 800;
    text-transform: uppercase;
    letter-spacing: 0.08em;
    color: var(--color-text-muted);
    padding: 4px 8px;
  }
}

.result-item {
  display: flex;
  align-items: center;
  gap: 12px;
  padding: 8px 10px;
  border-radius: var(--radius-sm);
  text-decoration: none;
  color: inherit;
  transition: background-color 0.15s ease;

  &:hover {
    background-color: var(--color-surface-subtle);
  }

  .item-icon-box {
    width: 32px;
    height: 32px;
    border-radius: var(--radius-sm);
    background: var(--color-primary-light);
    color: var(--color-primary-dark);
    display: flex;
    align-items: center;
    justify-content: center;
    font-weight: 700;
    font-size: 0.85rem;
    flex-shrink: 0;

    &.vehicle {
      background: var(--color-info-bg);
      color: var(--color-info-text);
    }
    &.order {
      background: var(--color-warning-bg);
      color: var(--color-warning-text);
    }
  }

  .item-info {
    display: flex;
    flex-direction: column;
    min-width: 0;
  }

  .item-primary {
    font-size: 0.85rem;
    color: var(--color-text-main);
  }

  .item-secondary {
    font-size: 0.75rem;
    color: var(--color-text-muted);
  }
}

@keyframes spotlight-spin {
  to { transform: rotate(360deg); }
}

/* Responsive Media Queries */
@media (max-width: 1024px) {
  .bo-sidebar {
    position: fixed;
    left: 0;
    top: 0;
    bottom: 0;
    transform: translateX(-100%);
    box-shadow: var(--shadow-xl);

    &.is-mobile-open {
      transform: translateX(0);
    }
  }

  .mobile-close-btn,
  .hamburger-btn {
    display: flex;
  }

  .mobile-backdrop {
    position: fixed;
    inset: 0;
    z-index: 35;
    background: rgba(15, 23, 42, 0.4);
    backdrop-filter: blur(2px);
  }

  .bo-topbar {
    padding: 0 16px;
  }

  .search-trigger {
    width: auto;
    .search-placeholder,
    .search-kbd {
      display: none;
    }
  }

  .bo-content {
    padding: 20px 16px;
  }
}
</style>
