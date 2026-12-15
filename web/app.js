// Todo Text web prototype: list, board and text views over one plain text document.
(function () {
  'use strict';

  const T = window.TodoText;
  const P = window.TodoPlanning;
  const STORE_TEXT = 'todotext.text';
  const STORE_PREFS = 'todotext.prefs';
  const SAMPLE = [
    '---',
    'status % testing active',
    'lanes section',
    'view Waiting = [>] | @waiting',
    'view Ops = @@ops -closed',
    '---',
    '# NEXT',
    '[ ] Reply to Marc about the shared settings API ~15m @day=' + P.today(),
    '[ ] Patch SQL01 ~2h << ^backup @@ops @day=' + P.today(),
    '    ticket:: RDMW-1234',
    '[ ] Weekly patch review @every=monday -> ' + P.addDays(P.today(), 1 + ((8 - new Date(Date.now() + 86400000).getDay()) % 7)) + ' @@ops',
    '[>] Lab licence renewal, waiting for the vendor @waiting',
    '[ ] IP list entry type revamp @@entry-types',
    '[-] Rack entry type revamp @@entry-types',
    '[-] Diagram document entry type @@entry-types',
    '[-] IP list @connection https://forum.devolutions.net/topics/51648/custom-entry',
    '    > 2026-12-12 me: waiting for feedback on the forum topic',
    '',
    '[-] RefreshSharedSettings API for DVLS and Hub #marc',
    '[ ] Open VPN if unable to ping (VPNMode.PowerShell)',
    '[X] Local stats for opened sessions',
    '[%] ImportFromChromiumLocal https://forum.devolutions.net/topics/52308',
    '[ ] Restore connection in disconnected or last known state',
    '[ ] Automatically close application at a specific time with checkin and logoff',
    '[ ] Duplicate entry, copy User specific setting and local specific settings',
    '[?] User specific setting as template to reuse it and could be applied to a folder #claude',
    '    [x] Find where user specific settings are stored',
    '    [ ] Draft the template model',
    '    > 2026-12-12 claude: settings live in the user settings vault; model drafted, please review',
    '',
    '# LATER',
    '[ ] Check why the nightly backup failed !! ^backup -> ' + P.addDays(P.today(), 2) + ' @@ops',
    '[ ] Plan the 2027.1 bug bash <- ' + P.addDays(P.today(), 10) + ' ~1d',
    '[!] Upgrade the lab DVLS @@ops',
    '',
    '# Inbox',
    '',
  ].join('\n');

  const state = {
    text: '',
    view: 'list',
    lanes: 'state',
    filter: '',
    hideClosed: false,
    quickSection: '',
    me: 'me',
    mono: true,
    cursor: null,
    fileHandle: null,
    fileName: null,
    diskText: null,
    diskModified: 0,
    writeTimer: 0,
    writing: false,
    pendingDisk: null,
  };
  let doc = null;
  let dragged = null;

  const $ = function (id) { return document.getElementById(id); };
  const main = $('main');

  // ---------- persistence ----------

  function loadPrefs() {
    try {
      const p = JSON.parse(localStorage.getItem(STORE_PREFS) || '{}');
      Object.assign(state, { view: p.view || 'list', lanes: p.lanes || null, hideClosed: !!p.hideClosed, quickSection: p.quickSection || '', me: p.me || 'me', mono: p.mono !== false });
    } catch (e) { /* storage unavailable: defaults */ }
    try { state.text = localStorage.getItem(STORE_TEXT); } catch (e) { state.text = null; }
    if (state.text === null || state.text === undefined) { state.text = SAMPLE; }
  }

  function savePrefs() {
    try {
      localStorage.setItem(STORE_PREFS, JSON.stringify({ view: state.view, lanes: state.lanes, hideClosed: state.hideClosed, quickSection: state.quickSection, me: state.me, mono: state.mono }));
    } catch (e) { /* ignore */ }
  }

  function setText(text, options) {
    state.text = text;
    try { localStorage.setItem(STORE_TEXT, text); } catch (e) { /* ignore */ }
    if (state.fileHandle) { scheduleWrite(); }
    else { showSaveState('Saved in this browser'); }
    if (!options || options.render !== false) { render(); }
  }

  function commit(lines) {
    pushUndo('op');
    setText(T.joinDocument(lines, doc.eol));
  }

  function showSaveState(text) {
    $('saveState').textContent = text;
  }

  // ---------- file access (File System Access API, with fallbacks) ----------

  const canPickFiles = typeof window.showOpenFilePicker === 'function';

  function idb() {
    return new Promise(function (resolve, reject) {
      const req = indexedDB.open('todotext', 1);
      req.onupgradeneeded = function () { req.result.createObjectStore('handles'); };
      req.onsuccess = function () { resolve(req.result); };
      req.onerror = function () { reject(req.error); };
    });
  }

  async function storeHandle(handle) {
    try {
      const db = await idb();
      db.transaction('handles', 'readwrite').objectStore('handles').put(handle, 'current');
    } catch (e) { /* not available */ }
  }

  async function loadHandle() {
    try {
      const db = await idb();
      return await new Promise(function (resolve) {
        const req = db.transaction('handles').objectStore('handles').get('current');
        req.onsuccess = function () { resolve(req.result || null); };
        req.onerror = function () { resolve(null); };
      });
    } catch (e) { return null; }
  }

  async function attachHandle(handle) {
    state.fileHandle = handle;
    state.fileName = handle.name;
    const file = await handle.getFile();
    const text = await file.text();
    state.diskText = text;
    state.diskModified = file.lastModified;
    $('fileName').textContent = handle.name;
    $('btnReconnect').hidden = true;
    showSaveState('Connected to the file');
    setText(text, { render: true });
  }

  async function openFile() {
    if (!canPickFiles) { $('fileInput').click(); return; }
    try {
      const [handle] = await window.showOpenFilePicker({ types: [{ description: 'Task list', accept: { 'text/plain': ['.todo', '.txt', '.md', '.xit'] } }] });
      if (!(await ensurePermission(handle))) { return; }
      await attachHandle(handle);
      await storeHandle(handle);
    } catch (e) { if (e.name !== 'AbortError') { alert('Could not open the file: ' + e.message); } }
  }

  async function saveAs() {
    if (!window.showSaveFilePicker) {
      const blob = new Blob([state.text], { type: 'text/plain' });
      const a = document.createElement('a');
      a.href = URL.createObjectURL(blob);
      a.download = state.fileName || 'tasks.todo';
      a.click();
      return;
    }
    try {
      const handle = await window.showSaveFilePicker({ suggestedName: state.fileName || 'tasks.todo' });
      state.fileHandle = handle;
      state.fileName = handle.name;
      $('fileName').textContent = handle.name;
      await writeNow();
      await storeHandle(handle);
    } catch (e) { if (e.name !== 'AbortError') { alert('Could not save the file: ' + e.message); } }
  }

  async function ensurePermission(handle) {
    const opts = { mode: 'readwrite' };
    if ((await handle.queryPermission(opts)) === 'granted') { return true; }
    return (await handle.requestPermission(opts)) === 'granted';
  }

  function scheduleWrite() {
    showSaveState('Saving…');
    clearTimeout(state.writeTimer);
    state.writeTimer = setTimeout(writeNow, 500);
  }

  async function writeNow() {
    if (!state.fileHandle) { return; }
    state.writing = true;
    try {
      const writable = await state.fileHandle.createWritable();
      await writable.write(state.text);
      await writable.close();
      const file = await state.fileHandle.getFile();
      state.diskText = state.text;
      state.diskModified = file.lastModified;
      showSaveState('Saved to file ' + new Date().toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' }));
    } catch (e) {
      showSaveState('Not saved: ' + e.message);
    } finally {
      state.writing = false;
    }
  }

  // Another machine or editor changed the file: reload it, or ask when both sides changed.
  async function pollDisk() {
    if (!state.fileHandle || state.writing) { return; }
    try {
      const file = await state.fileHandle.getFile();
      if (file.lastModified === state.diskModified) { return; }
      const text = await file.text();
      state.diskModified = file.lastModified;
      if (text === state.diskText) { return; }
      if (state.text === state.diskText) {
        state.diskText = text;
        setText(text, { render: true });
        showSaveState('Reloaded from file');
      } else {
        state.pendingDisk = text;
        $('conflict').hidden = false;
      }
    } catch (e) { /* file moved or permission lost */ }
  }

  // ---------- helpers ----------

  function today() {
    const d = new Date();
    return d.getFullYear() + '-' + String(d.getMonth() + 1).padStart(2, '0') + '-' + String(d.getDate()).padStart(2, '0');
  }

  function el(tag, cls, text) {
    const e = document.createElement(tag);
    if (cls) { e.className = cls; }
    if (text !== undefined && text !== null) { e.textContent = text; }
    return e;
  }

  function preferredDoneChar() {
    // Keep the user's habit: [X] if the document mostly uses it.
    let upper = 0;
    let lower = 0;
    doc.lines.forEach(function (l) { if (/^\s*\[X\]/.test(l)) { upper++; } else if (/^\s*\[x\]/.test(l)) { lower++; } });
    return upper > lower ? 'X' : 'x';
  }

  function canonical(task) {
    return task.status.unknown ? task.char : task.status.char;
  }

  function linkLabel(url) {
    let m = /forum\.devolutions\.net\/topics\/(\d+)(?:\/([^/?#]+))?/i.exec(url);
    if (m) { return { source: 'Forum', label: m[2] ? m[2].replace(/-/g, ' ') : 'topic ' + m[1] }; }
    m = /\/browse\/([A-Z][A-Z0-9]+-\d+)/.exec(url);
    if (m) { return { source: 'Jira', label: m[1] }; }
    m = /github\.com\/([^/]+\/[^/]+)\/(issues|pull)\/(\d+)/i.exec(url);
    if (m) { return { source: 'GitHub', label: m[1].split('/')[1] + ' #' + m[3] }; }
    m = /^rdm:\/\//i.exec(url);
    if (m) { return { source: 'RDM', label: 'entry' }; }
    try {
      const u = new URL(url);
      return { source: null, label: u.hostname.replace(/^www\./, '') + (u.pathname.length > 1 ? '/…' : '') };
    } catch (e) {
      return { source: null, label: url };
    }
  }

  function dueClass(value) {
    if (!/^\d{4}-\d{2}-\d{2}$/.test(value)) { return ''; }
    const now = today();
    if (value < now) { return 'overdue'; }
    const soon = new Date();
    soon.setDate(soon.getDate() + 3);
    const s = soon.getFullYear() + '-' + String(soon.getMonth() + 1).padStart(2, '0') + '-' + String(soon.getDate()).padStart(2, '0');
    return value <= s ? 'soon' : '';
  }

  // Render the task text with each marker turned into a chip, in place.
  function renderText(task) {
    const frag = document.createDocumentFragment();
    const text = task.text;
    let pos = 0;
    function plain(from, to) {
      const span = el('span', 'txt', text.slice(from, to));
      span.dataset.o = String(from);
      frag.appendChild(span);
    }
    task.markers.forEach(function (mk) {
      if (mk.start > pos) { plain(pos, mk.start); }
      const chip = chipFor(mk);
      chip.dataset.e = String(mk.end);
      frag.appendChild(chip);
      pos = mk.end;
    });
    if (pos < text.length) { plain(pos, text.length); }
    if (!text) { const empty = el('span', 'txt', ' '); empty.dataset.o = '0'; frag.appendChild(empty); }
    return frag;
  }

  function chipFor(mk) {
    let chip;
    switch (mk.type) {
      case 'link': {
        const info = linkLabel(mk.url);
        chip = el('a', 'chip link' + (info.source ? '' : ' plain'));
        chip.href = mk.url;
        chip.target = '_blank';
        chip.rel = 'noopener';
        chip.title = mk.url + '\nCtrl+click to open';
        chip.addEventListener('click', function (e) { if (!(e.ctrlKey || e.metaKey)) { e.preventDefault(); } });
        if (info.source) { chip.appendChild(el('b', null, info.source)); }
        chip.appendChild(document.createTextNode(info.label));
        return chip;
      }
      case 'tag':
        chip = el('span', 'chip tag', '@' + mk.name + (mk.value ? '=' + mk.value : ''));
        chip.dataset.filter = '@' + mk.name;
        break;
      case 'category':
        chip = el('span', 'chip category', mk.name);
        chip.dataset.filter = '@@' + mk.name;
        break;
      case 'person':
        chip = el('span', 'chip person', mk.name);
        chip.dataset.filter = '#' + mk.name;
        break;
      case 'priority':
        chip = el('span', 'chip priority', mk.raw);
        chip.title = 'Priority ' + mk.level;
        break;
      case 'due':
        chip = el('span', 'chip due ' + dueClass(mk.value), mk.value);
        chip.title = 'Due';
        break;
      case 'id':
        chip = el('span', 'chip id', '^' + mk.name);
        break;
      case 'start':
        chip = el('span', 'chip start', '▶ ' + mk.value);
        chip.title = 'Starts ' + mk.value + ' (hidden from Today and Planned until then)';
        break;
      case 'estimate':
        chip = el('span', 'chip estimate', mk.raw);
        chip.title = 'Estimate';
        break;
      case 'after': {
        const other = taskById().get(mk.name);
        const open = other && other.status.kind !== 'closed';
        chip = el('span', 'chip after' + (open ? ' open' : ''), (open ? '⛔ ' : '✓ ') + '^' + mk.name);
        chip.title = other ? (open ? 'Blocked by: ' : 'Was blocked by (done): ') + other.title : 'No task has the id ^' + mk.name;
        break;
      }
      default:
        chip = el('span', 'txt', mk.raw);
    }
    return chip;
  }

  let byIdCache = null;
  function taskById() {
    if (!byIdCache || byIdCache.doc !== doc) {
      const map = new Map();
      T.allTasks(doc).forEach(function (t) { if (t.id) { map.set(t.id, t); } });
      byIdCache = { doc: doc, map: map };
    }
    return byIdCache.map;
  }

  function matchesFilter(task) {
    if (state.hideClosed && task.status.kind === 'closed') { return false; }
    const f = state.filter.trim().toLowerCase();
    if (!f) { return true; }
    return f.split(/\s+/).every(function (term) {
      if (term.startsWith('@@')) { return (task.category || '').toLowerCase() === term.slice(2); }
      if (term.startsWith('@')) { return task.tags.some(function (t) { return t.name.toLowerCase() === term.slice(1); }); }
      if (term.startsWith('#')) { return task.people.some(function (p) { return p.name.toLowerCase() === term.slice(1); }); }
      const hay = (task.text + ' ' + task.notes.map(function (n) { return n.text; }).join(' ')).toLowerCase();
      return hay.indexOf(term) >= 0 || task.children.some(matchesFilter);
    });
  }

  // Every status change goes through here so a recurring task reopens instead of closing.
  function statusLines(task, char) {
    const target = char === 'x' ? preferredDoneChar() : char;
    const s = doc.statuses.find(function (x) { return x.char === target || (target === 'X' && x.char === 'x'); });
    if (s && s.kind === 'closed' && task.status.kind !== 'closed') {
      return P.closeTask(doc.lines, task, target, state.me, new Date());
    }
    return T.setStatus(doc.lines, task.line, target);
  }

  function nextStatusChar(task) {
    const kind = task.status.kind;
    return kind === 'closed' ? ' ' : kind === 'open' ? '-' : preferredDoneChar();
  }

  function cycleStatus(task) {
    commit(statusLines(task, nextStatusChar(task)));
  }

  function boxFor(task) {
    const b = el('button', 'box k-' + task.status.kind + (task.status.unknown ? ' unknown' : ''));
    b.type = 'button';
    b.title = task.status.name + ' (' + task.status.kind + '). Click to advance, right-click for every status.';
    b.setAttribute('aria-label', 'Status: ' + task.status.name);
    const c = canonical(task);
    b.textContent = task.status.kind === 'closed' ? (c === 'x' ? '✓' : c) : c === ' ' ? '' : c;
    b.addEventListener('click', function (e) { e.stopPropagation(); cycleStatus(task); });
    b.addEventListener('contextmenu', function (e) { e.preventDefault(); openStatusMenu(task, e.clientX, e.clientY); });
    return b;
  }

  function openStatusMenu(task, x, y) {
    const menu = $('statusMenu');
    menu.textContent = '';
    doc.statuses.forEach(function (s) {
      const item = el('button');
      item.type = 'button';
      item.appendChild(el('code', null, '[' + s.char + ']'));
      item.appendChild(el('span', null, s.name));
      item.appendChild(el('span', 'kind', s.kind));
      item.addEventListener('click', function () {
        menu.hidden = true;
        commit(statusLines(task, s.char));
      });
      menu.appendChild(item);
    });
    menu.hidden = false;
    menu.style.left = Math.min(x, window.innerWidth - 200) + 'px';
    menu.style.top = Math.min(y, window.innerHeight - menu.offsetHeight - 8) + 'px';
    menu.querySelector('button').focus();
  }

  function startEdit(task, bodyEl) {
    const input = el('input', 'edit-line');
    input.value = task.text;
    bodyEl.textContent = '';
    bodyEl.appendChild(input);
    input.focus();
    input.setSelectionRange(input.value.length, input.value.length);
    let done = false;
    function finish(save) {
      if (done) { return; }
      done = true;
      if (save && input.value !== task.text) { commit(T.setText(doc.lines, task.line, input.value.trim())); }
      else { render(); }
    }
    input.addEventListener('keydown', function (e) {
      if (e.key === 'Enter') { finish(true); }
      if (e.key === 'Escape') { finish(false); }
    });
    input.addEventListener('blur', function () { finish(true); });
  }

  // ---------- list view: a keyboard-first line editor ----------
  // Every visible line is a row. The row under the cursor is an input holding the line's
  // editable part; the indent and the box stay outside it, like gutters in a text editor.

  function lineMap() {
    const map = new Map();
    T.allTasks(doc).forEach(function (t) {
      map.set(t.line, { kind: 'task', task: t });
      t.notes.forEach(function (n) { map.set(n.line, { kind: 'note', task: t }); });
      t.description.forEach(function (d) { map.set(d.line, { kind: 'desc', task: t }); });
      t.props.forEach(function (p) { map.set(p.line, { kind: 'desc', task: t, prop: p }); });
    });
    doc.nodes.forEach(function (n) {
      if (n.kind === 'heading') { map.set(n.line, { kind: 'heading', node: n }); }
      else if (n.kind === 'title') { map.set(n.line, { kind: 'title', node: n }); }
      else if (n.kind === 'text') { map.set(n.line, { kind: 'text' }); }
      else if (n.kind === 'blank') { map.set(n.line, { kind: 'blank' }); }
    });
    return map;
  }

  function indentStr(raw) {
    return /^[ \t]*/.exec(raw)[0];
  }

  function splitRow(line, info) {
    const raw = doc.lines[line];
    const ind = indentStr(raw);
    if (info.kind === 'task') {
      const body = raw.slice(ind.length);
      return { indent: ind, prefix: ind + body.slice(0, 3) + ' ', value: body.slice(4) };
    }
    if (info.kind === 'note' || info.kind === 'desc') {
      return { indent: ind, prefix: ind, value: raw.slice(ind.length) };
    }
    return { indent: '', prefix: '', value: raw };
  }

  function joinRow(split, info, value) {
    if (info.kind === 'task') {
      // Typing a box at the start replaces the status, as in the text file.
      if (/^\[.\](\s|$)/.test(value)) { return split.indent + value; }
      return value ? split.prefix + value : split.prefix.replace(/\s+$/, '');
    }
    if (info.kind === 'blank' && value && !/^(#|\[|>|\s|-)/.test(value)) {
      return '[ ] ' + value;
    }
    return split.prefix + value;
  }

  // ---------- planning: typed dates, Today, views ----------

  function weekStart() {
    const line = (doc.header.extra || []).find(function (l) { return /^\s*weekstart\s/.test(l); });
    return line && /sunday/i.test(line) ? 'sunday' : 'monday';
  }

  // When a task line ends with a date phrase and has no due date yet, store it as a due marker.
  function withTypedDate(lines, line) {
    const raw = lines[line];
    if (raw === undefined) { return null; }
    const m = /^([ \t]*)\[(.)\](?:\s(.*))?$/.exec(raw);
    if (!m || !m[3]) { return null; }
    const text = m[3].trim();
    const markers = T.parseMarkers(text);
    if (markers.some(function (x) { return x.type === 'due'; })) { return null; }
    // The date phrase is the end of the words, before any markers that trail them (such as @day=).
    let cut = text.length;
    for (let i = markers.length - 1; i >= 0; i--) {
      if (markers[i].end !== cut && text.slice(markers[i].end, cut).trim() !== '') { break; }
      cut = markers[i].start;
    }
    const body = text.slice(0, cut).replace(/\s+$/, '');
    const tail = text.slice(cut).trim();
    const typed = P.typedDate(body, new Date(), weekStart());
    if (!typed) { return null; }
    const out = lines.slice();
    out[line] = m[1] + '[' + m[2] + '] ' + typed.text + (tail ? ' ' + tail : '');
    return out;
  }

  function toggleDay(task) {
    const t = P.today();
    return P.setTag(task.text, 'day', P.tag(task, 'day') === t ? null : t);
  }

  // A task added from a view gets what keeps it in that view.
  function newTaskSuffix(task) {
    if (state.view === 'today') { return ' @day=' + P.today(); }
    if (state.view === 'planned' && task && task.due) { return ' -> ' + task.due; }
    if (state.view === 'important') { return ' !'; }
    return '';
  }

  const BUILTIN_VIEWS = [
    { key: 'today', name: 'Today' },
    { key: 'planned', name: 'Planned' },
    { key: 'important', name: 'Important' },
  ];

  function savedViews() {
    return P.parseViews(doc.header);
  }

  function isRowView(view) {
    return view === 'list' || view === 'today' || view === 'planned' || view === 'important' || view.indexOf('view:') === 0;
  }

  function viewItems(map) {
    const now = new Date();
    const t = P.today(now);
    const tasks = T.allTasks(doc).filter(function (x) { return matchesFilter(x); });
    let groups = [];
    if (state.view === 'today') {
      const today = tasks.filter(function (x) { return P.isToday(x, now); });
      const overdue = today.filter(function (x) { return x.due && x.due < t; });
      groups.push({ name: 'Overdue', tasks: overdue });
      groups.push({ name: 'Today', tasks: today.filter(function (x) { return overdue.indexOf(x) < 0; }) });
      const sugg = tasks.filter(function (x) { return !x.parent && P.suggestion(x, now, taskById()); });
      groups.push({ name: 'Plan my day', tasks: sugg, suggest: true });
    } else if (state.view === 'planned') {
      ['Overdue', 'Today', 'Tomorrow', 'Next 7 days', 'Later'].forEach(function (b) {
        groups.push({ name: b, tasks: tasks.filter(function (x) { return P.plannedBucket(x, now) === b; }).sort(function (a, c) { return a.due < c.due ? -1 : a.due > c.due ? 1 : a.line - c.line; }) });
      });
    } else if (state.view === 'important') {
      groups.push({ name: 'Important', tasks: tasks.filter(function (x) { return x.priority > 0 && x.status.kind !== 'closed'; }).sort(function (a, c) { return c.priority - a.priority || a.line - c.line; }) });
    } else {
      const v = savedViews().find(function (x) { return 'view:' + x.name === state.view; });
      const match = v ? P.compileQuery(v.query, now, function (x) { return x.section; }) : function () { return false; };
      groups.push({ name: v ? v.name + ' · ' + v.query : 'View', tasks: tasks.filter(match) });
    }
    const items = [];
    const used = new Set();
    groups.forEach(function (g) {
      const lines = [];
      g.tasks.forEach(function (task) {
        // A task brings its children; skip a task already shown under its parent.
        for (let p = task.parent; p; p = p.parent) { if (used.has(p.line)) { return; } }
        if (used.has(task.line)) { return; }
        for (let i = task.line; i < task.end; i++) {
          if (!used.has(i) && map.has(i) && !hiddenChild(i, map)) { used.add(i); lines.push(i); }
        }
      });
      if (!lines.length && !(state.view === 'today' && g.name === 'Today')) { return; }
      // Time still planned in the group: estimates of its open tasks (a parent's own estimate wins over its subtasks').
      let total = 0;
      lines.forEach(function (l) {
        const info = map.get(l);
        if (!info || info.kind !== 'task' || info.task.status.kind === 'closed' || !info.task.estimate) { return; }
        for (let p = info.task.parent; p; p = p.parent) { if (p.estimate) { return; } }
        total += info.task.estimate;
      });
      items.push({ group: g.name, suggest: !!g.suggest, total: total });
      lines.forEach(function (l) { items.push({ line: l, suggest: !!g.suggest }); });
    });
    return items;
  }

  function hiddenChild(i, map) {
    const info = map.get(i);
    return state.hideClosed && info && info.kind === 'task' && info.task.status.kind === 'closed';
  }

  function listItems(map) {
    let items = state.view === 'list' ? visibleLines(map).map(function (l) { return { line: l }; }) : viewItems(map);
    // Keep the line being edited on screen even if the edit takes it out of the view.
    const cur = state.cursor;
    if (cur && map.has(cur.line) && !items.some(function (it) { return it.line === cur.line; })) {
      let at = items.findIndex(function (it) { return it.line !== undefined && it.line > cur.line; });
      if (at < 0) { at = items.length; }
      items.splice(at, 0, { line: cur.line });
    }
    return items;
  }

  function visibleLines(map) {
    const visible = [];
    const hidden = new Set();
    T.allTasks(doc).forEach(function (t) {
      if (!t.parent && !matchesFilter(t)) {
        for (let i = t.line; i < t.end; i++) { hidden.add(i); }
      } else if (state.hideClosed && t.status.kind === 'closed') {
        for (let i = t.line; i < t.end; i++) { hidden.add(i); }
      }
    });
    const filtering = !!state.filter.trim();
    let last = doc.lines.length;
    // A trailing newline makes an empty last element: not a line of its own.
    if (last > doc.header.end && doc.lines[last - 1] === '') { last--; }
    for (let i = doc.header.end; i < last; i++) {
      const info = map.get(i);
      if (!info || hidden.has(i)) { continue; }
      if (filtering && (info.kind === 'blank' || info.kind === 'text' || info.kind === 'title')) { continue; }
      visible.push(i);
    }
    if (!visible.length && !filtering) {
      visible.push(last);
    }
    return visible;
  }

  function renderRow(line, info) {
    const raw = doc.lines[line] === undefined ? '' : doc.lines[line];
    const row = el('div', 'row k-' + info.kind);
    row.dataset.line = line;
    const ind = indentStr(raw).replace(/\t/g, '    ').length;
    row.style.setProperty('--depth', String(Math.floor(ind / 4)));
    const grip = el('span', 'grip', info.kind === 'task' && !info.task.parent ? '⋮⋮' : '');
    if (grip.textContent) { grip.title = 'Drag to reposition'; }
    row.appendChild(grip);
    if (info.kind === 'task') {
      const task = info.task;
      if (task.status.kind === 'closed') { row.classList.add('closed'); }
      else if (P.blockedBy(task, taskById()).length) { row.classList.add('blocked'); }
      row.appendChild(boxFor(task));
      const body = el('div', 'body');
      body.appendChild(renderText(task));
      if (task.children.length) {
        const done = task.children.filter(function (c) { return c.status.kind === 'closed'; }).length;
        body.appendChild(el('span', 'progress', done + '/' + task.children.length));
      }
      if (task.status.kind === 'active' && task.status.char !== '-') {
        body.appendChild(el('span', 'status-name', task.status.name));
      }
      row.appendChild(body);
      if (!task.parent) { makeDraggable(row, task); makeDropBeforeTask(row, task); }
    } else if (info.kind === 'heading') {
      const node = info.node;
      row.classList.add('h' + node.level);
      const body = el('div', 'body');
      const nameStart = raw.indexOf(node.name);
      const name = el('span', 'txt', node.name);
      name.dataset.o = String(Math.max(0, nameStart));
      body.appendChild(name);
      body.appendChild(el('span', 'count', String(sectionCounts().get(node) || 0)));
      row.appendChild(body);
      makeDropOnSection(row, node);
    } else if (info.prop) {
      // "key:: value": the key as a label, the value as text.
      row.classList.add('prop');
      const body = el('div', 'body');
      const key = el('span', 'txt prop-key', info.prop.name + '::');
      key.dataset.o = '0';
      const rest = raw.slice(indentStr(raw).length + info.prop.name.length + 2);
      const value = el('span', 'txt', rest || ' ');
      value.dataset.o = String(info.prop.name.length + 2);
      body.appendChild(key);
      body.appendChild(value);
      row.appendChild(body);
    } else {
      const body = el('div', 'body');
      const span = el('span', 'txt', raw.slice(indentStr(raw).length) || ' ');
      span.dataset.o = '0';
      body.appendChild(span);
      row.appendChild(body);
    }
    row.addEventListener('mousedown', function (e) {
      if (e.button !== 0 || e.target.closest('.box, .grip, .suggest-btn')) { return; }
      // A click on a tag, category or person filters by it; Ctrl+click opens a link; any other plain click edits.
      if (e.target.closest('[data-filter]') || ((e.ctrlKey || e.metaKey) && e.target.closest('a'))) { return; }
      e.preventDefault();
      focusRow(line, caretFromPoint(e, info, line));
    });
    return row;
  }

  function caretFromPoint(e, info, line) {
    const split = splitRow(line, info);
    let caret = split.value.length;
    const range = document.caretRangeFromPoint ? document.caretRangeFromPoint(e.clientX, e.clientY) : null;
    if (range && range.startContainer && range.startContainer.parentElement) {
      const host = range.startContainer.parentElement.closest('[data-o]');
      if (host) { caret = Number(host.dataset.o) + range.startOffset; }
      else {
        const chip = range.startContainer.parentElement.closest('[data-e]');
        if (chip) { caret = Number(chip.dataset.e); }
      }
    }
    return Math.max(0, Math.min(caret, split.value.length));
  }

  let rowMap = null;
  let rowOrder = [];
  let rerendering = false;

  function renderList() {
    const list = el('div', 'list' + (state.mono ? ' mono' : ''));
    rowMap = lineMap();
    const items = listItems(rowMap);
    rowOrder = items.filter(function (it) { return it.line !== undefined; }).map(function (it) { return it.line; });
    items.forEach(function (it) {
      if (it.group) {
        const g = el('div', 'vgroup' + (it.suggest ? ' suggest' : ''), it.group);
        if (it.total) { g.appendChild(el('span', 'total', P.formatMinutes(it.total) + ' planned')); }
        if (it.suggest) { g.appendChild(el('span', 'hint', 'Ctrl+T or + Today adds a task to today')); }
        list.appendChild(g);
        return;
      }
      const info = rowMap.get(it.line) || { kind: 'blank' };
      const row = renderRow(it.line, info);
      if (it.suggest && info.kind === 'task' && !info.task.parent) {
        const why = P.suggestion(info.task, new Date(), taskById());
        if (why) { row.appendChild(el('span', 'why', why)); }
        const add = el('button', 'icon-btn suggest-btn', '+ Today');
        add.type = 'button';
        add.addEventListener('click', function () { commit(T.setText(doc.lines, info.task.line, toggleDay(info.task))); });
        row.appendChild(add);
      }
      list.appendChild(row);
    });
    if (!rowOrder.length) {
      list.appendChild(el('div', 'empty', state.view === 'today' ? 'Nothing planned for today. Use Ctrl+T on a task, or pick from Plan my day.' : state.view === 'list' ? 'No task matches the filter.' : 'No task in this view.'));
    }
    list.appendChild(el('div', 'keys', 'Click to edit · Enter new task · Shift+Enter split · Tab indent · Ctrl+Enter next status · Ctrl+1…9 status · Ctrl+T today · Alt+↑↓ move · Ctrl+Z undo · Esc leave · End a line with "friday", "tomorrow" or "dec 20" to set a due date'));
    return list;
  }

  function focusRow(line, caret) {
    state.cursor = { line: line, caret: caret };
    rerendering = true;
    render();
    rerendering = false;
  }

  function activateRow(list) {
    const cur = state.cursor;
    if (!cur) { return; }
    let row = list.querySelector('.row[data-line="' + cur.line + '"]');
    if (!row) {
      const next = rowOrder.find(function (l) { return l >= cur.line; });
      const line = next !== undefined ? next : rowOrder[rowOrder.length - 1];
      if (line === undefined) { return; }
      state.cursor = { line: line, caret: 0 };
      row = list.querySelector('.row[data-line="' + line + '"]');
    }
    const line = state.cursor.line;
    const info = rowMap.get(line) || { kind: 'blank' };
    const split = splitRow(line, info);
    const body = row.querySelector('.body');
    body.textContent = '';
    const input = el('input', 'line-input');
    input.value = split.value;
    input.spellcheck = false;
    input.setAttribute('aria-label', 'Line ' + (line + 1));
    body.appendChild(input);
    row.classList.add('editing');
    input.focus();
    const caret = Math.min(state.cursor.caret, input.value.length);
    input.setSelectionRange(caret, caret);
    row.scrollIntoView({ block: 'nearest' });
    input.addEventListener('input', function () { onLineInput(line, info, split, input); });
    input.addEventListener('keydown', function (e) { onLineKey(e, line, info, input); });
    input.addEventListener('blur', function () {
      if (rerendering) { return; }
      setTimeout(function () {
        if (document.activeElement && document.activeElement.classList.contains('line-input')) { return; }
        if (!state.cursor || state.cursor.line !== line) { return; }
        state.cursor = null;
        const typed = withTypedDate(doc.lines, line);
        if (typed) { commit(typed); } else { render(); }
      }, 0);
    });
  }

  function onLineInput(line, info, split, input) {
    let next = joinRow(split, info, input.value);
    // "[ ]  @day=…" from a view: once words are typed, drop the extra space after the box.
    if (info.kind === 'task') { next = next.replace(/^([ \t]*\[.\]) {2,}(?=\S)/, '$1 '); }
    if (next === doc.lines[line]) { return; }
    const lines = doc.lines.slice();
    lines[line] = next;
    pushUndo('type');
    const caret = input.selectionStart;
    const kindChanged = info.kind === 'blank' && next !== input.value || info.kind === 'task' && /^\[.\](\s|$)/.test(input.value);
    setText(T.joinDocument(lines, doc.eol), { render: false });
    doc = T.parse(state.text);
    if (kindChanged) {
      const newInfo = lineMap().get(line) || { kind: 'blank' };
      const newValue = splitRow(line, newInfo).value;
      focusRow(line, Math.max(0, caret - (input.value.length - newValue.length)));
    } else {
      state.cursor = { line: line, caret: caret };
    }
  }

  function edit(lines, cursor) {
    pushUndo('op');
    state.cursor = cursor;
    rerendering = true;
    setText(T.joinDocument(lines, doc.eol));
    rerendering = false;
  }

  function blockEnd(line, info) {
    return info.kind === 'task' ? info.task.end : line + 1;
  }

  function onLineKey(e, line, info, input) {
    const value = input.value;
    const caret = input.selectionStart;
    const collapsed = input.selectionStart === input.selectionEnd;
    const split = splitRow(line, info);
    const idx = rowOrder.indexOf(line);
    const ctrl = e.ctrlKey || e.metaKey;

    if (ctrl && (e.key === 'z' || e.key === 'Z')) { e.preventDefault(); if (e.shiftKey) { redo(); } else { undo(); } return; }
    if (ctrl && (e.key === 'y' || e.key === 'Y')) { e.preventDefault(); redo(); return; }

    if (e.key === 'Escape') {
      e.preventDefault();
      const typed = withTypedDate(doc.lines, line);
      state.cursor = null;
      if (typed) { edit(typed, null); } else { input.blur(); }
      return;
    }

    if (e.key === 'ArrowUp' || e.key === 'ArrowDown') {
      e.preventDefault();
      if (e.altKey) {
        if (state.view === 'list') { moveRow(line, info, e.key === 'ArrowUp' ? -1 : 1, caret); }
        return;
      }
      const target = rowOrder[idx + (e.key === 'ArrowUp' ? -1 : 1)];
      if (target === undefined) { return; }
      const typed = withTypedDate(doc.lines, line);
      if (typed) { edit(typed, { line: target, caret: caret }); } else { focusRow(target, caret); }
      return;
    }

    if (ctrl && e.key === 'Enter' && info.kind === 'task') {
      e.preventDefault();
      edit(statusLines(info.task, nextStatusChar(info.task)), { line: line, caret: caret });
      return;
    }
    if (ctrl && /^[1-9]$/.test(e.key) && info.kind === 'task') {
      e.preventDefault();
      const s = doc.statuses[Number(e.key) - 1];
      if (s) { edit(statusLines(info.task, s.char), { line: line, caret: caret }); }
      return;
    }
    if (ctrl && (e.key === 't' || e.key === 'T') && info.kind === 'task') {
      // Add to Today, or take it out again.
      e.preventDefault();
      edit(T.setText(doc.lines, line, toggleDay(info.task)), { line: line, caret: caret });
      return;
    }
    if (ctrl && e.key === '.' && info.kind === 'task') {
      e.preventDefault();
      const r = input.getBoundingClientRect();
      openStatusMenu(info.task, r.left, r.bottom + 4);
      return;
    }

    if (e.key === 'Tab') {
      e.preventDefault();
      if (info.kind === 'task' || info.kind === 'note' || info.kind === 'desc') {
        const end = blockEnd(line, info);
        const lines = doc.lines.slice();
        for (let i = line; i < end; i++) {
          if (e.shiftKey) { lines[i] = lines[i].replace(/^( {1,4}|\t)/, ''); }
          else { lines[i] = '    ' + lines[i]; }
        }
        edit(lines, { line: line, caret: caret });
      }
      return;
    }

    if (e.key === 'Enter') {
      e.preventDefault();
      const lines = doc.lines.slice();
      const left = value.slice(0, caret);
      const right = value.slice(input.selectionEnd);
      const childIndent = split.indent;
      if (info.kind === 'task') {
        if (!value && split.indent) {
          // Enter on an empty subtask outdents it, as in list editors.
          lines[line] = lines[line].replace(/^( {1,4}|\t)/, '');
          edit(lines, { line: line, caret: 0 });
          return;
        }
        if (e.shiftKey) {
          // Shift+Enter splits the line at the caret, as in a text editor.
          lines[line] = joinRow(split, info, left.replace(/\s+$/, ''));
          const rest = right.replace(/^\s+/, '');
          lines.splice(line + 1, 0, childIndent + '[ ]' + (rest ? ' ' + rest : ''));
          edit(lines, { line: line + 1, caret: 0 });
          return;
        }
        // Enter adds a new task after this one, wherever the caret is; the line stays whole.
        const typed = withTypedDate(lines, line);
        const base = typed || lines;
        const at = info.task.children.length ? info.task.end : line + 1;
        // The view's marker goes after a space, so typed words land before it as separate text.
        const suffix = newTaskSuffix(info.task);
        base.splice(at, 0, childIndent + '[ ]' + (suffix ? ' ' + suffix : ''));
        edit(base, { line: at, caret: 0 });
        return;
      }
      if (info.kind === 'note' || info.kind === 'desc') {
        lines[line] = split.prefix + left;
        lines.splice(line + 1, 0, childIndent + (info.kind === 'note' ? '> ' : '') + right);
        edit(lines, { line: line + 1, caret: info.kind === 'note' ? 2 : 0 });
        return;
      }
      if (info.kind === 'blank') {
        lines.splice(line, 0, '');
        edit(lines, { line: line + 1, caret: 0 });
        return;
      }
      // Heading, title or text: the next line starts a task.
      if (line >= lines.length) { lines.push(''); }
      lines[line] = left;
      lines.splice(line + 1, 0, '[ ]' + (right ? ' ' + right : ''));
      edit(lines, { line: line + 1, caret: 0 });
      return;
    }

    if (e.key === 'Backspace' && collapsed && caret === 0) {
      if (info.kind === 'task' && split.indent) {
        e.preventDefault();
        const lines = doc.lines.slice();
        lines[line] = lines[line].replace(/^( {1,4}|\t)/, '');
        edit(lines, { line: line, caret: 0 });
        return;
      }
      const prev = rowOrder[idx - 1];
      if (prev === undefined) { return; }
      // In a view the row above may be far away in the file: only remove an empty line there.
      if (state.view !== 'list' && prev !== line - 1) {
        if (value) { return; }
        e.preventDefault();
        edit(T.removeBlock(doc.lines, line, line + 1), { line: prev > line ? prev - 1 : prev, caret: 9999 });
        return;
      }
      e.preventDefault();
      mergeLines(prev, line, value);
      return;
    }

    if (e.key === 'Delete' && collapsed && caret === value.length) {
      const next = rowOrder[idx + 1];
      if (next === undefined || next !== line + 1) { return; }
      e.preventDefault();
      const nextInfo = rowMap.get(next) || { kind: 'blank' };
      mergeLines(line, next, splitRow(next, nextInfo).value);
    }
  }

  // Append `value` (the editable part of line `from`) to line `into`, then remove `from`.
  function mergeLines(into, from, value) {
    const intoInfo = rowMap.get(into) || { kind: 'blank' };
    const intoSplit = splitRow(into, intoInfo);
    const lines = doc.lines.slice();
    const caret = intoSplit.value.length;
    lines[into] = intoInfo.kind === 'blank' ? value : joinRow(intoSplit, intoInfo, intoSplit.value + value);
    lines.splice(from, 1);
    edit(lines, { line: into, caret: caret });
  }

  function moveRow(line, info, dir, caret) {
    const start = line;
    const end = blockEnd(line, info);
    const indent = indentStr(doc.lines[line]).length;
    if (dir < 0) {
      let target = start - 1;
      // Skip over the children of the block above to land before its parent line.
      while (target > doc.header.end && indentStr(doc.lines[target]).length > indent && !T.isBlank(doc.lines[target])) { target--; }
      if (target < doc.header.end) { return; }
      const lines = T.moveBlock(doc.lines, start, end, target);
      edit(lines, { line: target, caret: caret });
    } else {
      if (end >= doc.lines.length) { return; }
      let after = end + 1;
      while (after < doc.lines.length && indentStr(doc.lines[after]).length > indent && !T.isBlank(doc.lines[after])) { after++; }
      const lines = T.moveBlock(doc.lines, start, end, after);
      edit(lines, { line: after - (end - start), caret: caret });
    }
  }

  // ---------- undo ----------

  const undoStack = [];
  const redoStack = [];
  let lastTypeAt = 0;

  function pushUndo(kind) {
    const now = Date.now();
    if (kind === 'type' && now - lastTypeAt < 1000 && undoStack.length) { lastTypeAt = now; return; }
    lastTypeAt = kind === 'type' ? now : 0;
    undoStack.push({ text: state.text, cursor: state.cursor ? Object.assign({}, state.cursor) : null });
    if (undoStack.length > 300) { undoStack.shift(); }
    redoStack.length = 0;
  }

  function undo() {
    const snap = undoStack.pop();
    if (!snap) { return; }
    redoStack.push({ text: state.text, cursor: state.cursor });
    lastTypeAt = 0;
    state.cursor = snap.cursor;
    rerendering = true;
    setText(snap.text);
    rerendering = false;
  }

  function redo() {
    const snap = redoStack.pop();
    if (!snap) { return; }
    undoStack.push({ text: state.text, cursor: state.cursor });
    state.cursor = snap.cursor;
    rerendering = true;
    setText(snap.text);
    rerendering = false;
  }

  function sectionCounts() {
    const map = new Map();
    doc.tasks.forEach(function (t) {
      if (t.status.kind === 'closed') { return; }
      for (let s = t.section; s; s = s.parent) { map.set(s, (map.get(s) || 0) + 1); }
    });
    return map;
  }

  // ---------- drag and drop ----------

  function makeDraggable(node, task) {
    node.draggable = true;
    node.addEventListener('dragstart', function (e) {
      dragged = task;
      e.dataTransfer.effectAllowed = 'move';
      e.dataTransfer.setData('text/plain', task.text);
    });
    node.addEventListener('dragend', function () { dragged = null; clearDropTargets(); });
  }

  function clearDropTargets() {
    document.querySelectorAll('.drop-target').forEach(function (n) { n.classList.remove('drop-target'); });
  }

  function makeDropTarget(node, onDrop) {
    node.addEventListener('dragover', function (e) {
      if (!dragged) { return; }
      e.preventDefault();
      e.stopPropagation();
      clearDropTargets();
      node.classList.add('drop-target');
    });
    node.addEventListener('dragleave', function () { node.classList.remove('drop-target'); });
    node.addEventListener('drop', function (e) {
      if (!dragged) { return; }
      e.preventDefault();
      e.stopPropagation();
      const task = dragged;
      dragged = null;
      clearDropTargets();
      onDrop(task);
    });
  }

  function makeDropBeforeTask(row, target) {
    makeDropTarget(row, function (task) {
      if (task.line === target.line) { return; }
      commit(T.moveBlock(doc.lines, task.line, task.end, target.line));
    });
  }

  function moveToSection(task, section) {
    const point = T.sectionInsertPoint(doc, section);
    if (point >= task.line && point <= task.end) { return; }
    commit(T.moveBlock(doc.lines, task.line, task.end, point));
  }

  function makeDropOnSection(node, section) {
    makeDropTarget(node, function (task) { moveToSection(task, section); });
  }

  // ---------- board view ----------

  function topSection(task) {
    let s = task.section;
    while (s && s.parent) { s = s.parent; }
    return s;
  }

  function buildLanes() {
    const mode = state.lanes;
    const lanes = [];
    const tasks = doc.tasks.filter(matchesFilter);
    if (mode === 'section') {
      const tops = doc.sections.filter(function (s) { return !s.parent; });
      const loose = tasks.filter(function (t) { return !topSection(t); });
      if (loose.length || !tops.length) {
        lanes.push({ key: null, name: 'No section', tasks: loose, drop: function (t) { moveToSection(t, null); } });
      }
      tops.forEach(function (s) {
        lanes.push({ key: s, name: s.name, tasks: tasks.filter(function (t) { return topSection(t) === s; }), drop: function (t) { moveToSection(t, s); } });
      });
    } else if (mode === 'category') {
      const names = [];
      doc.tasks.forEach(function (t) { if (t.category && names.indexOf(t.category) < 0) { names.push(t.category); } });
      lanes.push({ name: 'No category', tasks: tasks.filter(function (t) { return !t.category; }), drop: function (t) { commit(T.setCategory(doc.lines, t, null)); } });
      names.forEach(function (n) {
        lanes.push({ name: n, tasks: tasks.filter(function (t) { return t.category === n; }), drop: function (t) { commit(T.setCategory(doc.lines, t, n)); } });
      });
    } else {
      const used = {};
      doc.tasks.forEach(function (t) { used[canonical(t)] = true; });
      const statuses = doc.statuses.filter(function (s) { return used[s.char] || s.char === ' ' || s.char === '-' || s.char === 'x'; });
      doc.tasks.forEach(function (t) {
        if (t.status.unknown && !statuses.some(function (s) { return s.char === t.char; })) { statuses.push(t.status); }
      });
      statuses.forEach(function (s) {
        if (state.hideClosed && s.kind === 'closed') { return; }
        lanes.push({
          name: s.name, status: s,
          tasks: tasks.filter(function (t) { return canonical(t) === s.char; }),
          drop: function (t) { commit(statusLines(t, s.char)); },
        });
      });
    }
    return lanes;
  }

  function renderBoard() {
    const board = el('div', 'board');
    buildLanes().forEach(function (lane) {
      const col = el('section', 'lane');
      const head = el('div', 'lane-head');
      if (lane.status) { head.appendChild(el('code', null, '[' + lane.status.char + ']')); }
      head.appendChild(el('span', null, lane.name));
      head.appendChild(el('span', 'count', String(lane.tasks.length)));
      col.appendChild(head);
      const body = el('div', 'lane-body');
      lane.tasks.forEach(function (t) { body.appendChild(renderCard(t)); });
      col.appendChild(body);
      makeDropTarget(col, lane.drop);
      board.appendChild(col);
    });
    return board;
  }

  function renderCard(task) {
    const card = el('div', 'card' + (task.status.kind === 'closed' ? ' closed' : ''));
    card.appendChild(boxFor(task));
    const body = el('div', 'body');
    body.appendChild(renderText(task));
    const meta = [];
    if (task.children.length) {
      meta.push(task.children.filter(function (c) { return c.status.kind === 'closed'; }).length + '/' + task.children.length + ' subtasks');
    }
    if (task.notes.length) { meta.push(task.notes.length + (task.notes.length > 1 ? ' notes' : ' note')); }
    if (state.lanes !== 'section' && topSection(task)) { meta.push(topSection(task).name); }
    if (meta.length) { body.appendChild(el('div', 'meta', meta.join(' · '))); }
    body.addEventListener('dblclick', function (e) { if (!e.target.closest('a')) { startEdit(task, body); } });
    card.appendChild(body);
    makeDraggable(card, task);
    return card;
  }

  // ---------- text view ----------

  function renderTextView() {
    const ta = el('textarea', 'textview');
    ta.spellcheck = false;
    ta.value = state.text;
    let timer = 0;
    ta.addEventListener('input', function () {
      clearTimeout(timer);
      timer = setTimeout(function () { setText(ta.value, { render: false }); doc = T.parse(state.text); refreshSections(); }, 300);
    });
    ta.addEventListener('keydown', function (e) {
      if (e.key === 'Tab') {
        e.preventDefault();
        const s = ta.selectionStart;
        ta.setRangeText('    ', s, ta.selectionEnd, 'end');
        ta.dispatchEvent(new Event('input'));
      }
    });
    setTimeout(function () { ta.focus(); }, 0);
    return ta;
  }

  // ---------- quick add and paste ----------

  function refreshSections() {
    const sel = $('quickSection');
    const current = state.quickSection;
    sel.textContent = '';
    const none = el('option', null, doc.sections.length ? 'Top of the file' : 'The list');
    none.value = '';
    sel.appendChild(none);
    doc.sections.forEach(function (s) {
      const o = el('option', null, '  '.repeat(s.level - 1) + s.name);
      o.value = s.path.join(' / ');
      sel.appendChild(o);
    });
    sel.value = doc.sections.some(function (s) { return s.path.join(' / ') === current; }) ? current : '';
  }

  function quickSectionNode() {
    return doc.sections.find(function (s) { return s.path.join(' / ') === state.quickSection; }) || null;
  }

  function quickAdd(value) {
    const text = value.trim();
    if (!text) { return; }
    const heading = /^(#{1,6})\s+(.+)$/.exec(text);
    if (heading) {
      commit(T.addHeading(doc, heading[2], heading[1].length));
      state.quickSection = heading[2];
      savePrefs();
      refreshSections();
      return;
    }
    let task = /^\[(.)\]\s/.test(text) ? null : text;
    const section = quickSectionNode();
    if (task) {
      const typed = P.typedDate(task, new Date(), weekStart());
      if (typed) { task = typed.text; }
      task += newTaskSuffix(null);
      commit(T.addTask(doc, section, task));
    } else {
      commit(T.insertLines(doc.lines, T.sectionInsertPoint(doc, section), [text]));
    }
  }

  // Convert Markdown and todo.txt lines; leave anything else as written.
  function normalizeImport(text) {
    return text.split(/\r?\n/).map(function (line) {
      let m = /^(\s*)[-*+]\s+\[(.)\]\s?(.*)$/.exec(line);
      if (m) { return m[1] + '[' + m[2] + '] ' + m[3]; }
      m = /^x\s+(?:\d{4}-\d{2}-\d{2}\s+){0,2}(.*)$/.exec(line);
      if (m && !/^\[/.test(line)) { return '[x] ' + todoTxtMarkers(m[1]); }
      m = /^\(([A-Z])\)\s+(?:\d{4}-\d{2}-\d{2}\s+)?(.*)$/.exec(line);
      if (m) { return '[ ] ' + todoTxtMarkers(m[2]) + ' ' + '!'.repeat(Math.max(1, 3 - (m[1].charCodeAt(0) - 65))); }
      return line;
    }).join('\n');
  }

  function todoTxtMarkers(text) {
    return text.replace(/(^|\s)\+([\w.-]+)/g, '$1@@$2').replace(/(^|\s)due:(\d{4}-\d{2}-\d{2})/g, '$1-> $2');
  }

  // ---------- render ----------

  function render() {
    doc = T.parse(state.text);
    if (!state.lanes) { state.lanes = doc.header.lanes && ['state', 'section', 'category'].indexOf(doc.header.lanes) >= 0 ? doc.header.lanes : 'state'; }
    const views = savedViews();
    if (state.view.indexOf('view:') === 0 && !views.some(function (v) { return 'view:' + v.name === state.view; })) { state.view = 'list'; }
    renderTabs(views);
    $('lanesField').hidden = state.view !== 'board';
    $('lanes').value = state.lanes;
    $('hideClosed').checked = state.hideClosed;
    $('mono').checked = state.mono;
    refreshSections();
    const scroll = main.scrollTop;
    main.textContent = '';
    if (state.view === 'board') { main.appendChild(renderBoard()); }
    else if (state.view === 'text') { main.appendChild(renderTextView()); }
    else {
      const list = renderList();
      main.appendChild(list);
      main.scrollTop = scroll;
      if (state.cursor) {
        rerendering = true;
        activateRow(list);
        rerendering = false;
      }
      return;
    }
    main.scrollTop = scroll;
  }

  function renderTabs(views) {
    const tabs = document.querySelector('.tabs');
    tabs.textContent = '';
    const now = new Date();
    const all = T.allTasks(doc);
    const counts = {
      today: all.filter(function (x) { return P.isToday(x, now); }).length,
      planned: all.filter(function (x) { return P.plannedBucket(x, now); }).length,
      important: all.filter(function (x) { return x.priority > 0 && x.status.kind !== 'closed'; }).length,
    };
    const list = [{ key: 'list', name: 'List' }].concat(BUILTIN_VIEWS, views.map(function (v) { return { key: 'view:' + v.name, name: v.name, title: v.query }; }), [{ key: 'board', name: 'Board' }, { key: 'text', name: 'Text' }]);
    list.forEach(function (v) {
      const b = el('button', 'tab', v.name);
      b.type = 'button';
      b.dataset.view = v.key;
      b.setAttribute('role', 'tab');
      b.setAttribute('aria-selected', String(state.view === v.key));
      if (v.title) { b.title = v.title; }
      if (counts[v.key]) { b.appendChild(el('span', 'tab-count', String(counts[v.key]))); }
      tabs.appendChild(b);
    });
  }

  // ---------- reminders ----------

  const notified = new Set();

  function reminderTarget(task) {
    const r = P.tag(task, 'remind');
    if (!r) { return null; }
    let m = /^(\d{4}-\d{2}-\d{2})[T ](\d{1,2}):(\d{2})$/.exec(r);
    if (m) { return new Date(m[1] + 'T' + m[2].padStart(2, '0') + ':' + m[3]); }
    m = /^(\d{1,2}):(\d{2})$/.exec(r);
    if (m) {
      const day = task.due && /^\d{4}-\d{2}-\d{2}$/.test(task.due) ? task.due : P.today();
      return new Date(day + 'T' + m[1].padStart(2, '0') + ':' + m[2]);
    }
    return null;
  }

  function checkReminders() {
    if (!doc) { return; }
    const now = Date.now();
    T.allTasks(doc).forEach(function (task) {
      if (task.status.kind === 'closed') { return; }
      const at = reminderTarget(task);
      if (!at || isNaN(at)) { return; }
      const key = task.title + '|' + at.toISOString();
      // Fire once, within 15 minutes after the time, while the page is open.
      if (now >= at.getTime() && now - at.getTime() < 15 * 60000 && !notified.has(key)) {
        notified.add(key);
        notify(task.title || task.text);
      }
    });
  }

  function notify(text) {
    if (window.Notification && Notification.permission === 'granted') {
      try { new Notification('Todo Text', { body: text }); } catch (e) { /* fall back to the toast */ }
    }
    const toast = $('toast');
    toast.textContent = '⏰ ' + text;
    toast.hidden = false;
    clearTimeout(notify.timer);
    notify.timer = setTimeout(function () { toast.hidden = true; }, 15000);
  }

  // ---------- wiring ----------

  function wire() {
    document.querySelector('.tabs').addEventListener('click', function (e) {
      const t = e.target.closest('.tab');
      if (!t) { return; }
      state.view = t.dataset.view;
      state.cursor = null;
      savePrefs();
      render();
    });
    $('btnBell').addEventListener('click', async function () {
      if (!window.Notification) { notify('This browser has no notifications; reminders show here instead.'); return; }
      const p = await Notification.requestPermission();
      notify(p === 'granted' ? 'Reminders are on while this page is open.' : 'Notifications are blocked; reminders show here instead.');
    });
    $('toast').addEventListener('click', function () { $('toast').hidden = true; });
    setInterval(checkReminders, 20000);
    setTimeout(checkReminders, 1500);
    $('lanes').addEventListener('change', function (e) { state.lanes = e.target.value; savePrefs(); render(); });
    $('filter').addEventListener('input', function (e) { state.filter = e.target.value; render(); });
    $('hideClosed').addEventListener('change', function (e) { state.hideClosed = e.target.checked; savePrefs(); render(); });
    $('quickSection').addEventListener('change', function (e) { state.quickSection = e.target.value; savePrefs(); });
    $('quickText').addEventListener('keydown', function (e) {
      if (e.key === 'Enter') { quickAdd(e.target.value); e.target.value = ''; }
    });
    $('quickText').addEventListener('paste', function (e) {
      const text = (e.clipboardData || window.clipboardData).getData('text');
      if (text.indexOf('\n') < 0) { return; }
      e.preventDefault();
      const lines = normalizeImport(text).split('\n').filter(function (l) { return !T.isBlank(l); });
      commit(T.insertLines(doc.lines, T.sectionInsertPoint(doc, quickSectionNode()), lines));
    });
    main.addEventListener('click', function (e) {
      const chip = e.target.closest('[data-filter]');
      if (chip) {
        state.filter = chip.dataset.filter;
        $('filter').value = state.filter;
        render();
      }
    });
    document.addEventListener('click', function (e) {
      if (!e.target.closest('#statusMenu')) { $('statusMenu').hidden = true; }
    });
    // Ctrl (Cmd on a Mac) held: links and filter chips in the list show the hand, the sign that a click follows them.
    function trackCommand(e) { document.body.classList.toggle('cmd', e.ctrlKey || e.metaKey); }
    document.addEventListener('keydown', trackCommand);
    document.addEventListener('keyup', trackCommand);
    document.addEventListener('mousemove', trackCommand);
    window.addEventListener('blur', function () { document.body.classList.remove('cmd'); });
    document.addEventListener('keydown', function (e) {
      if (e.key === 'Escape') { $('statusMenu').hidden = true; }
      const inField = e.target.closest && e.target.closest('input, textarea, select, button, a, dialog');
      if (inField || !isRowView(state.view)) { return; }
      if ((e.ctrlKey || e.metaKey) && (e.key === 'z' || e.key === 'Z')) { e.preventDefault(); if (e.shiftKey) { redo(); } else { undo(); } }
      else if ((e.ctrlKey || e.metaKey) && (e.key === 'y' || e.key === 'Y')) { e.preventDefault(); redo(); }
      else if (e.key === '/') { e.preventDefault(); $('filter').focus(); }
      else if ((e.key === 'ArrowDown' || e.key === 'ArrowUp' || e.key === 'Enter') && rowOrder.length) {
        e.preventDefault();
        focusRow(e.key === 'ArrowUp' ? rowOrder[rowOrder.length - 1] : rowOrder[0], 0);
      }
    });
    $('mono').addEventListener('change', function (e) { state.mono = e.target.checked; savePrefs(); render(); });

    $('btnOpen').addEventListener('click', openFile);
    $('btnSaveAs').addEventListener('click', saveAs);
    $('fileInput').addEventListener('change', async function (e) {
      const file = e.target.files[0];
      if (!file) { return; }
      state.fileName = file.name;
      $('fileName').textContent = file.name + ' (copy in browser)';
      setText(await file.text());
      e.target.value = '';
    });
    $('btnNew').addEventListener('click', function () {
      if (!confirm('Start a new empty list? The current list stays in its file if you opened one.')) { return; }
      state.fileHandle = null;
      state.fileName = null;
      $('fileName').textContent = 'Browser storage';
      setText('# Inbox\n');
    });
    $('btnPaste').addEventListener('click', function () {
      $('pasteText').value = '';
      $('pasteDialog').showModal();
    });
    $('pasteDialog').addEventListener('close', function () {
      const mode = $('pasteDialog').returnValue;
      const text = normalizeImport($('pasteText').value);
      if (!text.trim() || (mode !== 'append' && mode !== 'replace')) { return; }
      if (mode === 'replace') {
        setText(text);
      } else {
        const lines = doc.lines.slice();
        while (lines.length && T.isBlank(lines[lines.length - 1])) { lines.pop(); }
        commit(lines.concat([''], text.split('\n')));
      }
    });
    $('btnTakeDisk').addEventListener('click', function () {
      $('conflict').hidden = true;
      state.diskText = state.pendingDisk;
      setText(state.pendingDisk);
    });
    $('btnKeepMine').addEventListener('click', function () {
      $('conflict').hidden = true;
      writeNow();
    });
    $('btnReconnect').addEventListener('click', async function () {
      const handle = await loadHandle();
      if (handle && (await ensurePermission(handle))) { await attachHandle(handle); }
    });
    window.addEventListener('focus', pollDisk);
    setInterval(pollDisk, 2000);
  }

  async function init() {
    loadPrefs();
    wire();
    render();
    showSaveState(state.text === SAMPLE ? 'Sample list, saved in this browser' : 'Saved in this browser');
    if (canPickFiles) {
      const handle = await loadHandle();
      if (handle) {
        state.fileName = handle.name;
        if ((await handle.queryPermission({ mode: 'readwrite' })) === 'granted') {
          await attachHandle(handle);
        } else {
          $('btnReconnect').hidden = false;
          $('btnReconnect').textContent = 'Reconnect ' + handle.name;
        }
      }
    }
  }

  init();
})();
