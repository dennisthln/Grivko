import { useAuthStore } from '~/stores/auth'

export default defineNuxtPlugin(() => {
  // Restore the token after Nuxt's SSR state has been hydrated. This prevents
  // the server's empty auth state from overwriting localStorage on refresh.
  useAuthStore().restore()
})
