<script setup lang="ts">
const route = useRoute(); const router = useRouter(); const config = useRuntimeConfig(); const src = ref(''); const error = ref('')
async function load() { try { const token = localStorage.getItem('workshop.accessToken'); const path = String(route.query.path || ''); if (!path.startsWith('/')) throw new Error('Ungültiger PDF-Pfad.'); const response = await fetch(`${config.public.apiBase}${path}`, { headers: token ? { Authorization: `Bearer ${token}` } : {} }); if (!response.ok) throw new Error('PDF konnte nicht geladen werden.'); src.value = URL.createObjectURL(await response.blob()) } catch (e: any) { error.value = e.message } }
onMounted(load); onBeforeUnmount(() => { if (src.value) URL.revokeObjectURL(src.value) })
</script>

<template><BackofficeFrame><div class="page"><a class="back" href="#" @click.prevent="router.back()">← Zurück</a><div v-if="error" class="error">{{ error }}</div><div v-else-if="!src" class="state">PDF wird geladen…</div><PdfViewer v-else :src="src" :title="String(route.query.title || 'PDF')" @close="router.back()" /></div></BackofficeFrame></template>

<style scoped lang="scss">.page{min-height:70vh}.back{display:inline-block;color:#146f73;font-size:12px;font-weight:800;text-decoration:none;margin-bottom:14px}.state,.error{padding:22px;border-radius:8px;background:#fff;border:1px solid #e6ebed;font-size:12px}.error{color:#9b3f3f}</style>
