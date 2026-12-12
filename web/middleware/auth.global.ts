import { ApiError } from '~/services/api'
import { useAuthStore } from '~/stores/auth'

export default defineNuxtRouteMiddleware(async (to) => {
  // localStorage is only available in the browser. Do not redirect during SSR
  // based on an auth state that cannot contain the persisted client token yet.
  if (import.meta.server) return

  const auth = useAuthStore()
  // The middleware can run before a client-side navigation has rendered the
  // persistence plugin, so restore explicitly as a defensive measure.
  auth.restore()
  if (to.path === '/login') { if (auth.isAuthenticated) return navigateTo(auth.isAdmin ? '/dashboard' : '/employee'); return }
  if (!auth.isAuthenticated) return navigateTo('/login')
  try { await auth.loadMe() } catch (error) {
    // Only an actual 401 means the session is no longer valid. Network errors,
    // timeouts and 5xx responses must keep the user on the current page.
    if (error instanceof ApiError && error.status === 401) return auth.logout()
  }
  const employeeOnly = to.path === '/employee' || to.path.startsWith('/employee/')
  const employeeAllowed = employeeOnly || ['/work-orders', '/tasks', '/calendar', '/quality-control', '/resources', '/customers', '/vehicles', '/notifications', '/leave', '/letters', '/documents'].some(path => to.path === path || to.path.startsWith(`${path}/`))
  const employeeWritePage = ['/work-orders/new', '/customers/new', '/staff', '/inventory', '/invoices', '/offers', '/reports', '/settings', '/workshop-profile'].some(path => to.path === path || to.path.startsWith(`${path}/`))
  if (!auth.isAdmin && (!employeeAllowed || employeeWritePage)) return navigateTo('/employee')
  if (auth.isAdmin && employeeOnly) return navigateTo('/dashboard')
})
