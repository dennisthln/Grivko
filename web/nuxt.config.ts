export default defineNuxtConfig({
  compatibilityDate: '2025-01-01',
  devtools: { enabled: true },
  modules: ['@pinia/nuxt'],
  css: ['~/assets/scss/main.scss', '~/assets/scss/tasks.scss', '~/assets/scss/board.scss', '~/assets/scss/work-order-detail.scss'],
  runtimeConfig: { public: { apiBase: 'http://localhost:8080/api/v1' } },
  typescript: { strict: true, typeCheck: true },
})
