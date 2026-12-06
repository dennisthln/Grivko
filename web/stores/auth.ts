import { defineStore } from 'pinia'
import { apiFetch } from '~/services/api'

type Me = { userId: string; tenantId: string; email: string; displayName: string; roles: string[]; permissions: string[] }

export const useAuthStore = defineStore('auth', {
  state: () => ({ accessToken: null as string | null, me: null as Me | null, loading: false }),
  getters: { isAuthenticated: state => Boolean(state.accessToken), isAdmin: state => Boolean(state.me?.permissions.includes('admin.panel')) },
  actions: {
    restore() {
      if (import.meta.client) this.accessToken = localStorage.getItem('workshop.accessToken')
    },
    async login(email: string, password: string) {
      this.loading = true
      try {
        const result = await apiFetch<{ accessToken: string; refreshToken: string }>('/auth/login', { method: 'POST', body: { email, password } })
        this.accessToken = result.accessToken
        localStorage.setItem('workshop.accessToken', result.accessToken)
        localStorage.setItem('workshop.refreshToken', result.refreshToken)
        this.me = await apiFetch<Me>('/me')
      } finally { this.loading = false }
    },
    logout() { this.accessToken = null; this.me = null; if (import.meta.client) { localStorage.removeItem('workshop.accessToken'); localStorage.removeItem('workshop.refreshToken') }; return navigateTo('/login') },
    async loadMe() { if (this.accessToken && !this.me) this.me = await apiFetch<Me>('/me') },
  },
})
