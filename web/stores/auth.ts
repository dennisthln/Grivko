import { defineStore } from 'pinia'
import { apiFetch } from '~/services/api'

type Me = { userId: string; tenantId: string; displayName: string; permissions: string[] }

export const useAuthStore = defineStore('auth', {
  state: () => ({ accessToken: import.meta.client ? localStorage.getItem('workshop.accessToken') : null as string | null, me: null as Me | null, loading: false }),
  getters: { isAuthenticated: state => Boolean(state.accessToken) },
  actions: {
    async login(email: string, password: string) {
      this.loading = true
      try { const result = await apiFetch<{ accessToken: string }>('/auth/login', { method: 'POST', body: { email, password } }); this.accessToken = result.accessToken; localStorage.setItem('workshop.accessToken', result.accessToken); this.me = await apiFetch<Me>('/me') } finally { this.loading = false }
    },
    logout() { this.accessToken = null; this.me = null; localStorage.removeItem('workshop.accessToken'); return navigateTo('/login') },
    async loadMe() { if (this.accessToken && !this.me) this.me = await apiFetch<Me>('/me') },
  },
})

