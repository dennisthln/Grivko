<script setup lang="ts">
import { useAuthStore } from '~/stores/auth'
import UiButton from '~/components/UiButton.vue'
import UiFormField from '~/components/UiFormField.vue'
import UiIcon from '~/components/UiIcon.vue'

const auth = useAuthStore()
const email = ref('owner@example.com')
const password = ref('change-me-owner-password')
const error = ref('')

async function submit() {
  error.value = ''
  try {
    await auth.login(email.value, password.value)
    await navigateTo(auth.isAdmin ? '/dashboard' : '/employee', { replace: true })
  } catch (e: any) {
    error.value = e.message || 'Anmeldung fehlgeschlagen. Bitte Zugangsdaten prüfen.'
  }
}
</script>

<template>
  <main class="login-wrapper">
    <div class="login-panel">
      <!-- Brand Header -->
      <div class="login-brand">
        <div class="brand-emblem">
          <svg viewBox="0 0 24 24" width="24" height="24" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round">
            <path d="M14.7 6.3a1 1 0 0 0 0 1.4l1.6 1.6a1 1 0 0 0 1.4 0l3.77-3.77a6 6 0 0 1-7.94 7.94l-6.91 6.91a2.12 2.12 0 0 1-3-3l6.91-6.91a6 6 0 0 1 7.94-7.94l-3.76 3.76z" />
          </svg>
        </div>
        <div class="brand-text">
          <span class="brand-title">Werkstatt<span class="brand-accent">OS</span></span>
          <span class="brand-subtitle">Betriebsplattform & Service-Terminal</span>
        </div>
      </div>

      <!-- Welcome Copy -->
      <div class="login-intro">
        <h2>Willkommen zurück</h2>
        <p>Melde dich mit den Zugangsdaten deines Betriebs an.</p>
      </div>

      <!-- Error Alert -->
      <div v-if="error" class="login-error-alert" role="alert">
        <UiIcon name="alert" :size="16" />
        <span>{{ error }}</span>
      </div>

      <!-- Form -->
      <form class="login-form" @submit.prevent="submit">
        <UiFormField label="E-Mail-Adresse" id="login-email" required>
          <input
            id="login-email"
            v-model="email"
            type="email"
            autocomplete="username"
            placeholder="mechaniker@werkstatt.de"
            required
          >
        </UiFormField>

        <UiFormField label="Passwort" id="login-password" required>
          <input
            id="login-password"
            v-model="password"
            type="password"
            autocomplete="current-password"
            placeholder="••••••••••••"
            required
          >
        </UiFormField>

        <div class="form-submit-row">
          <UiButton
            type="submit"
            variant="primary"
            size="lg"
            :loading="auth.loading"
            class="submit-button"
          >
            Anmelden
          </UiButton>
        </div>
      </form>

      <!-- Footer Info -->
      <footer class="login-footer">
        <span>WerkstattOS v2.0 · Automotive Engineering Platform</span>
      </footer>
    </div>
  </main>
</template>

<style scoped lang="scss">
.login-wrapper {
  min-height: 100vh;
  display: flex;
  align-items: center;
  justify-content: center;
  background-color: var(--color-canvas);
  background-image: 
    radial-gradient(at 100% 0%, rgba(2, 132, 199, 0.08) 0px, transparent 50%),
    radial-gradient(at 0% 100%, rgba(16, 185, 129, 0.05) 0px, transparent 50%);
  padding: 24px;
}

.login-panel {
  width: 100%;
  max-width: 420px;
  background: var(--color-surface);
  border: 1px solid var(--color-border);
  border-radius: var(--radius-xl);
  box-shadow: var(--shadow-lg);
  padding: 36px 32px;
  display: flex;
  flex-direction: column;
}

.login-brand {
  display: flex;
  align-items: center;
  gap: 12px;
  margin-bottom: 28px;

  .brand-emblem {
    width: 42px;
    height: 42px;
    border-radius: var(--radius-md);
    background: linear-gradient(135deg, #0284c7 0%, #0369a1 100%);
    color: #ffffff;
    display: flex;
    align-items: center;
    justify-content: center;
    box-shadow: 0 4px 10px rgba(2, 132, 199, 0.3);
  }

  .brand-text {
    display: flex;
    flex-direction: column;
  }

  .brand-title {
    font-size: 1.35rem;
    font-weight: 800;
    letter-spacing: -0.035em;
    color: var(--color-text-main);
  }

  .brand-accent {
    color: var(--color-primary);
  }

  .brand-subtitle {
    font-size: 0.725rem;
    color: var(--color-text-muted);
    font-weight: 500;
  }
}

.login-intro {
  margin-bottom: 24px;

  h2 {
    margin: 0;
    font-size: 1.3rem;
    font-weight: 800;
    letter-spacing: -0.02em;
    color: var(--color-text-main);
  }

  p {
    margin: 4px 0 0;
    font-size: 0.85rem;
    color: var(--color-text-secondary);
  }
}

.login-error-alert {
  display: flex;
  align-items: center;
  gap: 8px;
  background: var(--color-danger-bg);
  border: 1px solid #fecaca;
  color: var(--color-danger-text);
  padding: 10px 14px;
  border-radius: var(--radius-sm);
  font-size: 0.825rem;
  margin-bottom: 20px;
}

.login-form {
  display: flex;
  flex-direction: column;
  gap: 16px;
}

.form-submit-row {
  margin-top: 8px;

  .submit-button {
    width: 100%;
  }
}

.login-footer {
  margin-top: 32px;
  padding-top: 20px;
  border-top: 1px solid var(--color-border-subtle);
  text-align: center;
  font-size: 0.725rem;
  color: var(--color-text-muted);
}
</style>
