<script setup lang="ts">
defineProps<{ src: string; title?: string }>()
const emit = defineEmits<{ close: [] }>()
</script>

<template>
  <section class="pdf-viewer" aria-label="PDF-Vorschau">
    <header><strong>{{ title || 'PDF-Vorschau' }}</strong><button type="button" @click="emit('close')">Schließen</button></header>
    <iframe :src="src" :title="title || 'PDF-Vorschau'" />
  </section>
</template>

<style scoped lang="scss">
.pdf-viewer{position:fixed;inset:24px;z-index:50;background:#fff;border:1px solid #dfe7e8;border-radius:12px;box-shadow:0 20px 70px #153b421f;display:flex;flex-direction:column;overflow:hidden}.pdf-viewer header{display:flex;align-items:center;justify-content:space-between;padding:13px 16px;border-bottom:1px solid #e8edef;color:#52616a;font-size:12px}.pdf-viewer button{border:0;background:#edf1f2;color:#52616a;border-radius:6px;padding:8px 11px;font:inherit;font-size:10px;font-weight:800;cursor:pointer}.pdf-viewer iframe{border:0;flex:1;width:100%;min-height:0}@media(max-width:600px){.pdf-viewer{inset:8px}}
</style>
