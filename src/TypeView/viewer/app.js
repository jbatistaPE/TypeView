/* TypeView interactive viewer.
 * Derived from the EFViz viewer (MIT, https://github.com/thedigitaljedi86/EFViz):
 * layout, pan/zoom, drag, search, details panel, themes and export come from there. */
(() => {
  'use strict';

  const DATA = JSON.parse(document.getElementById('typeview-data').textContent);
  const SVG_NS = 'http://www.w3.org/2000/svg';

  const $ = (id) => document.getElementById(id);
  const svg = $('diagram');
  const viewport = $('viewport');
  const host = $('canvasHost');

  /* ---------------- state ---------------- */

  const store = {
    get(key, fallback) {
      try {
        const v = localStorage.getItem('typeview:' + key);
        return v === null ? fallback : JSON.parse(v);
      } catch {
        return fallback;
      }
    },
    set(key, value) {
      try {
        localStorage.setItem('typeview:' + key, JSON.stringify(value));
      } catch { /* private mode */ }
    },
  };

  const TYPES = new Map(DATA.types.map((t) => [t.id, t]));
  const PROJECTS = [...new Set(DATA.types.filter((t) => !t.isExternal).map((t) => t.project))].sort();
  const NAMESPACES = [...new Set(DATA.types.filter((t) => !t.isExternal).map((t) => t.namespace))].sort();

  const state = {
    selected: null,
    search: '',
    searchHits: [],
    searchCursor: -1,
    showExternal: store.get('showExternal', false),
    hiddenProjects: new Set(),
    hiddenNamespaces: new Set(),
    view: { x: 0, y: 0, k: 1 },
    layout: new Map(),
    displayed: null,
  };

  const prefersDark = window.matchMedia && window.matchMedia('(prefers-color-scheme: dark)').matches;
  document.documentElement.dataset.mode = store.get('mode', prefersDark ? 'dark' : 'light');
  document.documentElement.dataset.accent = store.get('accent', 'indigo');

  /* ---------------- text measurement ---------------- */

  const measureCanvas = document.createElement('canvas').getContext('2d');
  function textWidth(text, font) {
    measureCanvas.font = font;
    return measureCanvas.measureText(text).width;
  }
  const FONT_TITLE = '650 13.5px -apple-system, "Segoe UI", Roboto, sans-serif';
  const FONT_ROW = '12px -apple-system, "Segoe UI", Roboto, sans-serif';
  const FONT_TYPE = '11px "SF Mono", Consolas, Menlo, monospace';

  /* ---------------- layout ---------------- */

  const HEADER_H = 42;
  const ROW_H = 22;
  const PAD_X = 12;
  const MAX_ROWS = 16;
  const COL_GAP_X = 150;
  const NODE_GAP_Y = 42;

  function subtitle(t) {
    if (t.isExternal) return 'external';
    return t.bases.length ? ': ' + t.bases.join(', ') : t.namespace;
  }

  function nodeHeight(t) {
    if (t.isExternal) return HEADER_H;
    const rows = Math.min(t.members.length, MAX_ROWS);
    const extra = t.members.length > MAX_ROWS ? 1 : 0;
    return HEADER_H + (rows + extra) * ROW_H + 8;
  }

  function nodeSize(t) {
    let w = textWidth(t.name, FONT_TITLE) + 110;
    w = Math.max(w, textWidth(subtitle(t), '10.5px sans-serif') + 30);
    for (const m of t.members.slice(0, MAX_ROWS)) {
      w = Math.max(w, 30 + textWidth(m.name, FONT_ROW) + 26 + textWidth(m.type, FONT_TYPE) + PAD_X);
    }
    return { w: Math.min(Math.max(Math.ceil(w), t.isExternal ? 120 : 200), 420), h: nodeHeight(t) };
  }

  /* Layered layout from EFViz: link targets sit left of the types that use them. */
  function computeLayout(types, links) {
    const nodes = new Map();
    for (const t of types) {
      const { w, h } = nodeSize(t);
      nodes.set(t.id, { type: t, w, h, x: 0, y: 0 });
    }

    const layerOf = new Map();
    for (const id of nodes.keys()) layerOf.set(id, 0);
    const structural = links.filter((l) => l.from !== l.to && nodes.has(l.from) && nodes.has(l.to));
    for (let pass = 0; pass < 12; pass++) {
      let changed = false;
      for (const l of structural) {
        const want = layerOf.get(l.to) + 1;
        if (layerOf.get(l.from) < want && want < 24) {
          layerOf.set(l.from, want);
          changed = true;
        }
      }
      if (!changed) break;
    }

    const layers = [];
    for (const [id, layer] of layerOf) (layers[layer] ??= []).push(id);
    const compact = layers.filter((l) => l && l.length);

    const neighbors = new Map();
    for (const l of structural) {
      (neighbors.get(l.from) ?? neighbors.set(l.from, []).get(l.from)).push(l.to);
      (neighbors.get(l.to) ?? neighbors.set(l.to, []).get(l.to)).push(l.from);
    }
    const orderIndex = new Map();
    compact.forEach((layer) => layer.sort().forEach((n, i) => orderIndex.set(n, i)));
    function bary(id) {
      const ns = neighbors.get(id);
      if (!ns || !ns.length) return orderIndex.get(id) ?? 0;
      return ns.reduce((s, n) => s + (orderIndex.get(n) ?? 0), 0) / ns.length;
    }
    for (let sweep = 0; sweep < 4; sweep++) {
      for (const layer of compact) {
        layer.sort((a, b) => bary(a) - bary(b) || a.localeCompare(b));
        layer.forEach((n, i) => orderIndex.set(n, i));
      }
    }

    let x = 0;
    const layerHeights = compact.map((layer) => layer.reduce((s, n) => s + nodes.get(n).h + NODE_GAP_Y, -NODE_GAP_Y));
    const maxH = Math.max(...layerHeights, 0);
    compact.forEach((layer, li) => {
      const colW = Math.max(...layer.map((n) => nodes.get(n).w));
      let y = (maxH - layerHeights[li]) / 2;
      for (const id of layer) {
        const node = nodes.get(id);
        node.x = x + (colW - node.w) / 2;
        node.y = y;
        y += node.h + NODE_GAP_Y;
      }
      x += colW + COL_GAP_X;
    });

    const saved = store.get('pos:' + DATA.root, {});
    for (const [id, node] of nodes) {
      const p = saved[id];
      if (p && Number.isFinite(p.x) && Number.isFinite(p.y)) {
        node.x = p.x;
        node.y = p.y;
      }
    }
    return nodes;
  }

  function savePositions() {
    const saved = {};
    for (const [id, node] of state.layout) saved[id] = { x: Math.round(node.x), y: Math.round(node.y) };
    store.set('pos:' + DATA.root, saved);
  }

  /* ---------------- svg helpers ---------------- */

  function el(name, attrs, parent) {
    const node = document.createElementNS(SVG_NS, name);
    for (const [k, v] of Object.entries(attrs ?? {})) {
      if (v !== null && v !== undefined) node.setAttribute(k, v);
    }
    if (parent) parent.appendChild(node);
    return node;
  }

  function text(parent, x, y, content, cls, anchor) {
    const t = el('text', { x, y, class: cls, 'text-anchor': anchor ?? 'start' }, parent);
    t.textContent = content;
    return t;
  }

  /* ---------------- rendering: nodes ---------------- */

  const KIND_CHIP = { class: 'CLASS', record: 'RECORD', 'record struct': 'RECORD STRUCT', struct: 'STRUCT', interface: 'INTERFACE', enum: 'ENUM' };

  function renderNode(t, node) {
    const g = el('g', { class: 'node', 'data-entity': t.id, transform: `translate(${node.x},${node.y})` });
    if (t.isExternal) g.classList.add('external');
    if (state.selected === t.id) g.classList.add('selected');

    el('rect', { class: 'node-box', width: node.w, height: node.h, rx: 10 }, g);
    if (!t.isExternal) {
      el('path', {
        class: 'node-header',
        d: `M1 10 a9 9 0 0 1 9-9 h${node.w - 20} a9 9 0 0 1 9 9 v${HEADER_H - 11} h-${node.w - 2} Z`,
      }, g);
      el('rect', { class: 'header-accent', x: 0, y: 12, width: 3.5, height: HEADER_H - 22, rx: 1.75 }, g);
    }
    text(g, PAD_X, 18.5, t.name, 'node-title');
    text(g, PAD_X, 33, subtitle(t), 'node-subtitle');
    if (KIND_CHIP[t.kind]) text(g, node.w - 9, 17, KIND_CHIP[t.kind], 'chip-join', 'end');
    if (t.isExternal) return g;

    el('line', { class: 'row-sep', x1: 0, y1: HEADER_H, x2: node.w, y2: HEADER_H }, g);
    t.members.slice(0, MAX_ROWS).forEach((m, i) => {
      const cy = HEADER_H + i * ROW_H + ROW_H / 2;
      el('circle', { class: 'col-icon', cx: PAD_X + 2.5, cy, r: 1.8 }, g);
      text(g, PAD_X + 14, cy + 4, m.name, 'col-name');
      text(g, node.w - PAD_X + 2, cy + 4, m.type, 'col-type', 'end');
    });
    if (t.members.length > MAX_ROWS) {
      const y = HEADER_H + MAX_ROWS * ROW_H;
      text(g, PAD_X + 14, y + ROW_H / 2 + 4, `+ ${t.members.length - MAX_ROWS} more…`, 'more-rows');
    }
    return g;
  }

  /* ---------------- rendering: edges ---------------- */

  function memberY(node, memberName) {
    const idx = memberName ? node.type.members.findIndex((m) => m.name === memberName) : -1;
    if (idx === -1 || idx >= MAX_ROWS) return node.y + HEADER_H / 2;
    return node.y + HEADER_H + idx * ROW_H + ROW_H / 2;
  }

  function edgePath(link, index, siblings) {
    const from = state.layout.get(link.from);
    const to = state.layout.get(link.to);
    if (!from || !to) return null;

    if (link.from === link.to) {
      const y1 = memberY(from, link.member);
      const y2 = from.y + HEADER_H / 2 + 6;
      const x = from.x + from.w;
      const ext = 46 + index * 14;
      return {
        d: `M ${x} ${y1} C ${x + ext} ${y1}, ${x + ext} ${y2}, ${x} ${y2}`,
        from: { x, y: y1, dir: 1 },
        to: { x, y: y2, dir: 1 },
        mid: { x: x + ext * 0.78, y: (y1 + y2) / 2 },
      };
    }

    const toRight = to.x + to.w / 2 >= from.x + from.w / 2;
    const x1 = toRight ? from.x + from.w : from.x;
    const x2 = toRight ? to.x : to.x + to.w;
    const spread = (index - (siblings - 1) / 2) * 16;
    const y1 = memberY(from, link.member) + spread * 0.3;
    const y2 = to.y + HEADER_H / 2 + spread;
    const bend = Math.max(46, Math.min(Math.abs(x2 - x1) / 2, 170));
    const c1x = x1 + (toRight ? bend : -bend);
    const c2x = x2 + (toRight ? -bend : bend);
    return {
      d: `M ${x1} ${y1} C ${c1x} ${y1}, ${c2x} ${y2}, ${x2} ${y2}`,
      from: { x: x1, y: y1, dir: toRight ? 1 : -1 },
      to: { x: x2, y: y2, dir: toRight ? -1 : 1 },
      mid: bezierPoint(x1, y1, c1x, y1, c2x, y2, x2, y2, 0.5),
    };
  }

  function bezierPoint(x1, y1, cx1, cy1, cx2, cy2, x2, y2, t) {
    const mt = 1 - t;
    return {
      x: mt * mt * mt * x1 + 3 * mt * mt * t * cx1 + 3 * mt * t * t * cx2 + t * t * t * x2,
      y: mt * mt * mt * y1 + 3 * mt * mt * t * cy1 + 3 * mt * t * t * cy2 + t * t * t * y2,
    };
  }

  function drawEnd(g, pt, kind) {
    const { x, y, dir: d } = pt;
    switch (kind) {
      case 'many':
        el('path', { class: 'edge-end', d: `M ${x + 9 * d} ${y} L ${x} ${y - 5.5} M ${x + 9 * d} ${y} L ${x} ${y + 5.5} M ${x + 9 * d} ${y} L ${x} ${y}` }, g);
        break;
      case 'one':
        el('path', { class: 'edge-end', d: `M ${x + 6 * d} ${y - 5.5} L ${x + 6 * d} ${y + 5.5}` }, g);
        break;
      case 'triangle':
        el('path', { class: 'edge-end hollow', d: `M ${x} ${y} L ${x + 11 * d} ${y - 6.5} L ${x + 11 * d} ${y + 6.5} Z` }, g);
        break;
      case 'diamond':
        el('path', { class: 'edge-end filled', d: `M ${x} ${y} L ${x + 7 * d} ${y - 4.5} L ${x + 14 * d} ${y} L ${x + 7 * d} ${y + 4.5} Z` }, g);
        break;
    }
  }

  const LINK_CLASS = { implements: 'implements', typedId: 'typed-id' };
  const LINK_TEXT = { inherits: 'inherits', implements: 'implements', composition: 'has', collection: 'has many', typedId: 'refers by id to' };

  function renderEdge(link, index, siblings, edgeId) {
    const geo = edgePath(link, index, siblings);
    if (!geo) return null;
    const g = el('g', { class: 'edge', 'data-edge': edgeId });
    if (LINK_CLASS[link.kind]) g.classList.add(LINK_CLASS[link.kind]);

    el('path', { class: 'edge-line', d: geo.d }, g);
    el('path', { class: 'edge-hit', d: geo.d }, g);

    switch (link.kind) {
      case 'inherits':
      case 'implements':
        drawEnd(g, geo.to, 'triangle');
        break;
      case 'composition':
        drawEnd(g, geo.from, 'diamond');
        drawEnd(g, geo.to, 'one');
        break;
      case 'collection':
        drawEnd(g, geo.from, 'diamond');
        drawEnd(g, geo.to, 'many');
        break;
      case 'typedId':
        drawEnd(g, geo.to, 'one');
        break;
    }

    text(g, geo.mid.x, geo.mid.y - 6, link.member ?? link.kind, 'edge-label', 'middle');
    el('title', {}, g).textContent = describe(link);
    return g;
  }

  function describe(link) {
    const member = link.member ? ` (${link.member})` : '';
    return `${nameOf(link.from)} ${LINK_TEXT[link.kind] ?? link.kind} ${nameOf(link.to)}${member}`;
  }

  function nameOf(id) {
    return TYPES.get(id)?.name ?? id;
  }

  /* ---------------- visibility (filters) ---------------- */

  function visibleModel() {
    const declaredVisible = (t) => !t.isExternal && !state.hiddenProjects.has(t.project) && !state.hiddenNamespaces.has(t.namespace);
    const shown = new Set(DATA.types.filter(declaredVisible).map((t) => t.id));
    if (state.showExternal) {
      for (const l of DATA.links) if (shown.has(l.from) && TYPES.get(l.to)?.isExternal) shown.add(l.to);
    }
    return {
      types: DATA.types.filter((t) => shown.has(t.id)),
      links: DATA.links.filter((l) => shown.has(l.from) && shown.has(l.to)),
    };
  }

  /* ---------------- main render ---------------- */

  function render(relayout) {
    const dm = visibleModel();
    state.displayed = dm;
    if (relayout || !state.layout.size) {
      // Lay out every type once, so filtering never reshuffles the boxes.
      state.layout = computeLayout(DATA.types, DATA.links);
    }

    viewport.innerHTML = '';
    el('g', { class: 'edges' }, viewport);
    const nodeLayer = el('g', { class: 'nodes' }, viewport);
    for (const t of dm.types) {
      const node = state.layout.get(t.id);
      if (node) nodeLayer.appendChild(renderNode(t, node));
    }
    redrawEdges();

    applySearchDim();
    applyViewTransform();
    renderStats(dm);
    if (state.selected) openDetails(state.selected, true);
  }

  function redrawEdges() {
    const dm = state.displayed;
    const edgeLayer = viewport.querySelector('.edges');
    if (!edgeLayer || !dm) return;
    edgeLayer.innerHTML = '';
    const pairKey = (l) => [l.from, l.to].sort().join('→');
    const pairCount = new Map();
    for (const l of dm.links) pairCount.set(pairKey(l), (pairCount.get(pairKey(l)) ?? 0) + 1);
    const pairIndex = new Map();
    dm.links.forEach((l, i) => {
      const key = pairKey(l);
      const idx = pairIndex.get(key) ?? 0;
      pairIndex.set(key, idx + 1);
      const g = renderEdge(l, idx, pairCount.get(key), i);
      if (g) edgeLayer.appendChild(g);
    });
    applyFocus();
  }

  function renderStats(dm) {
    const declared = dm.types.filter((t) => !t.isExternal);
    const members = declared.reduce((s, t) => s + t.members.length, 0);
    $('stats').innerHTML =
      `<span><b>${declared.length}</b> types</span>` +
      `<span><b>${dm.links.length}</b> links</span>` +
      `<span><b>${members}</b> members</span>`;
    $('subTitle').textContent = PROJECTS.length === 1 ? PROJECTS[0] : `${PROJECTS.length} projects`;
  }

  /* ---------------- focus: a selected box shows only its own links ---------------- */

  function applyFocus() {
    const dm = state.displayed;
    if (!dm) return;
    const sel = state.selected;
    const near = new Set(sel ? [sel] : []);
    if (sel) {
      for (const l of dm.links) {
        if (l.from === sel || l.to === sel) {
          near.add(l.from);
          near.add(l.to);
        }
      }
    }
    viewport.querySelectorAll('.node').forEach((n) => n.classList.toggle('faded', !!sel && !near.has(n.dataset.entity)));
    viewport.querySelectorAll('.edge').forEach((e) => {
      const l = dm.links[Number(e.dataset.edge)];
      const mine = !!sel && !!l && (l.from === sel || l.to === sel);
      e.classList.toggle('faded', !!sel && !mine);
      e.classList.toggle('highlight', mine);
    });
  }

  /* ---------------- details panel ---------------- */

  function openDetails(id, keepIfMissing) {
    const t = state.displayed.types.find((x) => x.id === id);
    if (!t) {
      if (!keepIfMissing) closeDetails();
      return;
    }
    state.selected = id;
    viewport.querySelectorAll('.node').forEach((n) => n.classList.toggle('selected', n.dataset.entity === id));
    applyFocus();

    $('dTitle').innerHTML = esc(t.name) + `<span class="pill">${esc(KIND_CHIP[t.kind] ?? t.kind.toUpperCase())}</span>`;
    $('dSub').textContent = t.isExternal ? 'Not declared in the scanned code' : t.id;

    const body = $('dBody');
    body.innerHTML = '';

    if (!t.isExternal) {
      const kv = [['Project', t.project], ['Namespace', t.namespace || '(global)']];
      if (t.bases.length) kv.push(['Bases', t.bases.join(', ')]);
      if (t.file) kv.push(['File', t.file]);
      section(body, 'Overview', `<dl class="d-kv">${kv.map(([k, v]) => `<dt>${esc(k)}</dt><dd>${esc(v)}</dd>`).join('')}</dl>`);

      const rows = t.members
        .map((m) => `<tr><td class="c-name">${esc(m.name)}</td><td class="c-type">${esc(m.type)}</td><td class="c-flags">${m.isCollection ? '<span class="pill">MANY</span>' : ''}${m.isNullable ? '<span class="pill">NULL</span>' : ''}</td></tr>`)
        .join('');
      section(body, `${t.kind === 'enum' ? 'Values' : 'Members'} (${t.members.length})`, `<table class="d-table">${rows}</table>`);
    }

    const links = state.displayed.links.filter((l) => l.from === id || l.to === id);
    if (links.length) {
      const out = '<svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round"><path d="M5 12h13M13 6l6 6-6 6"/></svg>';
      const inc = '<svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round"><path d="M19 12H6M11 6l-6 6 6 6"/></svg>';
      const html = links
        .map((l) => {
          const outgoing = l.from === id;
          const other = outgoing ? l.to : l.from;
          return `<div class="rel-item" data-target="${esc(other)}">${outgoing ? out : inc}<div><div class="rel-what">${esc(nameOf(other))}</div><div class="rel-meta">${esc(describe(l))}</div></div></div>`;
        })
        .join('');
      section(body, `Links (${links.length})`, html);
    }

    body.querySelectorAll('.rel-item').forEach((elm) => elm.addEventListener('click', () => focusType(elm.dataset.target)));
    $('details').classList.add('open');
  }

  function section(parent, title, innerHTML) {
    const div = document.createElement('div');
    div.className = 'd-section';
    div.innerHTML = `<h4>${esc(title)}</h4>${innerHTML}`;
    parent.appendChild(div);
  }

  function closeDetails() {
    state.selected = null;
    $('details').classList.remove('open');
    viewport.querySelectorAll('.node.selected').forEach((n) => n.classList.remove('selected'));
    applyFocus();
  }

  function focusType(id) {
    const node = state.layout.get(id);
    if (!node) return;
    openDetails(id);
    panTo(node.x + node.w / 2, node.y + node.h / 2);
  }

  /* ---------------- pan & zoom ---------------- */

  function applyViewTransform() {
    const { x, y, k } = state.view;
    viewport.setAttribute('transform', `translate(${x},${y}) scale(${k})`);
    $('zoomPct').textContent = Math.round(k * 100) + '%';
  }

  function zoomAt(clientX, clientY, factor) {
    const rect = svg.getBoundingClientRect();
    const px = clientX - rect.left;
    const py = clientY - rect.top;
    const k = Math.min(2.6, Math.max(0.08, state.view.k * factor));
    const scale = k / state.view.k;
    state.view.x = px - (px - state.view.x) * scale;
    state.view.y = py - (py - state.view.y) * scale;
    state.view.k = k;
    applyViewTransform();
  }

  function contentBBox() {
    let minX = Infinity, minY = Infinity, maxX = -Infinity, maxY = -Infinity;
    for (const t of state.displayed?.types ?? []) {
      const node = state.layout.get(t.id);
      if (!node) continue;
      minX = Math.min(minX, node.x);
      minY = Math.min(minY, node.y);
      maxX = Math.max(maxX, node.x + node.w);
      maxY = Math.max(maxY, node.y + node.h);
    }
    if (!Number.isFinite(minX)) return { x: 0, y: 0, w: 100, h: 100 };
    return { x: minX, y: minY, w: maxX - minX, h: maxY - minY };
  }

  function fitToView() {
    const box = contentBBox();
    const rect = svg.getBoundingClientRect();
    const pad = 60;
    const k = Math.min(2, Math.max(0.08, Math.min((rect.width - pad) / box.w, (rect.height - pad) / box.h)));
    state.view.k = k;
    state.view.x = (rect.width - box.w * k) / 2 - box.x * k;
    state.view.y = (rect.height - box.h * k) / 2 - box.y * k;
    applyViewTransform();
  }

  function panTo(cx, cy) {
    const rect = svg.getBoundingClientRect();
    state.view.x = rect.width / 2 - cx * state.view.k;
    state.view.y = rect.height / 2 - cy * state.view.k;
    applyViewTransform();
  }

  /* ---------------- interactions ---------------- */

  let drag = null;

  host.addEventListener('pointerdown', (ev) => {
    const nodeEl = ev.target.closest('.node');
    if (nodeEl) {
      const id = nodeEl.dataset.entity;
      const node = state.layout.get(id);
      drag = { kind: 'node', id, node, startX: ev.clientX, startY: ev.clientY, origX: node.x, origY: node.y, moved: false, el: nodeEl };
    } else if (!ev.target.closest('.edge')) {
      drag = { kind: 'pan', startX: ev.clientX, startY: ev.clientY, origX: state.view.x, origY: state.view.y, moved: false };
      host.classList.add('panning');
    }
    if (drag) host.setPointerCapture(ev.pointerId);
  });

  host.addEventListener('pointermove', (ev) => {
    if (!drag) return;
    const dx = ev.clientX - drag.startX;
    const dy = ev.clientY - drag.startY;
    if (Math.abs(dx) + Math.abs(dy) > 3) drag.moved = true;
    if (drag.kind === 'pan') {
      state.view.x = drag.origX + dx;
      state.view.y = drag.origY + dy;
      applyViewTransform();
    } else if (drag.kind === 'node' && drag.moved) {
      drag.node.x = drag.origX + dx / state.view.k;
      drag.node.y = drag.origY + dy / state.view.k;
      drag.el.setAttribute('transform', `translate(${drag.node.x},${drag.node.y})`);
      redrawEdges();
    }
  });

  host.addEventListener('pointerup', () => {
    if (!drag) return;
    host.classList.remove('panning');
    if (drag.kind === 'node') {
      if (!drag.moved) {
        if (state.selected === drag.id) closeDetails();
        else openDetails(drag.id);
      } else {
        savePositions();
      }
    } else if (drag.kind === 'pan' && !drag.moved) {
      closeDetails();
    }
    drag = null;
  });

  host.addEventListener('wheel', (ev) => {
    ev.preventDefault();
    const factor = Math.exp(-ev.deltaY * (ev.deltaMode === 1 ? 0.05 : 0.0015));
    zoomAt(ev.clientX, ev.clientY, factor);
  }, { passive: false });

  host.addEventListener('dblclick', (ev) => {
    if (!ev.target.closest('.node')) fitToView();
  });

  /* ---------------- search ---------------- */

  $('search').addEventListener('input', (ev) => {
    state.search = ev.target.value.trim().toLowerCase();
    state.searchCursor = -1;
    applySearchDim();
  });

  $('search').addEventListener('keydown', (ev) => {
    if (ev.key === 'Enter' && state.searchHits.length) {
      state.searchCursor = (state.searchCursor + 1) % state.searchHits.length;
      focusType(state.searchHits[state.searchCursor]);
    }
    if (ev.key === 'Escape') {
      ev.target.value = '';
      state.search = '';
      applySearchDim();
      ev.target.blur();
    }
    ev.stopPropagation();
  });

  function applySearchDim() {
    const q = state.search;
    state.searchHits = [];
    const dm = state.displayed;
    if (!dm) return;
    for (const t of dm.types) {
      const hit =
        !q ||
        t.name.toLowerCase().includes(q) ||
        t.members.some((m) => m.name.toLowerCase().includes(q) || m.type.toLowerCase().includes(q));
      if (q && hit) state.searchHits.push(t.id);
      const nodeEl = viewport.querySelector(`.node[data-entity="${CSS.escape(t.id)}"]`);
      if (nodeEl) nodeEl.classList.toggle('dimmed', !!q && !hit);
    }
    viewport.querySelectorAll('.edge').forEach((edgeEl) => {
      const l = dm.links[Number(edgeEl.dataset.edge)];
      edgeEl.classList.toggle('dimmed', !!q && !!l && !(state.searchHits.includes(l.from) && state.searchHits.includes(l.to)));
    });
    $('searchCount').textContent = q ? `${state.searchHits.length}` : '';
  }

  /* ---------------- filters ---------------- */

  function buildFilter(menuId, btnId, values, hidden, label) {
    const menu = $(menuId);
    const rerender = () => {
      $(btnId).classList.toggle('active', hidden.size > 0);
      if (state.selected && !visibleModel().types.some((t) => t.id === state.selected)) closeDetails();
      render(false);
    };
    menu.innerHTML =
      `<div class="menu-head">${esc(label)}</div>` +
      '<div class="filter-actions"><button data-all="1">All</button><button data-all="0">None</button></div>' +
      values.map((v) => `<label><input type="checkbox" value="${esc(v)}" checked> ${esc(v || '(global)')}</label>`).join('');
    menu.addEventListener('click', (ev) => ev.stopPropagation());
    menu.addEventListener('change', (ev) => {
      if (ev.target.checked) hidden.delete(ev.target.value);
      else hidden.add(ev.target.value);
      rerender();
    });
    menu.querySelectorAll('[data-all]').forEach((b) => b.addEventListener('click', () => {
      const all = b.dataset.all === '1';
      menu.querySelectorAll('input').forEach((i) => {
        i.checked = all;
        if (all) hidden.delete(i.value);
        else hidden.add(i.value);
      });
      rerender();
    }));
    $(btnId).addEventListener('click', (ev) => {
      ev.stopPropagation();
      const open = menu.hidden;
      closeMenus();
      menu.hidden = !open;
      $(btnId).setAttribute('aria-expanded', String(open));
    });
  }

  function closeMenus() {
    document.querySelectorAll('.menu').forEach((m) => (m.hidden = true));
    document.querySelectorAll('[aria-haspopup]').forEach((b) => b.setAttribute('aria-expanded', 'false'));
    $('exportBtn').classList.remove('active');
  }

  $('toggleExternal').addEventListener('click', () => {
    state.showExternal = !state.showExternal;
    store.set('showExternal', state.showExternal);
    $('toggleExternal').classList.toggle('active', state.showExternal);
    render(false);
    toast(state.showExternal ? 'External types shown' : 'External types hidden');
  });

  /* ---------------- toolbar ---------------- */

  $('modeToggle').addEventListener('click', () => {
    const mode = document.documentElement.dataset.mode === 'dark' ? 'light' : 'dark';
    document.documentElement.dataset.mode = mode;
    store.set('mode', mode);
    syncModeIcon();
  });
  function syncModeIcon() {
    const dark = document.documentElement.dataset.mode === 'dark';
    $('iconMoon').style.display = dark ? 'none' : '';
    $('iconSun').style.display = dark ? '' : 'none';
  }

  document.querySelectorAll('.accent-swatch').forEach((sw) => {
    sw.addEventListener('click', () => {
      document.documentElement.dataset.accent = sw.dataset.accent;
      store.set('accent', sw.dataset.accent);
      syncAccentSwatches();
    });
  });
  function syncAccentSwatches() {
    document.querySelectorAll('.accent-swatch').forEach((sw) => {
      sw.classList.toggle('active', sw.dataset.accent === document.documentElement.dataset.accent);
    });
  }

  $('toggleLegend').addEventListener('click', () => $('legend').classList.toggle('hidden'));
  $('detailsClose').addEventListener('click', closeDetails);

  $('zoomIn').addEventListener('click', () => {
    const rect = svg.getBoundingClientRect();
    zoomAt(rect.left + rect.width / 2, rect.top + rect.height / 2, 1.25);
  });
  $('zoomOut').addEventListener('click', () => {
    const rect = svg.getBoundingClientRect();
    zoomAt(rect.left + rect.width / 2, rect.top + rect.height / 2, 0.8);
  });
  $('zoomFit').addEventListener('click', fitToView);
  $('zoomReset').addEventListener('click', () => {
    store.set('pos:' + DATA.root, {});
    render(true);
    fitToView();
    toast('Layout reset');
  });

  document.addEventListener('keydown', (ev) => {
    if (ev.target.tagName === 'INPUT' || ev.target.tagName === 'SELECT') return;
    switch (ev.key) {
      case '+': case '=': $('zoomIn').click(); break;
      case '-': $('zoomOut').click(); break;
      case 'f': case 'F': fitToView(); break;
      case 'r': case 'R': $('zoomReset').click(); break;
      case 'Escape': closeMenus(); closeDetails(); break;
      case '/':
        ev.preventDefault();
        $('search').focus();
        break;
    }
  });

  /* ---------------- export (from EFViz) ---------------- */

  const exportMenu = $('exportMenu');
  $('exportBtn').addEventListener('click', (ev) => {
    ev.stopPropagation();
    const open = exportMenu.hidden;
    closeMenus();
    exportMenu.hidden = !open;
    $('exportBtn').setAttribute('aria-expanded', String(open));
    $('exportBtn').classList.toggle('active', open);
  });
  $('exportSvg').addEventListener('click', () => { closeMenus(); downloadSvg(); });
  $('exportPng').addEventListener('click', () => { closeMenus(); downloadPng(); });
  document.addEventListener('click', (ev) => {
    if (!ev.target.closest('.menu-wrap')) closeMenus();
  });

  function buildExportSvg() {
    const box = contentBBox();
    const pad = 40;
    const clone = viewport.cloneNode(true);
    clone.removeAttribute('transform');
    const out = document.createElementNS(SVG_NS, 'svg');
    out.setAttribute('xmlns', SVG_NS);
    out.setAttribute('viewBox', `${box.x - pad} ${box.y - pad} ${box.w + pad * 2} ${box.h + pad * 2}`);
    out.setAttribute('width', box.w + pad * 2);
    out.setAttribute('height', box.h + pad * 2);
    out.dataset.mode = document.documentElement.dataset.mode;
    out.dataset.accent = document.documentElement.dataset.accent;
    const style = document.createElementNS(SVG_NS, 'style');
    style.textContent = document.querySelector('style').textContent;
    out.appendChild(style);
    const bg = document.createElementNS(SVG_NS, 'rect');
    bg.setAttribute('x', box.x - pad);
    bg.setAttribute('y', box.y - pad);
    bg.setAttribute('width', box.w + pad * 2);
    bg.setAttribute('height', box.h + pad * 2);
    bg.setAttribute('fill', getComputedStyle(document.documentElement).getPropertyValue('--bg').trim());
    out.appendChild(bg);
    out.appendChild(clone);
    return { out, w: box.w + pad * 2, h: box.h + pad * 2 };
  }

  function downloadSvg() {
    const { out } = buildExportSvg();
    const blob = new Blob([new XMLSerializer().serializeToString(out)], { type: 'image/svg+xml' });
    triggerDownload(URL.createObjectURL(blob), 'typeview.svg');
    toast('SVG exported');
  }

  function downloadPng() {
    const { out, w, h } = buildExportSvg();
    const url = URL.createObjectURL(new Blob([new XMLSerializer().serializeToString(out)], { type: 'image/svg+xml' }));
    const img = new Image();
    img.onload = () => {
      const canvas = document.createElement('canvas');
      canvas.width = w * 2;
      canvas.height = h * 2;
      canvas.getContext('2d').drawImage(img, 0, 0, canvas.width, canvas.height);
      URL.revokeObjectURL(url);
      canvas.toBlob((blob) => {
        triggerDownload(URL.createObjectURL(blob), 'typeview.png');
        toast('PNG exported');
      });
    };
    img.src = url;
  }

  function triggerDownload(url, filename) {
    const a = document.createElement('a');
    a.href = url;
    a.download = filename;
    document.body.appendChild(a);
    a.click();
    a.remove();
    setTimeout(() => URL.revokeObjectURL(url), 5000);
  }

  /* ---------------- misc ---------------- */

  let toastTimer = null;
  function toast(message) {
    const t = $('toast');
    t.textContent = message;
    t.classList.add('show');
    clearTimeout(toastTimer);
    toastTimer = setTimeout(() => t.classList.remove('show'), 2200);
  }

  function esc(s) {
    return String(s).replace(/[&<>"]/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c]));
  }

  /* ---------------- boot ---------------- */

  buildFilter('projectMenu', 'projectBtn', PROJECTS, state.hiddenProjects, 'Projects');
  buildFilter('namespaceMenu', 'namespaceBtn', NAMESPACES, state.hiddenNamespaces, 'Namespaces');
  $('toggleExternal').classList.toggle('active', state.showExternal);
  syncModeIcon();
  syncAccentSwatches();
  render(true);
  fitToView();
  if (DATA.warnings?.length) console.warn('TypeView warnings:', DATA.warnings);
})();
