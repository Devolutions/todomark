// Todo Text planning: dates, typed dates, recurrence, reserved tags and view queries (spec draft 0.2).
(function (global) {
  'use strict';

  const T = global.TodoText;
  const DAY_NAMES = ['sunday', 'monday', 'tuesday', 'wednesday', 'thursday', 'friday', 'saturday'];
  const MONTHS = ['jan', 'feb', 'mar', 'apr', 'may', 'jun', 'jul', 'aug', 'sep', 'oct', 'nov', 'dec'];

  // ---------- dates (local calendar days as yyyy-mm-dd) ----------

  function iso(d) {
    return d.getFullYear() + '-' + String(d.getMonth() + 1).padStart(2, '0') + '-' + String(d.getDate()).padStart(2, '0');
  }

  function parseIso(s) {
    const m = /^(\d{4})-(\d{2})-(\d{2})$/.exec(s || '');
    if (!m) { return null; }
    const d = new Date(Number(m[1]), Number(m[2]) - 1, Number(m[3]));
    return d.getMonth() === Number(m[2]) - 1 ? d : null;
  }

  function today(now) {
    return iso(now || new Date());
  }

  function addDays(s, n) {
    const d = parseIso(s);
    d.setDate(d.getDate() + n);
    return iso(d);
  }

  function addMonths(s, n) {
    const d = parseIso(s);
    const day = d.getDate();
    d.setDate(1);
    d.setMonth(d.getMonth() + n);
    const last = new Date(d.getFullYear(), d.getMonth() + 1, 0).getDate();
    d.setDate(Math.min(day, last));
    return iso(d);
  }

  function weekday(s) {
    return parseIso(s).getDay();
  }

  // Next date strictly after `from` that falls on one of `days` (0 = Sunday).
  function nextWeekdayAfter(from, days) {
    let d = addDays(from, 1);
    for (let i = 0; i < 8; i++) {
      if (days.indexOf(weekday(d)) >= 0) { return d; }
      d = addDays(d, 1);
    }
    return d;
  }

  function dayIndex(word) {
    const w = word.toLowerCase();
    return DAY_NAMES.findIndex(function (n) { return n === w || n.slice(0, 3) === w; });
  }

  function monthIndex(word) {
    return MONTHS.indexOf(word.toLowerCase().slice(0, 3));
  }

  // ---------- typed dates ----------

  // Returns { text, due } when the end of the text is a date phrase, else null.
  function typedDate(text, now, weekStart) {
    const base = today(now);
    const ws = weekStart === 'sunday' ? 0 : 1;
    const patterns = [
      [/\s(today|tod)$/i, function () { return base; }],
      [/\s(tomorrow|tmr|tmrw)$/i, function () { return addDays(base, 1); }],
      [/\snext week$/i, function () { return nextWeekdayAfter(base, [ws]); }],
      [/\snext month$/i, function () { return addMonths(base, 1); }],
      [/\sin (\d{1,3}) (day|days|week|weeks|month|months)$/i, function (m) {
        const n = Number(m[1]);
        return /^month/i.test(m[2]) ? addMonths(base, n) : addDays(base, /^week/i.test(m[2]) ? n * 7 : n);
      }],
      [/\s(?:next |on )?(monday|tuesday|wednesday|thursday|friday|saturday|sunday|mon|tue|wed|thu|fri|sat|sun)$/i, function (m) {
        return nextWeekdayAfter(base, [dayIndex(m[1])]);
      }],
      [/\s(\d{1,2}) (jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]*$/i, function (m) { return monthDay(base, monthIndex(m[2]), Number(m[1])); }],
      [/\s(jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]* (\d{1,2})$/i, function (m) { return monthDay(base, monthIndex(m[1]), Number(m[2])); }],
      [/\s(\d{4}-\d{2}-\d{2})$/, function (m) { return parseIso(m[1]) ? m[1] : null; }],
    ];
    for (let i = 0; i < patterns.length; i++) {
      const m = patterns[i][0].exec(' ' + text);
      if (m) {
        const due = patterns[i][1](m);
        if (!due) { return null; }
        const kept = (' ' + text).slice(0, m.index).trim();
        if (!kept) { return null; }
        return { text: kept + ' -> ' + due, due: due };
      }
    }
    return null;
  }

  // The next such day on or after today.
  function monthDay(base, month, day) {
    if (month < 0 || day < 1 || day > 31) { return null; }
    const year = parseIso(base).getFullYear();
    let d = new Date(year, month, day);
    if (d.getMonth() !== month) { return null; }
    if (iso(d) < base) { d = new Date(year + 1, month, day); }
    return iso(d);
  }

  // ---------- reserved tags on a task ----------

  function tag(task, name) {
    const t = task.tags.find(function (x) { return x.name.toLowerCase() === name; });
    return t ? (t.value || '') : null;
  }

  // Set, replace or remove (value null) a tag in a task's text.
  function setTag(text, name, value) {
    const markers = T.parseMarkers(text);
    let out = text;
    markers.filter(function (m) { return m.type === 'tag' && m.name.toLowerCase() === name; }).reverse().forEach(function (m) {
      out = out.slice(0, m.start) + out.slice(m.end);
    });
    out = out.replace(/\s{2,}/g, ' ').trim();
    if (value !== null && value !== undefined) { out = (out ? out + ' ' : '') + '@' + name + '=' + value; }
    return out;
  }

  function setDue(text, due) {
    const markers = T.parseMarkers(text);
    const existing = markers.find(function (m) { return m.type === 'due'; });
    if (existing) { return text.slice(0, existing.start) + '-> ' + due + text.slice(existing.end); }
    return (text ? text + ' ' : '') + '-> ' + due;
  }

  // ---------- recurrence ----------

  function parseRule(rule) {
    const r = (rule || '').toLowerCase().replace(/\s+/g, '');
    if (!r) { return null; }
    if (r === 'day' || r === 'daily') { return { unit: 'day', n: 1 }; }
    if (r === 'weekday' || r === 'weekdays') { return { days: [1, 2, 3, 4, 5] }; }
    if (r === 'week' || r === 'weekly') { return { unit: 'day', n: 7 }; }
    if (r === 'month' || r === 'monthly') { return { unit: 'month', n: 1 }; }
    if (r === 'year' || r === 'yearly') { return { unit: 'month', n: 12 }; }
    let m = /^(\d+)(day|days|d|week|weeks|w|month|months|m|year|years|y)$/.exec(r);
    if (m) {
      const n = Number(m[1]);
      if (/^d/.test(m[2])) { return { unit: 'day', n: n }; }
      if (/^w/.test(m[2])) { return { unit: 'day', n: n * 7 }; }
      if (/^m/.test(m[2])) { return { unit: 'month', n: n }; }
      return { unit: 'month', n: n * 12 };
    }
    const days = r.split(',').map(dayIndex);
    if (days.length && days.every(function (d) { return d >= 0; })) { return { days: days }; }
    return null;
  }

  // Next due date for a recurring task closed today.
  function nextOccurrence(rule, due, now) {
    const parsed = parseRule(rule);
    if (!parsed) { return null; }
    const base = today(now);
    const from = due && due > base ? due : base;
    if (parsed.days) { return nextWeekdayAfter(from, parsed.days); }
    let d = due || base;
    do {
      d = parsed.unit === 'month' ? addMonths(d, parsed.n) : addDays(d, parsed.n);
    } while (d <= from);
    return d;
  }

  // Close a task, honouring @every: returns the new lines array.
  function closeTask(lines, task, closeChar, who, now) {
    const rule = tag(task, 'every');
    if (rule === null || !parseRule(rule)) {
      return T.setStatus(lines, task.line, closeChar);
    }
    const next = nextOccurrence(rule, task.due, now);
    let out = T.setStatus(lines, task.line, ' ');
    // Done for today: it leaves Today until it is planned again.
    out = T.setText(out, task.line, setDue(setTag(task.text, 'day', null), next));
    // Closed subtasks reopen with the parent.
    (function reopen(children) {
      children.forEach(function (c) {
        if (c.status.kind === 'closed') { out = T.setStatus(out, c.line, ' '); }
        reopen(c.children);
      });
    })(task.children);
    const indent = ' '.repeat(task.indent + 4);
    out = T.insertLines(out, task.end, [indent + '> ' + today(now) + ' ' + who + ': done, next ' + next]);
    return out;
  }

  // ---------- planning predicates ----------

  function notStarted(task, now) {
    const start = task.start || tag(task, 'start');
    return !!start && start > today(now);
  }

  // Blocked while any task it waits for (<< ^id) is still open. `byId` maps ids to tasks.
  function blockedBy(task, byId) {
    return (task.after || []).map(function (id) { return byId.get(id); }).filter(function (t) { return t && t.status.kind !== 'closed'; });
  }

  function formatMinutes(min) {
    if (!min) { return ''; }
    const h = Math.floor(min / 60);
    const m = min % 60;
    return (h ? h + 'h' : '') + (m ? (h ? String(m).padStart(2, '0') : m + 'm') : '');
  }

  function isToday(task, now) {
    if (task.status.kind === 'closed' || notStarted(task, now)) { return false; }
    const t = today(now);
    return tag(task, 'day') === t || (!!task.due && /^\d{4}-\d{2}-\d{2}$/.test(task.due) && task.due <= t);
  }

  function plannedBucket(task, now) {
    if (!task.due || task.status.kind === 'closed' || notStarted(task, now)) { return null; }
    const t = today(now);
    const due = /^\d{4}-\d{2}$/.test(task.due) ? task.due + '-28' : task.due;
    if (due < t) { return 'Overdue'; }
    if (due === t) { return 'Today'; }
    if (due === addDays(t, 1)) { return 'Tomorrow'; }
    if (due <= addDays(t, 7)) { return 'Next 7 days'; }
    return 'Later';
  }

  // Candidates for "Plan my day": not already in Today, still open.
  function suggestion(task, now, byId) {
    if (task.status.kind === 'closed' || isToday(task, now) || notStarted(task, now)) { return null; }
    if (byId && blockedBy(task, byId).length) { return null; }
    const t = today(now);
    const day = tag(task, 'day');
    if (day && day < t) { return 'Planned on ' + day + ', not done'; }
    if (task.due && task.due <= addDays(t, 3)) { return 'Due ' + task.due; }
    if (task.priority) { return 'Important'; }
    return null;
  }

  // ---------- view queries ----------

  function parseViews(header) {
    const views = [];
    (header.extra || []).forEach(function (line) {
      const m = /^\s*view\s+(.+?)\s*=\s*(.+)$/.exec(line);
      if (m) { views.push({ name: m[1], query: m[2] }); }
    });
    return views;
  }

  function compileQuery(query, now, sectionOf) {
    const groups = query.split(/\s+\|\s+|\s+\|(?=\S)|(?<=\S)\|\s+/).map(function (g) { return g.trim().split(/\s+/).filter(Boolean); });
    return function (task) {
      return groups.some(function (terms) {
        return terms.every(function (term) {
          const neg = term.length > 1 && term[0] === '-' && !/^-\d/.test(term);
          const ok = matchTerm(neg ? term.slice(1) : term, task, now, sectionOf);
          return neg ? !ok : ok;
        });
      });
    };
  }

  function matchTerm(term, task, now, sectionOf) {
    const t = term.toLowerCase();
    let m = /^\[(.)\]$/.exec(term);
    if (m) { return task.char === m[1] || task.status.char === m[1]; }
    if (t === 'open' || t === 'active' || t === 'closed') { return task.status.kind === t; }
    if (t.startsWith('@@')) { return (task.category || '').toLowerCase() === t.slice(2); }
    if (t.startsWith('@')) {
      const eq = t.indexOf('=');
      const name = eq > 0 ? t.slice(1, eq) : t.slice(1);
      const value = eq > 0 ? t.slice(eq + 1) : null;
      return task.tags.some(function (x) { return x.name.toLowerCase() === name && (value === null || (x.value || '').toLowerCase() === value); });
    }
    if (t.startsWith('#')) { return task.people.some(function (p) { return p.name.toLowerCase() === t.slice(1); }); }
    if (t === '!') { return task.priority > 0; }
    m = /^due(<=|>=|<|>|=)(.+)$/.exec(t);
    if (m) {
      if (!task.due) { return false; }
      let ref = m[2];
      if (ref === 'today') { ref = today(now); }
      else if (/^[+-]\d+$/.test(ref)) { ref = addDays(today(now), Number(ref)); }
      const due = task.due;
      return m[1] === '<=' ? due <= ref : m[1] === '>=' ? due >= ref : m[1] === '<' ? due < ref : m[1] === '>' ? due > ref : due === ref;
    }
    if (t.startsWith('in:')) {
      const name = t.slice(3);
      for (let s = sectionOf(task); s; s = s.parent) { if (s.name.toLowerCase() === name) { return true; } }
      return false;
    }
    return task.text.toLowerCase().indexOf(t) >= 0;
  }

  global.TodoPlanning = {
    iso: iso,
    today: today,
    addDays: addDays,
    typedDate: typedDate,
    tag: tag,
    setTag: setTag,
    setDue: setDue,
    parseRule: parseRule,
    nextOccurrence: nextOccurrence,
    closeTask: closeTask,
    isToday: isToday,
    plannedBucket: plannedBucket,
    suggestion: suggestion,
    notStarted: notStarted,
    blockedBy: blockedBy,
    formatMinutes: formatMinutes,
    parseViews: parseViews,
    compileQuery: compileQuery,
  };
})(typeof window !== 'undefined' ? window : globalThis);
