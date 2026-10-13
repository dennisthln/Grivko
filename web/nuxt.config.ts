export default defineNuxtConfig({
  compatibilityDate: '2025-01-01',
  devtools: { enabled: true },
  modules: ['@pinia/nuxt'],
  css: ['~/assets/scss/main.scss'],
  runtimeConfig: { public: { apiBase: 'http://localhost:8080/api/v1' } },
  typescript: { strict: true, typeCheck: true },
})
