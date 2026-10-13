<script setup lang="ts">
const route = useRoute()
const navigation = [
  { label: 'Übersicht', icon: '⌂', active: true }, { label: 'Werkstattplanung', icon: '▦' },
  { label: 'Arbeitsaufträge', icon: '◫' }, { label: 'Kunden & Fahrzeuge', icon: '◎' },
  { label: 'Mitarbeitende', icon: '♙' }, { label: 'Lager', icon: '▤' }, { label: 'Rechnungen', icon: '€' },
]
</script>

<template>
  <NuxtPage v-if="route.path === '/login'" />
  <div v-else class="app-shell">
    <aside class="sidebar">
      <div class="brand"><span class="brand-mark">W</span><span>Werkstatt<span class="brand-muted">OS</span></span></div>
      <div class="tenant-switcher"><span class="tenant-dot" /> Müller &amp; Söhne GmbH <span>⌄</span></div>
      <nav><a v-for="item in navigation" :key="item.label" :class="{ active: item.active }" href="#"><span class="nav-icon">{{ item.icon }}</span>{{ item.label }}</a></nav>
      <div class="sidebar-bottom"><a href="#"><span class="nav-icon">⚙</span>Einstellungen</a><div class="user-chip"><span class="avatar">MS</span><span><strong>Max Schneider</strong><small>Werkstattmanager</small></span><span>•••</span></div></div>
    </aside>
    <main class="main-content">
      <header class="topbar"><div><p class="eyebrow">Montag, 13. Oktober 2026</p><h1>Guten Morgen, Max</h1></div><div class="top-actions"><button class="icon-button">⌕</button><button class="icon-button notification">♢<i /></button><button class="primary-button">＋ Neuer Auftrag</button></div></header>
      <section class="page-body"><div class="status-banner"><span class="status-pulse" /><span><strong>Werkstatt geöffnet</strong><small>Heute 07:30 – 18:00 Uhr · 3 Hebebühnen verfügbar</small></span><button>Werkstattplanung öffnen →</button></div>
        <div class="section-heading"><div><p class="eyebrow">Tagesübersicht</p><h2>Was heute wichtig ist</h2></div><button class="date-button">13. Okt 2026⌄</button></div>
        <div class="metric-grid"><article class="metric-card"><span class="metric-label">Aktive Aufträge</span><strong>12</strong><span class="metric-foot positive">↑ 2 seit gestern <em>↗</em></span><div class="mini-bars"><i v-for="n in 8" :key="n" :style="{ height: `${22 + (n * 9) % 42}px` }" /></div></article><article class="metric-card"><span class="metric-label">Fahrzeuge heute</span><strong>8 <small>/ 14</small></strong><span class="metric-foot">6 Termine offen</span><div class="progress"><i style="width: 57%" /></div></article><article class="metric-card"><span class="metric-label">Offene Freigaben</span><strong>4</strong><span class="metric-foot warning">2 dringend</span><div class="metric-icon warning-icon">!</div></article><article class="metric-card"><span class="metric-label">Team heute</span><strong>7 <small>anwesend</small></strong><span class="metric-foot positive">Alle eingestempelt</span><div class="avatar-stack"><span>MS</span><span>JK</span><span>TL</span><span>+4</span></div></article></div>
        <div class="dashboard-grid"><section class="panel orders-panel"><div class="panel-heading"><div><h3>Aktive Aufträge</h3><span>Zuletzt aktualisiert vor 2 Min.</span></div><a href="#">Alle anzeigen →</a></div><div class="order-row" v-for="order in [{id:'WA-2026-084',vehicle:'VW Golf  VII',customer:'Anna Weber',task:'Inspektion · 90.000 km',status:'In Arbeit',tone:'blue',time:'09:00 – 11:30'},{id:'WA-2026-081',vehicle:'BMW 3er Touring',customer:'Klaus Richter',task:'Bremsen vorne ersetzen',status:'Wartet auf Freigabe',tone:'orange',time:'Heute · 14:00'},{id:'WA-2026-079',vehicle:'Yamaha MT-07',customer:'Svenja Hoffmann',task:'Jahresservice',status:'Qualitätskontrolle',tone:'purple',time:'Heute · 16:30'}]" :key="order.id"><div class="vehicle-avatar" :class="order.tone">◉</div><div class="order-details"><strong>{{ order.vehicle }}</strong><span>{{ order.customer }} · {{ order.task }}</span></div><span class="order-status" :class="order.tone">{{ order.status }}</span><span class="order-time">{{ order.time }}</span><span class="row-menu">•••</span></div></section><section class="panel team-panel"><div class="panel-heading"><div><h3>Team heute</h3><span>7 von 8 Mitarbeitenden</span></div><a href="#">Team öffnen →</a></div><div class="team-row" v-for="person in [{initials:'JK',name:'Jonas Krämer',role:'Mechaniker',state:'An Auftrag WA-2026-084',time:'02:14 h',color:'blue'},{initials:'TL',name:'Tanja Lorenz',role:'Serviceberaterin',state:'Pause',time:'—',color:'orange'},{initials:'FB',name:'Felix Braun',role:'Azubi',state:'An Auftrag WA-2026-079',time:'01:48 h',color:'green'}]" :key="person.name"><span class="avatar" :class="person.color">{{ person.initials }}</span><span class="person"><strong>{{ person.name }}</strong><small>{{ person.role }}</small></span><span class="person-state"><i />{{ person.state }}</span><strong class="person-time">{{ person.time }}</strong></div><button class="panel-footer">Anwesenheit öffnen <span>→</span></button></section></div>
      </section>
    </main>
  </div>
</template>
