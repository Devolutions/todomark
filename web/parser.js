// Todo Text format: parse a document into a structure and edit it line by line.
// The lines array is the only source of truth: every edit rewrites only the lines it touches.
(function (global) {
  'use strict';

  const BUILTIN_STATUSES = [
    { char: ' ', name: 'todo', kind: 'open' },
    { char: '-', name: 'doing', kind: 'active' },
    { char: 'x', name: 'done', kind: 'closed' },
    { char: '?', name: 'review', kind: 'active' },
    { char: '!', name: 'blocked', kind: 'active' },
    { char: '>', name: 'waiting', kind: 'active' },
    { char: '~', name: 'dropped', kind: 'closed' },
  ];
  // Read-only aliases: accepted when reading, never offered when choosing a status.
  const ALIASES = { X: 'x', '@': '-' };

  // "#Next" reads like "# Next", as in the original Markdown; only a letter may follow the "#"s directly.
  const HEADING_RE = /^(#{1,6})(?:\s+(.*)|(\p{L}.*))$/u;
  const TASK_RE = /^\[(.)\](?:\s(.*)|$)/;
  const MARKER_RE = /(^|\s)([a-z][a-z0-9+.-]*:\/\/\S+|@@[\w.-]+|@[\w.-]+(?:=(?:"[^"]*"|\S+))?|#[A-Za-z][\w.-]*|!{1,3}(?=\s|$)|->\s?\d{4}(?:[-/]W\d{2}|[-/]\d{2}(?:[-/]\d{2})?)?|<-\s?\d{4}[-/]\d{2}[-/]\d{2}|<<\s?\^[A-Za-z0-9]{2,8}(?=\s|$)|~\d+(?:\.\d+)?[mhd](?=\s|$)|\^[A-Za-z0-9]{2,8}(?=\s|$))/gi;

  function splitDocument(text) {
    // One ending for the whole file: the one most of its lines use.
    const crlf = (text.match(/\r\n/g) || []).length;
    const eol = crlf > (text.match(/\n/g) || []).length - crlf ? '\r\n' : '\n';
    return { lines: text.split(/\r\n|\n|\r/), eol };
  }

  function joinDocument(lines, eol) {
    return lines.join(eol || '\n');
  }

  function indentOf(line) {
    let width = 0;
    let i = 0;
    for (; i < line.length; i++) {
      if (line[i] === ' ') { width += 1; }
      else if (line[i] === '\t') { width += 4; }
      else { break; }
    }
    return { width, length: i };
  }

  function isBlank(line) {
    return line.trim() === '';
  }

  function parseHeader(lines) {
    const header = { start: -1, end: 0, statuses: [], lanes: null, archive: null, extra: [] };
    if (lines[0] !== '---') {
      return header;
    }
    for (let i = 1; i < lines.length; i++) {
      if (lines[i] === '---') {
        header.start = 0;
        header.end = i + 1;
        for (let j = 1; j < i; j++) {
          const parts = lines[j].trim().split(/\s+/);
          const key = parts[0];
          if (key === 'status' && parts.length >= 3) {
            // "status ! blocked active": the char may itself be any single symbol.
            const m = /^status\s(.)\s+(\S+)(?:\s+(open|active|closed))?/.exec(lines[j].trim());
            if (m && m[1] !== ' ') {
              header.statuses.push({ char: m[1], name: m[2], kind: m[3] || 'active' });
            }
          } else if (key === 'lanes' && parts[1]) {
            header.lanes = parts[1];
          } else if (key === 'archive' && parts[1]) {
            header.archive = parts.slice(1).join(' ');
          } else if (lines[j].trim() !== '') {
            header.extra.push(lines[j]);
          }
        }
        return header;
      }
    }
    return header;
  }

  function buildStatusTable(header) {
    const table = BUILTIN_STATUSES.map(function (s) { return Object.assign({}, s); });
    header.statuses.forEach(function (s) {
      const existing = table.find(function (t) { return t.char === s.char; });
      if (existing) {
        existing.name = s.name;
        existing.kind = s.kind;
      } else {
        table.push(Object.assign({}, s));
      }
    });
    return table;
  }

  function statusFor(table, char) {
    const key = ALIASES[char] && !table.some(function (t) { return t.char === char; }) ? ALIASES[char] : char;
    const found = table.find(function (t) { return t.char === key; });
    return found || { char: char, name: char, kind: 'active', unknown: true };
  }

  function parseMarkers(text) {
    const markers = [];
    let m;
    MARKER_RE.lastIndex = 0;
    while ((m = MARKER_RE.exec(text)) !== null) {
      const token = m[2];
      const start = m.index + m[1].length;
      const marker = { raw: token, start: start, end: start + token.length };
      if (/^[a-z][a-z0-9+.-]*:\/\//i.test(token)) {
        marker.type = 'link';
        marker.url = token;
      } else if (token.startsWith('@@')) {
        marker.type = 'category';
        marker.name = token.slice(2);
      } else if (token.startsWith('@')) {
        marker.type = 'tag';
        const eq = token.indexOf('=');
        marker.name = eq > 0 ? token.slice(1, eq) : token.slice(1);
        marker.value = eq > 0 ? token.slice(eq + 1).replace(/^"(.*)"$/, '$1') : null;
      } else if (token.startsWith('#')) {
        marker.type = 'person';
        marker.name = token.slice(1);
      } else if (token.startsWith('!')) {
        marker.type = 'priority';
        marker.level = token.length;
      } else if (token.startsWith('<<')) {
        marker.type = 'after';
        marker.name = token.replace(/^<<\s?\^/, '');
      } else if (token.startsWith('<-')) {
        marker.type = 'start';
        marker.value = token.replace(/^<-\s?/, '').replace(/\//g, '-');
      } else if (token.startsWith('~')) {
        marker.type = 'estimate';
        const n = parseFloat(token.slice(1));
        const u = token.slice(-1).toLowerCase();
        // Minutes; a day counts as 8 working hours.
        marker.minutes = Math.round(u === 'm' ? n : u === 'h' ? n * 60 : n * 480);
      } else if (token.startsWith('->')) {
        marker.type = 'due';
        marker.value = token.replace(/^->\s?/, '').replace(/\//g, '-');
      } else if (token.startsWith('^')) {
        marker.type = 'id';
        marker.name = token.slice(1);
      }
      markers.push(marker);
    }
    return markers;
  }

  function titleOf(text, markers) {
    let out = '';
    let pos = 0;
    markers.forEach(function (mk) {
      out += text.slice(pos, mk.start);
      pos = mk.end;
    });
    out += text.slice(pos);
    return out.replace(/\s{2,}/g, ' ').trim();
  }

  function makeTask(lines, index, indent, table) {
    const body = lines[index].slice(indent.length);
    const m = TASK_RE.exec(body);
    const text = m[2] || '';
    const markers = parseMarkers(text);
    const categories = markers.filter(function (x) { return x.type === 'category'; });
    const due = markers.find(function (x) { return x.type === 'due'; });
    const priority = markers.filter(function (x) { return x.type === 'priority'; }).reduce(function (a, x) { return Math.max(a, x.level); }, 0);
    return {
      kind: 'task',
      line: index,
      end: index + 1,
      indent: indent.width,
      char: m[1],
      status: statusFor(table, m[1]),
      text: text,
      title: titleOf(text, markers),
      markers: markers,
      tags: markers.filter(function (x) { return x.type === 'tag'; }),
      people: markers.filter(function (x) { return x.type === 'person'; }),
      links: markers.filter(function (x) { return x.type === 'link'; }),
      category: categories.length ? categories[categories.length - 1].name : null,
      due: due ? due.value : null,
      priority: priority,
      id: (markers.find(function (x) { return x.type === 'id'; }) || {}).name || null,
      start: (markers.find(function (x) { return x.type === 'start'; }) || {}).value || null,
      after: markers.filter(function (x) { return x.type === 'after'; }).map(function (x) { return x.name; }),
      estimate: markers.filter(function (x) { return x.type === 'estimate'; }).reduce(function (a, x) { return a + x.minutes; }, 0),
      props: [],
      children: [],
      notes: [],
      description: [],
      section: null,
      title_group: null,
    };
  }

  function parse(text) {
    const doc = splitDocument(text);
    const lines = doc.lines;
    const header = parseHeader(lines);
    const statuses = buildStatusTable(header);
    const sections = [];
    const tasks = [];
    const nodes = [];
    let headingStack = [];
    let group = null;
    let stack = [];

    for (let i = header.end; i < lines.length; i++) {
      const line = lines[i];
      if (isBlank(line)) {
        stack = [];
        group = null;
        nodes.push({ kind: 'blank', line: i });
        continue;
      }
      const indent = indentOf(line);
      const body = line.slice(indent.length);

      if (indent.width > 0 && stack.length) {
        // Child of the nearest task with a smaller indentation.
        while (stack.length && stack[stack.length - 1].indent >= indent.width) {
          stack.pop();
        }
        const parent = stack[stack.length - 1];
        if (parent) {
          let top = parent;
          while (top.parent) { top = top.parent; }
          top.end = i + 1;
          for (let p = parent; p; p = p.parent) { p.end = Math.max(p.end, i + 1); }
          if (TASK_RE.test(body)) {
            const sub = makeTask(lines, i, indent, statuses);
            sub.parent = parent;
            sub.section = parent.section;
            sub.title_group = parent.title_group;
            parent.children.push(sub);
            stack.push(sub);
          } else if (body.startsWith('>')) {
            const note = body.replace(/^>\s?/, '');
            const nm = /^(\d{4}-\d{2}-\d{2})\s+([^:]+):\s?(.*)$/.exec(note);
            parent.notes.push({ line: i, text: note, date: nm ? nm[1] : null, who: nm ? nm[2] : null, body: nm ? nm[3] : note });
          } else if (/^[A-Za-z][\w.-]*::(\s|$)/.test(body)) {
            const pm = /^([A-Za-z][\w.-]*)::\s?(.*)$/.exec(body);
            parent.props.push({ line: i, name: pm[1], value: pm[2] });
          } else {
            parent.description.push({ line: i, text: body });
          }
          continue;
        }
      }

      const heading = indent.width === 0 ? HEADING_RE.exec(line) : null;
      if (heading) {
        const level = heading[1].length;
        headingStack = headingStack.filter(function (h) { return h.level < level; });
        const section = { kind: 'heading', line: i, level: level, name: (heading[2] !== undefined ? heading[2] : heading[3]).trim(), path: null, parent: headingStack[headingStack.length - 1] || null };
        headingStack.push(section);
        section.path = headingStack.map(function (h) { return h.name; });
        sections.push(section);
        nodes.push(section);
        group = null;
        stack = [];
        continue;
      }

      if (TASK_RE.test(body)) {
        const task = makeTask(lines, i, indent, statuses);
        task.section = headingStack[headingStack.length - 1] || null;
        task.title_group = group;
        tasks.push(task);
        nodes.push(task);
        stack = [task];
        continue;
      }

      const next = lines[i + 1];
      if (indent.width === 0 && next !== undefined && TASK_RE.test(next.trim())) {
        group = { kind: 'title', line: i, name: line.trim(), section: headingStack[headingStack.length - 1] || null };
        nodes.push(group);
      } else {
        nodes.push({ kind: 'text', line: i, text: line });
      }
      stack = [];
    }

    return { lines: lines, eol: doc.eol, header: header, statuses: statuses, sections: sections, tasks: tasks, nodes: nodes };
  }

  function allTasks(doc) {
    const out = [];
    (function walk(list) {
      list.forEach(function (t) { out.push(t); walk(t.children); });
    })(doc.tasks);
    return out;
  }

  // ----- edits: each returns a new lines array -----

  function setStatus(lines, index, char) {
    const out = lines.slice();
    const indent = indentOf(out[index]);
    const body = out[index].slice(indent.length);
    out[index] = out[index].slice(0, indent.length) + '[' + char + ']' + body.slice(3);
    return out;
  }

  function setText(lines, index, text) {
    const out = lines.slice();
    const indent = indentOf(out[index]);
    const body = out[index].slice(indent.length);
    out[index] = out[index].slice(0, indent.length) + body.slice(0, 3) + (text ? ' ' + text : '');
    return out;
  }

  function removeBlock(lines, start, end) {
    const out = lines.slice();
    out.splice(start, end - start);
    // Avoid leaving two blank lines where the block was.
    if (start > 0 && start < out.length && isBlank(out[start - 1]) && isBlank(out[start])) {
      out.splice(start, 1);
    }
    return out;
  }

  // Move lines [start, end) so they sit before line `target` (in the original numbering).
  function moveBlock(lines, start, end, target) {
    if (target >= start && target <= end) {
      return lines.slice();
    }
    const block = lines.slice(start, end);
    const out = lines.slice();
    out.splice(start, end - start);
    const at = target > start ? target - block.length : target;
    out.splice.apply(out, [at, 0].concat(block));
    return out;
  }

  // Index after the last task block of a section (or of the file), before trailing blank lines.
  function sectionInsertPoint(doc, section) {
    const lines = doc.lines;
    let start = section ? section.line + 1 : doc.header.end;
    let stop = lines.length;
    if (section) {
      const following = doc.sections.find(function (s) { return s.line > section.line && s.level <= section.level; });
      if (following) { stop = following.line; }
    } else if (doc.sections.length) {
      // Tasks with no section live before the first heading.
      stop = doc.sections[0].line;
    }
    let point = start;
    for (let i = start; i < stop; i++) {
      if (!isBlank(lines[i]) && !(section === null && HEADING_RE.test(lines[i]))) {
        point = i + 1;
      }
    }
    return point;
  }

  function insertLines(lines, index, newLines) {
    const out = lines.slice();
    out.splice.apply(out, [index, 0].concat(newLines));
    return out;
  }

  function addTask(doc, section, text) {
    const point = sectionInsertPoint(doc, section);
    return insertLines(doc.lines, point, ['[ ] ' + text]);
  }

  function addHeading(doc, name, level) {
    const lines = doc.lines.slice();
    while (lines.length && isBlank(lines[lines.length - 1])) { lines.pop(); }
    if (lines.length) { lines.push(''); }
    lines.push('#'.repeat(level || 1) + ' ' + name);
    lines.push('');
    return lines;
  }

  function ensureSection(doc, name) {
    const found = doc.sections.find(function (s) { return s.name.toLowerCase() === name.toLowerCase(); });
    return found || null;
  }

  function addNote(lines, task, who, text, today) {
    const indent = ' '.repeat(task.indent + 4);
    return insertLines(lines, task.end, [indent + '> ' + today + ' ' + who + ': ' + text]);
  }

  function setCategory(lines, task, name) {
    let text = task.text;
    // Remove every existing category, then append the new one.
    task.markers.filter(function (m) { return m.type === 'category'; }).reverse().forEach(function (m) {
      text = (text.slice(0, m.start) + text.slice(m.end));
    });
    text = text.replace(/\s{2,}/g, ' ').trim();
    if (name) { text = (text ? text + ' ' : '') + '@@' + name; }
    return setText(lines, task.line, text);
  }

  global.TodoText = {
    BUILTIN_STATUSES: BUILTIN_STATUSES,
    parse: parse,
    parseMarkers: parseMarkers,
    allTasks: allTasks,
    joinDocument: joinDocument,
    setStatus: setStatus,
    setText: setText,
    removeBlock: removeBlock,
    moveBlock: moveBlock,
    insertLines: insertLines,
    addTask: addTask,
    addHeading: addHeading,
    ensureSection: ensureSection,
    sectionInsertPoint: sectionInsertPoint,
    addNote: addNote,
    setCategory: setCategory,
    isBlank: isBlank,
  };
})(typeof window !== 'undefined' ? window : globalThis);
