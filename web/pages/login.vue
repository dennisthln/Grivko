<script setup lang="ts">
import { useAuthStore } from '~/stores/auth'
const auth = useAuthStore()
const email = ref('owner@example.com')
const password = ref('change-me-owner-password')
const error = ref('')
async function submit() { error.value = ''; try { await auth.login(email.value, password.value); await navigateTo('/') } catch (e: any) { error.value = e.message } }
</script>

<template>
  <main class="login-page"><section class="login-card"><div class="brand"><span class="brand-mark">W</span><span>Werkstatt<span class="brand-muted">OS</span></span></div><p class="eyebrow">Werkstattverwaltung</p><h1>Anmelden</h1><p class="login-copy">Melde dich an, um deine Werkstatt zu verwalten.</p><form @submit.prevent="submit"><label>E-Mail-Adresse<input v-model="email" type="email" autocomplete="username" required></label><label>Passwort<input v-model="password" type="password" autocomplete="current-password" required></label><p v-if="error" class="form-error">{{ error }}</p><button class="primary-button" :disabled="auth.loading">{{ auth.loading ? 'Anmeldung…' : 'Anmelden' }}</button></form></section></main>
</template>

<style scoped lang="scss">
.login-page{min-height:100vh;display:grid;place-items:center;background:#f7f9fa}.login-card{width:min(410px,calc(100% - 40px));padding:42px;background:#fff;border:1px solid #e8ecef;border-radius:14px;box-shadow:0 16px 50px #1f29330b}.brand{display:flex;align-items:center;gap:10px;font-weight:800;font-size:20px;margin-bottom:52px}.brand-mark{display:grid;place-items:center;width:30px;height:30px;border-radius:9px;background:#146f73;color:#fff}.brand-muted{font-weight:500;color:#a2adb5}.login-card h1{font-size:28px;margin:0 0 8px}.login-copy{font-size:13px;color:#7b8794;margin:0 0 28px}.login-card form{display:grid;gap:18px}.login-card label{display:grid;gap:7px;font-size:11px;font-weight:800;color:#66737d}.login-card input{width:100%;padding:12px;border:1px solid #dfe5e8;border-radius:7px;font:inherit;font-weight:400;color:#1f2933}.login-card .primary-button{width:100%;cursor:pointer}.form-error{margin:0;color:#b4513d;font-size:12px}
</style>
