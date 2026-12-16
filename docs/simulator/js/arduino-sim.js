/**
 * In-Browser Arduino C++ (Subset) Compiler & Cooperative FreeRTOS Simulator
 *
 * Pipeline: preprocessor -> tokenizer -> parser -> typed JS code generator ->
 * cooperative task scheduler with ESP32 GPIO/LEDC/Serial/Queue emulation.
 */
// ==================== ARDUINO C++ (SUBSET) COMPILER ====================
// preprocessor -> tokenizer -> parser -> typed JS generator -> cooperative scheduler
window.ArduinoSim = (() => {
  class CErr extends Error { constructor(msg, line) { super(line ? `L${line}: ${msg}` : msg); this.line = line; } }
  const fail = (m, l) => { throw new CErr(m, l); };

  // ---------- tokenizer + preprocessor ----------
  const PUNCT = ['<<=','>>=','...','->*','::','->','++','--','<<','>>','<=','>=','==','!=','&&','||','+=','-=','*=','/=','%=','&=','|=','^=',
    '{','}','(',')','[',']',';',',','.','?',':','+','-','*','/','%','=','<','>','!','~','&','|','^','#'];
  function lexLine(s, line, out) {
    let i = 0;
    while (i < s.length) {
      const c = s[i];
      if (/\s/.test(c)) { i++; continue; }
      let m;
      const rest = s.slice(i);
      if ((m = rest.match(/^[A-Za-z_]\w*/))) out.push({ t: 'id', v: m[0], line });
      else if ((m = rest.match(/^(?:0[xX][0-9a-fA-F']+|0[bB][01']+|(?:\d[\d']*(?:\.\d*)?|\.\d+)(?:[eE][+-]?\d+)?)[uUlLfF]*/))) out.push({ t: 'num', v: m[0], line });
      else if ((m = rest.match(/^"(?:\\.|[^"\\])*"/))) out.push({ t: 'str', v: m[0].slice(1, -1), line });
      else if ((m = rest.match(/^'(?:\\.|[^'\\])+'/))) out.push({ t: 'chr', v: m[0].slice(1, -1), line });
      else {
        const p = PUNCT.find((x) => rest.startsWith(x));
        if (!p) fail(`Unknown character '${c}'`, line);
        m = [p]; out.push({ t: 'p', v: p, line });
      }
      i += m[0].length;
    }
  }
  function stripComments(src) {
    return src.replace(/"(?:\\.|[^"\\\n])*"|'(?:\\.|[^'\\\n])*'|\/\/[^\n]*|\/\*[\s\S]*?\*\//g,
      (m) => (m[0] === '/' ? m.replace(/[^\n]/g, ' ') : m));
  }
  function preprocess(src) {
    const lines = stripComments(src.replace(/\r/g, '')).split('\n');
    const macros = new Map();
    for (const [k, v] of [['ESP32', '1'], ['ARDUINO', '10819'], ['ARDUINO_ARCH_ESP32', '1']]) {
      const body = []; lexLine(v, 0, body); macros.set(k, { body });
    }
    const out = [];
    let pending = [];
    const stack = [];
    const active = () => stack.every((f) => f.on);
    const flush = () => { for (const t of expand(pending, macros, new Set())) out.push(t); pending = []; };
    for (let i = 0; i < lines.length; i++) {
      const lineNo = i + 1;
      let s = lines[i];
      if (!/^\s*#/.test(s)) { if (active()) lexLine(s, lineNo, pending); continue; }
      while (s.endsWith('\\') && i + 1 < lines.length) s = s.slice(0, -1) + ' ' + lines[++i];
      flush();
      const [, dir = '', arg = ''] = s.match(/^\s*#\s*(\w*)\s*(.*)$/) || [];
      if (dir === 'ifdef' || dir === 'ifndef' || dir === 'if') {
        const on = active() && (dir === 'if' ? evalCond(arg, macros, lineNo) : macros.has(arg.trim()) === (dir === 'ifdef'));
        stack.push({ on, done: on });
      } else if (dir === 'elif' || dir === 'else') {
        const f = stack.pop() || fail('#else without #if', lineNo);
        const parent = active();
        const on = parent && !f.done && (dir === 'else' || evalCond(arg, macros, lineNo));
        stack.push({ on, done: f.done || on });
      } else if (dir === 'endif') {
        if (!stack.pop()) fail('Unexpected #endif', lineNo);
      } else if (!active()) {
        continue;
      } else if (dir === 'define') {
        const m = arg.match(/^([A-Za-z_]\w*)(\(([^)]*)\))?\s*(.*)$/) || fail('Bad #define', lineNo);
        const body = []; lexLine(m[4], lineNo, body);
        macros.set(m[1], { params: m[2] ? m[3].split(',').map((x) => x.trim()).filter(Boolean) : null, body });
      } else if (dir === 'undef') macros.delete(arg.trim());
      else if (dir === 'error') fail(`#error ${arg}`, lineNo);
    }
    flush();
    if (stack.length) fail('Missing #endif');
    out.push({ t: 'eof', v: '<end of file>', line: lines.length });
    return out;
  }
  function expand(toks, macros, busy) {
    const out = [];
    for (let i = 0; i < toks.length; i++) {
      const tk = toks[i];
      const mac = tk.t === 'id' && !busy.has(tk.v) && macros.get(tk.v);
      if (!mac) { out.push(tk); continue; }
      let body = mac.body;
      if (mac.params) {
        if (!toks[i + 1] || toks[i + 1].v !== '(') { out.push(tk); continue; }
        const args = [[]];
        let depth = 0, j = i + 1;
        for (; j < toks.length; j++) {
          const v = toks[j].v;
          if (toks[j].t === 'p' && v === '(') { if (depth++ === 0) continue; }
          else if (toks[j].t === 'p' && v === ')') { if (--depth === 0) break; }
          else if (v === ',' && depth === 1) { args.push([]); continue; }
          args[args.length - 1].push(toks[j]);
        }
        if (depth !== 0) fail(`Unbalanced parentheses in macro ${tk.v}`, tk.line);
        body = [];
        for (const b of mac.body) {
          const k = mac.params.indexOf(b.v);
          if (b.t === 'id' && k >= 0) body.push(...expand(args[k] || [], macros, busy));
          else body.push(b);
        }
        i = j;
      }
      const inner = new Set(busy).add(tk.v);
      for (const t of expand(body.map((b) => ({ ...b, line: tk.line })), macros, inner)) out.push(t);
    }
    return out;
  }
  function evalCond(expr, macros, line) {
    const e = expr.replace(/defined\s*\(\s*(\w+)\s*\)|defined\s+(\w+)/g, (_, a, b) => (macros.has(a || b) ? '1' : '0'));
    const toks = []; lexLine(e, line, toks);
    const js = expand(toks, macros, new Set()).map((t) => (t.t === 'id' ? '0' : t.t === 'num' ? t.v.replace(/[uUlL]+$/, '') : t.v)).join(' ');
    if (!/^[\d\sxXa-fA-F()+\-*/%<>=!&|^~.]*$/.test(js)) fail('Unsupported #if condition', line);
    try { return Boolean(Function(`return (${js});`)()); } catch { return fail('Bad #if condition', line); }
  }

  // ---------- types ----------
  const I = (b, s, ch) => ({ k: 'int', b, s, ch });
  const FLOAT = { k: 'float' }, BOOL = { k: 'bool' }, VOID = { k: 'void' }, STR = { k: 'str' }, ANY = { k: 'any' };
  const INT = I(32, true), UINT = I(32, false), CHAR = I(8, true, true);
  const BASE_TYPES = {
    void: VOID, bool: BOOL, boolean: BOOL, float: FLOAT, double: FLOAT, float_t: FLOAT, String: STR, string: STR,
    char: CHAR, int: INT, short: I(16, true), long: INT, byte: I(8, false), word: I(16, false),
    int8_t: I(8, true), uint8_t: I(8, false), int16_t: I(16, true), uint16_t: I(16, false),
    int32_t: INT, uint32_t: UINT, int64_t: I(64, true), uint64_t: I(64, false), size_t: UINT, ssize_t: INT,
    TickType_t: UINT, BaseType_t: INT, UBaseType_t: UINT,
    QueueHandle_t: ANY, TaskHandle_t: ANY, SemaphoreHandle_t: ANY, portMUX_TYPE: ANY, hw_timer_t: ANY
  };
  const QUALS = new Set(['const', 'static', 'constexpr', 'volatile', 'inline', 'extern', 'register', 'mutable', 'virtual', 'explicit', 'friend', 'IRAM_ATTR', 'PROGMEM', 'DRAM_ATTR', 'RTC_DATA_ATTR', 'typename']);
  const SIZEWORDS = new Set(['unsigned', 'signed', 'long', 'short']);
  const LIB_RE = /^(BLE|WiFi|Esp|ESP|esp_|nvs_|Preferences$|Wire$|SPI$|EEPROM$|ArduinoOTA$|ps2x|PS4|PS3|Dabble|BluetoothSerial|BT)/;
  const HOST_STUBS = new Set(['initBLE', 'bleMonitorTask']);

  // ---------- parser ----------
  function parse(toks) {
    let p = 0;
    const types = new Set([...Object.keys(BASE_TYPES), 'auto', 'ControlCmd', 'Servo']);
    for (let i = 0; i < toks.length - 1; i++) {
      const v = toks[i].v;
      if ((v === 'struct' || v === 'class' || v === 'union') && toks[i + 1].t === 'id') types.add(toks[i + 1].v);
      if (v === 'enum') { const n = toks[i + 1].v === 'class' ? toks[i + 2] : toks[i + 1]; if (n.t === 'id') types.add(n.v); }
    }
    const enums = new Set(), typedefs = new Map();
    const peek = (o = 0) => toks[Math.min(p + o, toks.length - 1)];
    const next = () => toks[Math.min(p++, toks.length - 1)];
    const is = (v, o = 0) => peek(o).v === v && (peek(o).t === 'p' || peek(o).t === 'id');
    const eat = (v) => (is(v) ? (p++, true) : false);
    const expect = (v) => {
      if (is(v)) return next();
      const prev = toks[Math.max(0, p - 1)];
      return fail(`Expected '${v}' before '${peek().v}'`, v === ';' ? prev.line : peek().line);
    };
    const ident = () => (peek().t === 'id' ? next().v : fail(`Expected a name, got '${peek().v}'`, peek().line));

    function looksLikeDecl() {
      let o = 0;
      while (QUALS.has(peek(o).v) && peek(o).v !== 'typename') return true;
      const t = peek(o);
      if (t.t !== 'id') return false;
      if (['struct', 'enum', 'class', 'union', 'typedef', 'using', 'auto'].includes(t.v)) return true;
      if (SIZEWORDS.has(t.v)) return true;
      if (t.v === 'std' && is('::', 1)) return true;
      if (types.has(t.v)) return !is('(', 1) && !is('.', 1) && !(is('::', 1) && !(peek(2).t === 'id' && (peek(3).t === 'id' || is('*', 3))));
      // unknown library type:  Foo bar;  /  Foo* bar = ...
      if (peek(1).t === 'id') return !['return', 'delete', 'new', 'else', 'case', 'goto', 'sizeof'].includes(t.v);
      if (LIB_RE.test(t.v) && is('*', 1) && peek(2).t === 'id') return true;
      return false;
    }

    function templateArgs() {
      const args = [];
      expect('<');
      while (!is('>') && !is('>>')) {
        if (peek().t === 'num' || (peek().t === 'id' && !types.has(peek().v) && peek().v !== 'std' && !SIZEWORDS.has(peek().v))) args.push(ternary());
        else args.push(typeName());
        if (!eat(',')) break;
      }
      if (is('>>')) { toks.splice(p, 1, { t: 'p', v: '>', line: peek().line }, { t: 'p', v: '>', line: peek().line }); }
      expect('>');
      return args;
    }

    function typeName() {
      const q = {};
      while (QUALS.has(peek().v)) q[next().v] = true;
      let type = null;
      if (is('struct') || is('class') || is('enum') || is('union')) {
        next(); eat('class');
        const n = ident();
        type = enums.has(n) ? INT : { k: 'struct', n };
      } else if (SIZEWORDS.has(peek().v)) {
        const words = [];
        while (SIZEWORDS.has(peek().v) || QUALS.has(peek().v)) words.push(next().v);
        let base = null;
        if (is('int') || is('char') || is('double')) base = next().v;
        const s = !words.includes('unsigned');
        if (base === 'char') type = I(8, s, true);
        else if (base === 'double') type = FLOAT;
        else if (words.includes('short')) type = I(16, s);
        else type = I(words.filter((w) => w === 'long').length > 1 ? 64 : 32, s);
      } else {
        if (is('std') && is('::', 1)) p += 2;
        let n = ident();
        while (eat('::')) n = ident();
        if ((n === 'atomic' || n === 'vector' || n === 'array') && is('<')) {
          const a = templateArgs();
          if (n === 'atomic') type = { k: 'atomic', of: a[0] };
          else if (n === 'vector') type = { k: 'vec', of: a[0] };
          else type = { k: 'arr', of: a[0], dims: [a[1]] };
        } else if (n.startsWith('atomic_')) type = { k: 'atomic', of: BASE_TYPES[n.slice(7)] || INT };
        else if (n === 'auto') type = { k: 'auto' };
        else if (typedefs.has(n)) type = typedefs.get(n);
        else if (BASE_TYPES[n]) type = BASE_TYPES[n];
        else if (enums.has(n)) type = INT;
        else { type = { k: 'struct', n }; if (is('<')) templateArgs(); }
      }
      while (QUALS.has(peek().v)) q[next().v] = true;
      return Object.assign({}, type, { q });
    }

    function pointerSuffix(base) {
      let t = base, ref = false;
      for (;;) {
        if (eat('*')) t = { k: 'ptr', to: t, q: base.q };
        else if (eat('&') || eat('&&')) ref = true;
        else if (QUALS.has(peek().v)) next();
        else break;
      }
      return { t, ref };
    }

    function initializer() {
      if (is('{')) {
        const line = next().line, items = [];
        while (!is('}')) {
          if (eat('.')) { const name = ident(); expect('='); items.push({ k: 'desig', name, e: initializer() }); }
          else items.push(initializer());
          if (!eat(',')) break;
        }
        expect('}');
        return { k: 'list', items, line };
      }
      return assignment();
    }

    function declarators(base, first) {
      const list = [];
      let d = first;
      for (;;) {
        if (!d) { const s = pointerSuffix(base); const line = peek().line; d = { ...s, name: ident(), line }; }
        let t = d.t;
        const dims = [];
        while (eat('[')) { dims.push(is(']') ? null : ternary()); expect(']'); }
        if (dims.length) t = { k: 'arr', of: t, dims, q: base.q };
        while (QUALS.has(peek().v)) next();
        let init = null, ctor = null;
        if (eat('=')) init = initializer();
        else if (is('{')) init = initializer();
        else if (is('(')) { next(); ctor = args(')'); }
        list.push({ name: d.name, type: t, ref: d.ref, init, ctor, line: d.line });
        d = null;
        if (!eat(',')) break;
      }
      expect(';');
      return { k: 'var', list, q: base.q || {}, line: list[0].line };
    }

    function args(close) {
      const a = [];
      while (!is(close)) { a.push(initializer()); if (!eat(',')) break; }
      expect(close);
      return a;
    }

    function params() {
      const list = [];
      expect('(');
      while (!is(')')) {
        if (eat('...')) break;
        if (is('void') && is(')', 1)) { next(); break; }
        const base = typeName();
        const s = pointerSuffix(base);
        let name = peek().t === 'id' ? next().v : `__unused${list.length}`;
        let t = s.t;
        while (eat('[')) { if (!is(']')) ternary(); expect(']'); t = { k: 'arr', of: t, dims: [null] }; }
        const def = eat('=') ? initializer() : null;
        list.push({ name, type: t, ref: s.ref, def });
        if (!eat(',')) break;
      }
      expect(')');
      return list;
    }

    function funcRest(name, ret, line, q, owner) {
      const ps = params();
      while (is('const') || is('override') || is('final') || is('noexcept') || is('IRAM_ATTR')) next();
      const inits = [];
      if (eat(':')) {
        do {
          const n = ident();
          const close = is('{') ? '}' : ')';
          next();
          inits.push({ name: n, args: args(close) });
        } while (eat(','));
      }
      let body = null, endLine = line;
      if (is('{')) { body = block(); endLine = body.endLine; }
      else { if (eat('=')) next(); expect(';'); }
      return { k: 'func', name, ret, params: ps, body, line, endLine, inits, owner, q: q || {} };
    }

    function structDecl() {
      const line = next().line; // struct | class | union
      const name = peek().t === 'id' ? next().v : `__Anon${p}`;
      types.add(name);
      while (is('final')) next();
      let base = null;
      if (eat(':')) {
        do { while (is('public') || is('private') || is('protected') || is('virtual')) next(); let b = ident(); while (eat('::')) b = ident(); base = base || b; } while (eat(','));
      }
      const s = { k: 'struct', name, base, fields: [], methods: [], line, endLine: line };
      if (!is('{')) return s;
      next();
      while (!is('}')) {
        if ((is('public') || is('private') || is('protected')) && is(':', 1)) { p += 2; continue; }
        if (eat(';')) continue;
        if (is('enum')) { s.inner = s.inner || []; s.inner.push(enumDecl()); expect(';'); continue; }
        const start = peek().line;
        while (is('virtual') || is('explicit') || is('inline')) next();
        if (is(name) && is('(', 1)) { next(); s.methods.push(funcRest('__ctor', VOID, start, {}, name)); continue; }
        if (is('~')) { next(); next(); funcRest('__dtor', VOID, start, {}, name); continue; }
        const base2 = typeName();
        const sfx = pointerSuffix(base2);
        const nLine = peek().line;
        const n = ident();
        if (n === 'operator') fail('Operator overloading is not supported', nLine);
        if (is('(')) s.methods.push(funcRest(n, sfx.t, start, base2.q, name));
        else s.fields.push(...declarators(base2, { ...sfx, name: n, line: nLine }).list.map((f) => ({ ...f, isStatic: !!(base2.q && base2.q.static) })));
      }
      s.endLine = next().line;
      return s;
    }

    function enumDecl() {
      const line = next().line;
      const scoped = eat('class') || eat('struct');
      const name = peek().t === 'id' ? next().v : null;
      if (name) { enums.add(name); types.add(name); }
      if (eat(':')) typeName();
      const items = [];
      if (eat('{')) {
        while (!is('}')) {
          const n = ident();
          items.push({ name: n, e: eat('=') ? ternary() : null });
          if (!eat(',')) break;
        }
        expect('}');
      }
      return { k: 'enum', name, scoped, items, line };
    }

    function declaration(top) {
      const line = peek().line;
      if (eat('using')) {
        if (eat('namespace')) { while (!eat(';')) next(); return { k: 'empty' }; }
        const n = ident(); expect('='); const t = typeName(); typedefs.set(n, pointerSuffix(t).t); types.add(n); expect(';');
        return { k: 'empty' };
      }
      if (eat('typedef')) {
        if ((is('struct') && (is('{', 1) || is('{', 2))) || (is('enum') && (is('{', 1) || is('{', 2)))) {
          const d = is('enum') ? enumDecl() : structDecl();
          const alias = ident(); types.add(alias); expect(';');
          if (d.k === 'enum') { enums.add(alias); return d; }
          d.name = alias; return d;
        }
        const t = typeName(), s = pointerSuffix(t);
        if (eat('(')) { expect('*'); const n = ident(); types.add(n); typedefs.set(n, ANY); while (!eat(';')) next(); return { k: 'empty' }; }
        const n = ident(); types.add(n); typedefs.set(n, s.t); expect(';');
        return { k: 'empty' };
      }
      if (is('enum') && (is('{', 1) || is('{', 2) || is(':', 2) || is('class', 1))) {
        const e = enumDecl();
        if (!is(';')) { const d = declarators(INT); return { k: 'multi', list: [e, d] }; }
        next(); return e;
      }
      if ((is('struct') || is('class') || is('union')) && (is('{', 1) || is('{', 2) || is(':', 2) || is(';', 2))) {
        const s = structDecl();
        if (peek().t === 'id' || is('*')) { const d = declarators({ k: 'struct', n: s.name, q: {} }); return { k: 'multi', list: [s, d] }; }
        expect(';');
        return s;
      }
      const base = typeName();
      if (eat(';')) return { k: 'empty' };
      const s = pointerSuffix(base);
      const nLine = peek().line;
      let name = ident(), owner = null;
      while (eat('::')) { owner = name; name = eat('~') ? '__dtor' + ident() : ident(); if (name === owner) name = '__ctor'; }
      if (is('(') && (top || owner)) {
        // distinguish function definition from object construction:  Servo s(1);
        const a = peek(1);
        const isCtorCall = a.t === 'num' || a.t === 'str' || a.t === 'chr' || (a.t === 'id' && !types.has(a.v) && !QUALS.has(a.v) && !SIZEWORDS.has(a.v) && a.v !== 'std' && (is(',', 2) || is(')', 2)) && !is('{', 3));
        if (!isCtorCall) return funcRest(name, s.t, line, base.q, owner);
      }
      if (owner) { const d = declarators(base, { ...s, name, line: nLine }); d.owner = owner; return d; }
      return declarators(base, { ...s, name, line: nLine });
    }

    function block() {
      const line = expect('{').line, body = [];
      while (!is('}')) {
        if (peek().t === 'eof') fail("Missing '}'", line);
        body.push(statement());
      }
      return { k: 'block', body, line, endLine: next().line };
    }

    function paren() { expect('('); const e = expression(); expect(')'); return e; }

    function statement() {
      const t = peek(), line = t.line;
      if (is('{')) return block();
      if (eat(';')) return { k: 'empty', line };
      if (t.t === 'id') {
        switch (t.v) {
          case 'if': {
            next(); eat('constexpr');
            const c = paren(), a = statement();
            return { k: 'if', c, a, b: eat('else') ? statement() : null, line };
          }
          case 'while': { next(); const c = paren(); return { k: 'while', c, body: statement(), line }; }
          case 'do': {
            next(); const body = statement(); expect('while'); const c = paren(); expect(';');
            return { k: 'do', c, body, line };
          }
          case 'for': {
            next(); expect('(');
            let init = null;
            if (!is(';')) {
              if (looksLikeDecl()) {
                const base = typeName(), s = pointerSuffix(base), nl = peek().line, n = ident();
                if (eat(':')) {
                  const range = expression(); expect(')');
                  return { k: 'range', name: n, type: s.t, ref: s.ref, range, body: statement(), line };
                }
                init = declarators(base, { ...s, name: n, line: nl });
              } else { init = { k: 'expr', e: expression(), line }; expect(';'); }
            } else next();
            const c = is(';') ? null : expression(); expect(';');
            const step = is(')') ? null : expression(); expect(')');
            return { k: 'for', init, c, step, body: statement(), line };
          }
          case 'switch': {
            next(); const c = paren(); expect('{');
            const cases = [];
            while (!eat('}')) {
              if (eat('case')) { cases.push({ test: ternary(), body: [] }); expect(':'); }
              else if (eat('default')) { cases.push({ test: null, body: [] }); expect(':'); }
              else if (cases.length) cases[cases.length - 1].body.push(statement());
              else fail("Expected 'case' in switch", peek().line);
            }
            return { k: 'switch', c, cases, line };
          }
          case 'return': { next(); const e = is(';') ? null : initializer(); expect(';'); return { k: 'return', e, line }; }
          case 'break': next(); expect(';'); return { k: 'break', line };
          case 'continue': next(); expect(';'); return { k: 'continue', line };
          case 'goto': return fail('goto is not supported', line);
          case 'try': return fail('try/catch is not supported', line);
          default: break;
        }
        if (looksLikeDecl()) return declaration(false);
      }
      const e = expression();
      expect(';');
      return { k: 'expr', e, line };
    }

    // expressions
    function expression() {
      let e = assignment();
      while (is(',')) { const line = next().line; e = { k: 'comma', a: e, b: assignment(), line }; }
      return e;
    }
    function assignment() {
      const left = ternary();
      const t = peek();
      if (t.t === 'p' && ['=', '+=', '-=', '*=', '/=', '%=', '&=', '|=', '^=', '<<=', '>>='].includes(t.v)) {
        next();
        return { k: 'assign', op: t.v, a: left, b: initializer(), line: t.line };
      }
      return left;
    }
    function ternary() {
      const c = binary(0);
      if (!is('?')) return c;
      const line = next().line;
      const a = assignment(); expect(':');
      return { k: 'cond', c, a, b: assignment(), line };
    }
    const LEVELS = [['||', 'or'], ['&&', 'and'], ['|', 'bitor'], ['^', 'xor'], ['&', 'bitand'], ['==', '!='], ['<', '>', '<=', '>='], ['<<', '>>'], ['+', '-'], ['*', '/', '%']];
    const ALT = { or: '||', and: '&&', bitor: '|', xor: '^', bitand: '&' };
    function binary(level) {
      if (level === LEVELS.length) return unary();
      let e = binary(level + 1);
      while (LEVELS[level].includes(peek().v) && (peek().t === 'p' || peek().t === 'id')) {
        const t = next();
        e = { k: 'bin', op: ALT[t.v] || t.v, a: e, b: binary(level + 1), line: t.line };
      }
      return e;
    }
    const isTypeStart = (o) => {
      const t = peek(o);
      return t.t === 'id' && (types.has(t.v) || SIZEWORDS.has(t.v) || t.v === 'const' || t.v === 'struct' || (t.v === 'std' && is('::', o + 1)));
    };
    function unary() {
      const t = peek(), line = t.line;
      if (t.t === 'p' && ['!', '~', '-', '+', '*', '&'].includes(t.v)) { next(); return { k: 'un', op: t.v, a: unary(), line }; }
      if (t.v === 'not') { next(); return { k: 'un', op: '!', a: unary(), line }; }
      if (is('++') || is('--')) { const op = next().v; return { k: 'incdec', op, pre: true, a: unary(), line }; }
      if (is('sizeof')) {
        next();
        if (is('(') && isTypeStart(1)) { next(); const ty = pointerSuffix(typeName()).t; expect(')'); return { k: 'sizeof', type: ty, line }; }
        return { k: 'sizeof', e: unary(), line };
      }
      if (is('new')) {
        next();
        const ty = typeName();
        const s = pointerSuffix(ty);
        if (eat('[')) { const n = expression(); expect(']'); return { k: 'newarr', type: s.t, n, line }; }
        let a = [];
        if (eat('(')) a = args(')'); else if (eat('{')) a = args('}');
        return { k: 'new', type: s.t, args: a, line };
      }
      if (is('delete')) { next(); if (eat('[')) expect(']'); unary(); return { k: 'num', v: 0, type: VOID, line }; }
      if (is('(') && isTypeStart(1)) {
        const save = p;
        next();
        const ty = pointerSuffix(typeName()).t;
        if (eat(')')) {
          const n = peek();
          if (!(n.t === 'p' && !['(', '-', '+', '!', '~', '&', '*', '{'].includes(n.v))) return { k: 'cast', type: ty, a: unary(), line };
        }
        p = save;
      }
      return postfix();
    }
    function postfix() {
      let e = primary();
      for (;;) {
        const t = peek();
        if (is('(')) { next(); e = { k: 'call', f: e, args: args(')'), line: t.line }; }
        else if (is('[')) { next(); const i = expression(); expect(']'); e = { k: 'index', a: e, i, line: t.line }; }
        else if (is('.') || is('->')) { next(); e = { k: 'member', a: e, name: ident(), arrow: t.v === '->', line: t.line }; }
        else if (is('++') || is('--')) { next(); e = { k: 'incdec', op: t.v, pre: false, a: e, line: t.line }; }
        else return e;
      }
    }
    function lambda() {
      const line = peek().line;
      expect('['); while (!eat(']')) next();
      const ps = is('(') ? params() : [];
      while (is('mutable') || is('noexcept')) next();
      let ret = { k: 'auto' };
      if (eat('->')) ret = pointerSuffix(typeName()).t;
      return { k: 'lambda', params: ps, ret, body: block(), line };
    }
    function primary() {
      const t = peek(), line = t.line;
      if (t.t === 'num') {
        next();
        const hex = /^0[xXbB]/.test(t.v);
        const raw = t.v.replace(/'/g, '').replace(hex ? /[uUlL]+$/ : /[uUlLfF]+$/, '');
        const isF = !hex && (/[.eE]/.test(raw) || /[fF]$/.test(t.v));
        let v = Number(raw);
        if (!hex && !isF && /^0\d/.test(raw)) v = parseInt(raw, 8);
        return { k: 'num', v, type: isF ? FLOAT : /[uU]/.test(t.v) ? UINT : INT, line };
      }
      const unesc = (s) => s.replace(/\\(x[0-9a-fA-F]{1,2}|.)/g, (_, c) => (c[0] === 'x' && c.length > 1 ? String.fromCharCode(parseInt(c.slice(1), 16)) : ({ n: '\n', t: '\t', r: '\r', 0: '\0' }[c] ?? c)));
      if (t.t === 'str') {
        let s = '';
        while (peek().t === 'str') s += unesc(next().v);
        return { k: 'str', v: s, line };
      }
      if (t.t === 'chr') { next(); return { k: 'num', v: unesc(t.v).charCodeAt(0), type: CHAR, line }; }
      if (is('(')) { next(); const e = expression(); expect(')'); return { k: 'paren', e, line }; }
      if (is('{')) return initializer();
      if (is('[')) return lambda();
      if (t.t === 'id') {
        if (/^(static|reinterpret|const|dynamic)_cast$/.test(t.v)) {
          next(); expect('<'); const ty = pointerSuffix(typeName()).t; expect('>');
          return { k: 'cast', type: ty, a: paren(), line };
        }
        if (t.v === 'true' || t.v === 'false') { next(); return { k: 'bool', v: t.v === 'true', line }; }
        if (t.v === 'nullptr' || t.v === 'NULL') { next(); return { k: 'null', line }; }
        // functional cast: int(x), float(y)
        if ((BASE_TYPES[t.v] || SIZEWORDS.has(t.v)) && !is('::', 1)) {
          const ty = typeName();
          if (is('(') || is('{')) { const close = next().v === '(' ? ')' : '}'; const a = args(close); return ty.k === 'str' ? { k: 'mkstr', args: a, line } : { k: 'cast', type: ty, a: a[0] || { k: 'num', v: 0, type: INT, line }, line }; }
          return fail(`Unexpected type '${t.v}'`, line);
        }
        next();
        let name = t.v;
        const path = [name];
        while (eat('::')) path.push(ident());
        if (path[0] === 'std') path.shift();
        if (path.length > 1) return { k: 'scoped', path, line };
        if (types.has(path[0]) && is('{')) { next(); return { k: 'construct', n: path[0], list: true, args: args('}'), line }; }
        return { k: 'id', name: path[0], line };
      }
      return fail(`Unexpected '${t.v}'`, line);
    }

    const program = [];
    let nsDepth = 0;
    while (peek().t !== 'eof') {
      if (eat(';')) continue;
      if (is('namespace')) { next(); if (peek().t === 'id') next(); expect('{'); nsDepth++; continue; }
      if (nsDepth && eat('}')) { nsDepth--; continue; }
      if (is('extern') && peek(1).t === 'str') { p += 2; if (eat('{')) nsDepth++; continue; }
      if (is('template')) fail('Custom templates are not supported', peek().line);
      if (peek().t !== 'id') fail(`Unexpected '${peek().v}'`, peek().line);
      program.push(declaration(true));
    }
    return program;
  }

  // ---------- code generator ----------
  const JS_RESERVED = new Set('arguments await break case catch class const continue debugger default delete do else enum eval export extends false finally for function if implements import in instanceof interface let new null package private protected public return static super switch this throw true try typeof var void while with yield constructor prototype __proto__ Math Array Object Number String Boolean Symbol undefined NaN Infinity'.split(' '));
  const J = (n) => (JS_RESERVED.has(n) ? n + '$' : n);

  const F_FLOAT = 'sqrt sqrtf pow powf log logf log10 log10f exp expf sin sinf cos cosf tan tanf asin asinf acos acosf atan atanf atan2 atan2f hypot hypotf fmod fmodf fabs fabsf floor floorf ceil ceilf round roundf trunc truncf radians degrees atof fmin fminf fmax fmaxf'.split(' ');
  const BUILTIN_RET = {
    millis: UINT, micros: UINT, xTaskGetTickCount: UINT, pdMS_TO_TICKS: UINT, digitalRead: INT, analogRead: INT, random: INT, map: INT, lround: INT, lroundf: INT,
    isnan: BOOL, isinf: BOOL, isDigit: BOOL, isAlpha: BOOL, isSpace: BOOL, atoi: INT, atol: INT, strlen: UINT, strcmp: INT, strncmp: INT, pulseIn: UINT, touchRead: INT,
    xQueueReceive: INT, xQueueSend: INT, xQueueOverwrite: INT, xQueuePeek: INT, F: STR, bitRead: INT, lowByte: I(8, false), highByte: I(8, false)
  };
  for (const f of F_FLOAT) BUILTIN_RET[f] = FLOAT;
  const GENERIC_FN = new Set(['abs', 'max', 'min', 'constrain', 'sq']);
  const NOOP_FN = new Set(('pinMode digitalWrite analogWrite ledcAttach ledcWrite ledcSetup ledcAttachPin ledcAttachChannel ledcDetach ledcDetachPin analogReadResolution analogWriteResolution analogWriteFrequency analogSetAttenuation attachInterrupt detachInterrupt noInterrupts interrupts ' +
    'xTaskCreate xTaskCreatePinnedToCore vTaskDelete vTaskSuspend vTaskResume xQueueCreate xQueueSendToBack xQueueSendFromISR xQueueOverwriteFromISR xSemaphoreCreateMutex xSemaphoreCreateBinary xSemaphoreTake xSemaphoreGive portENTER_CRITICAL portEXIT_CRITICAL ' +
    'tone noTone randomSeed bitSet bitClear bitWrite digitalPinToInterrupt sprintf snprintf strcpy strncpy strcat memset memcpy isConnected yield').split(' '));
  const HOST_VARS = {
    HIGH: INT, LOW: INT, OUTPUT: INT, INPUT: INT, INPUT_PULLUP: INT, INPUT_PULLDOWN: INT, LED_BUILTIN: INT, CHANGE: INT, RISING: INT, FALLING: INT,
    PI: FLOAT, TWO_PI: FLOAT, HALF_PI: FLOAT, M_PI: FLOAT, DEG_TO_RAD: FLOAT, RAD_TO_DEG: FLOAT,
    pdTRUE: INT, pdFALSE: INT, pdPASS: INT, portMAX_DELAY: UINT, portTICK_PERIOD_MS: INT, tskIDLE_PRIORITY: INT, configTICK_RATE_HZ: INT,
    Serial: ANY, Serial1: ANY, Serial2: ANY, joyX: INT, joyY: INT, joyR: INT, joyFlags: INT, portMUX_INITIALIZER_UNLOCKED: INT, INT8_MAX: INT, INT16_MAX: INT, INT32_MAX: INT, UINT32_MAX: UINT, INT_MAX: INT, INT_MIN: INT, FLT_MAX: FLOAT, NAN: FLOAT
  };
  for (let i = 0; i <= 39; i++) { HOST_VARS['A' + i] = INT; }
  const BYTES = (t, structs) => (!t ? 4 : t.k === 'int' ? t.b / 8 : t.k === 'bool' ? 1 : t.k === 'struct' && structs.get(t.n) ? structs.get(t.n).fields.reduce((a, f) => a + BYTES(f.type, structs), 0) : 4);

  function generate(program) {
    const structs = new Map(), funcs = new Map(), warnings = new Set();
    const globals = new Map();
    let uid = 0;
    const hoisted = [];
    const flat = [];
    for (const d of program) (d.k === 'multi' ? d.list : [d]).forEach((x) => flat.push(x));

    structs.set('ControlCmd', { name: 'ControlCmd', fields: ['x', 'y', 'r', 'flags', 'timestamp'].map((n, i) => ({ name: n, type: [I(8, true), I(8, true), I(8, true), I(8, false), UINT][i] })), methods: [], builtin: true });
    for (const d of flat) if (d.k === 'struct') structs.set(d.name, d);
    for (const d of flat) {
      if (d.k !== 'func') continue;
      if (d.owner) {
        const s = structs.get(d.owner) || fail(`Unknown class ${d.owner}`, d.line);
        const i = s.methods.findIndex((m) => m.name === d.name && m.params.length === d.params.length);
        if (i >= 0) { d.params.forEach((pm, k) => { pm.def = pm.def || s.methods[i].params[k].def; }); s.methods[i] = d; }
        else s.methods.push(d);
        continue;
      }
      const arr = funcs.get(d.name) || [];
      const same = arr.findIndex((f) => f.params.length === d.params.length && JSON.stringify(f.params.map((x) => x.type.k + (x.type.b || '') + (x.type.n || ''))) === JSON.stringify(d.params.map((x) => x.type.k + (x.type.b || '') + (x.type.n || ''))));
      if (same >= 0) {
        if (arr[same].body && d.body) fail(`${d.name}() is defined twice`, d.line);
        d.params.forEach((pm, k) => { pm.def = pm.def || arr[same].params[k].def; });
        if (d.body) { d.js = arr[same].js; arr[same] = d; }
      } else { d.js = arr.length ? `${J(d.name)}$${arr.length}` : J(d.name); arr.push(d); }
      funcs.set(d.name, arr);
    }

    const findField = (sn, name) => { for (let s = structs.get(sn); s; s = structs.get(s.base)) { const f = s.fields.find((x) => x.name === name); if (f) return f; } return null; };
    const findMethod = (sn, name, n) => {
      for (let s = structs.get(sn); s; s = structs.get(s.base)) {
        const all = s.methods.filter((x) => x.name === name);
        if (all.length) return all.find((m) => n >= m.params.filter((x) => !x.def).length && n <= m.params.length) || all[0];
      }
      return null;
    };
    const methodJs = (sn, m) => {
      const all = structs.get(m.owner || sn)?.methods.filter((x) => x.name === m.name) || [m];
      const i = all.indexOf(m);
      return i > 0 ? `${J(m.name)}$${i}` : J(m.name);
    };

    // scopes
    class Scope {
      constructor(parent, struct, fn) { this.m = new Map(); this.parent = parent; this.struct = struct || parent?.struct; this.fn = fn || parent?.fn; }
      get(n) { return this.m.get(n) || this.parent?.get(n); }
      add(n, v) { this.m.set(n, v); return v; }
    }
    const root = new Scope(null);

    const isNum = (t) => t && (t.k === 'int' || t.k === 'bool' || t.k === 'float');
    const arith = (a, b) => {
      if (a.k === 'float' || b.k === 'float') return FLOAT;
      if (isNum(a) && isNum(b)) {
        const bits = Math.max(a.b || 32, b.b || 32, 32);
        const uns = (a.k === 'int' && !a.s && a.b >= 32) || (b.k === 'int' && !b.s && b.b >= 32);
        return I(bits, !uns);
      }
      return ANY;
    };
    // coerce a JS expression of type `from` into storage type `to`
    function coerce(code, to, from) {
      if (!to) return code;
      if (to.k === 'int') {
        if (from && from.k === 'int' && from.b <= to.b && from.s === to.s) return code;
        return `__w${to.s ? 'i' : 'u'}${to.b}(${code})`;
      }
      if (to.k === 'bool') return from && from.k === 'bool' ? code : `__bool(${code})`;
      if (to.k === 'str') return from && from.k === 'str' ? code : `__str(${code}, ${from?.ch ? 1 : 0}, ${from?.k === 'float' ? 1 : 0})`;
      if (to.k === 'float') return from && (from.k === 'float' || from.k === 'int') ? code : `Number(${code})`;
      if (to.k === 'struct' && from && from.k === 'struct') return `__clone(${code})`;
      return code;
    }

    function defaultValue(t, sc) {
      if (t.k === 'int' || t.k === 'float') return '0';
      if (t.k === 'bool') return 'false';
      if (t.k === 'str') return '""';
      if (t.k === 'ptr') return 'null';
      if (t.k === 'atomic') return `__atomic(${defaultValue(t.of, sc)})`;
      if (t.k === 'vec') return '[]';
      if (t.k === 'arr') {
        const build = (i) => {
          const dim = t.dims[i];
          const n = dim ? ex(dim, sc).c : '0';
          const inner = i + 1 < t.dims.length ? build(i + 1) : defaultValue(t.of, sc);
          return `Array.from({length: ${n}}, () => (${inner}))`;
        };
        return build(0);
      }
      if (t.k === 'struct') {
        if (structs.has(t.n)) return `new ${J(t.n)}()`;
        if (t.n === 'Servo') return '__servo()';
        warnings.add(t.n);
        return '__stub()';
      }
      return '0';
    }

    // value for a variable declared with type t from an initializer
    function initValue(t, init, sc, line) {
      if (!init) return defaultValue(t, sc);
      if (init.k === 'list') {
        if (t.k === 'arr') {
          const [dim, ...rest] = t.dims;
          const elemT = rest.length ? { ...t, dims: rest } : t.of;
          const items = init.items.map((it) => initValue(elemT, it, sc, line));
          const n = dim ? ex(dim, sc).c : String(items.length);
          return `__fill([${items.join(', ')}], ${n}, () => (${defaultValue(elemT, sc)}))`;
        }
        if (t.k === 'vec') return `[${init.items.map((it) => initValue(t.of, it, sc, line)).join(', ')}]`;
        if (t.k === 'atomic') return `__atomic(${init.items[0] ? initValue(t.of, init.items[0], sc, line) : defaultValue(t.of, sc)})`;
        if (t.k === 'struct') {
          const s = structs.get(t.n);
          if (!s) { warnings.add(t.n); return '__stub()'; }
          if (s.methods.some((m) => m.name === '__ctor')) return construct(t.n, init.items, sc, line);
          const all = [];
          const collect = (x) => { if (!x) return; collect(structs.get(x.base)); all.push(...x.fields.filter((f) => !f.isStatic)); };
          collect(s);
          if (init.items.length > all.length) fail(`Too many initializers for ${t.n}`, line);
          const sets = init.items.map((it, i) => {
            const named = it.k === 'desig';
            const f = named ? findField(t.n, it.name) : all[i];
            if (!f) fail(named ? `${t.n} has no member ${it.name}` : `Too many initializers for ${t.n}`, line);
            return `__o.${J(f.name)} = ${initValue(f.type, named ? it.e : it, sc, line)};`;
          });
          return `(yield* (function*(){ const __o = new ${J(t.n)}(); ${sets.join(' ')} return __o; }).call(this))`;
        }
        return init.items.length ? initValue(t, init.items[0], sc, line) : defaultValue(t, sc);
      }
      if (t.k === 'atomic') return `__atomic(${coerce(ex(init, sc).c, t.of)})`;
      if (t.k === 'arr' && init.k === 'str') return `__cstr(${JSON.stringify(init.v)}, ${t.dims[0] ? ex(t.dims[0], sc).c : init.v.length + 1})`;
      if (t.k === 'struct' && !structs.has(t.n)) { ex(init, sc); return init.k === 'null' ? 'null' : '__stub()'; }
      const e = ex(init, sc);
      return coerce(e.c, t, e.t);
    }

    function construct(name, argNodes, sc, line) {
      const s = structs.get(name);
      if (!s) {
        if (name === 'Servo') return '__servo()';
        warnings.add(name);
        return '__stub()';
      }
      const ctor = s.methods.length && findMethod(name, '__ctor', argNodes.length);
      if (ctor && ctor.owner === name) return `(yield* __new(new ${J(name)}(), ${JSON.stringify(methodJs(name, ctor))}, [${callArgs(ctor.params, argNodes, sc, line)}]))`;
      if (!argNodes.length) return `new ${J(name)}()`;
      if (argNodes.length === 1 && argNodes[0].k !== 'list' && argNodes[0].k !== 'desig') {
        const a = ex(argNodes[0], sc);
        if (a.t.k === 'struct' && a.t.n === name) return `__clone(${a.c})`;
      }
      return initValue({ k: 'struct', n: name }, { k: 'list', items: argNodes }, sc, line);
    }

    function ref(node, sc) {
      const e = ex(node, sc);
      if (!e.lv) fail('A variable is required here', node.line);
      return `__ref(() => ${e.c}, (__v) => { ${e.c} = __v; })`;
    }

    function callArgs(params, argNodes, sc, line) {
      if (argNodes.length > params.length) fail('Too many arguments', line);
      return params.map((pm, i) => {
        const a = argNodes[i];
        if (!a) {
          if (!pm.def) fail(`Missing argument ${pm.name}`, line);
          return initValue(pm.type, pm.def, root, line);
        }
        if (pm.ref && !['struct', 'arr', 'vec', 'atomic'].includes(pm.type.k) && !(pm.type.q && pm.type.q.const)) return ref(a, sc);
        if (pm.ref) return ex(a, sc).c;
        return initValue(pm.type, a, sc, line);
      }).join(', ');
    }

    const mk = (c, t, extra) => ({ c, t: t || ANY, ...extra });
    const rawArgs = (nodes, sc) => nodes.map((a) => ex(a, sc).c);

    function identifier(node, sc) {
      const n = node.name;
      if (n === 'this') return mk('this', { k: 'ptr', to: { k: 'struct', n: sc.struct }, self: true });
      const v = sc.get(n);
      if (v) {
        if (v.box) return mk(`${v.js}.v`, v.type, { lv: true });
        return mk(v.js, v.type, { lv: true, konst: v.konst });
      }
      if (sc.struct) {
        const f = findField(sc.struct, n);
        if (f) return mk(`${f.isStatic ? J(sc.struct) : 'this'}.${J(n)}`, f.type, { lv: true });
        const m = findMethod(sc.struct, n, 0);
        if (m) return mk(`this.${methodJs(sc.struct, m)}.bind(this)`, ANY, { method: m });
      }
      if (funcs.has(n)) return mk(funcs.get(n)[0].js, ANY, { func: n });
      if (n === 'cmdQueue') return mk('__rt.cmdQueue', ANY, { lv: true });
      if (n === 'deviceConnected') return mk('__rt.deviceConnected', { k: 'atomic', of: BOOL }, { lv: true });
      if (n === 'lastMotorActiveMs') return mk('__rt.lastMotorActiveMs', { k: 'atomic', of: UINT }, { lv: true });
      if (HOST_VARS[n]) return mk(`__rt.${n}`, HOST_VARS[n], { lv: n.startsWith('joy') });
      if (HOST_STUBS.has(n)) return mk('__stub()', ANY);
      if (LIB_RE.test(n)) { warnings.add(n); return mk('__stub()', ANY); }
      return fail(`'${n}' is not declared`, node.line);
    }

    // read value (atomics auto-load)
    function val(node, sc) {
      const e = ex(node, sc);
      if (e.t.k === 'atomic') return mk(`${e.c}.v`, e.t.of);
      return e;
    }

    function binop(op, a, b, line) {
      if (op === '&&' || op === '||') return mk(`__bool(${a.c} ${op} ${b.c})`, BOOL);
      if (['==', '!=', '<', '>', '<=', '>='].includes(op)) {
        if (a.t.k === 'str' && b.t.ch) return mk(`(${a.c} ${op} String.fromCharCode(${b.c}))`, BOOL);
        return mk(`(${a.c} ${op} ${b.c})`, BOOL);
      }
      if (op === '+' && (a.t.k === 'str' || b.t.k === 'str')) return mk(`(${coerce(a.c, STR, a.t)} + ${coerce(b.c, STR, b.t)})`, STR);
      if (a.t.k === 'ptr' || a.t.k === 'arr') fail('Pointer arithmetic is not supported; use []', line);
      const t = arith(a.t, b.t);
      if (['&', '|', '^', '<<', '>>'].includes(op)) {
        const c = op === '>>' && t.k === 'int' && !t.s ? `(${a.c} >>> ${b.c})` : `(${a.c} ${op} ${b.c})`;
        return mk(t.k === 'int' && !t.s ? `(${c} >>> 0)` : c, t.k === 'int' ? t : INT);
      }
      if (t.k === 'int') {
        const w = `__w${t.s ? 'i' : 'u'}${t.b}`;
        if (op === '/') return mk(`__idiv(${a.c}, ${b.c})`, t);
        if (op === '%') return mk(`__imod(${a.c}, ${b.c})`, t);
        if (op === '*' && t.b === 32) return mk(t.s ? `Math.imul(${a.c}, ${b.c})` : `(Math.imul(${a.c}, ${b.c}) >>> 0)`, t);
        return mk(`${w}(${a.c} ${op} ${b.c})`, t);
      }
      return mk(`(${a.c} ${op} ${b.c})`, t);
    }

    function ex(node, sc) {
      switch (node.k) {
        case 'num': return mk(String(node.v), node.type);
        case 'str': return mk(JSON.stringify(node.v), STR);
        case 'bool': return mk(String(node.v), BOOL);
        case 'null': return mk('null', ANY);
        case 'paren': { const e = ex(node.e, sc); return { ...e, c: `(${e.c})` }; }
        case 'comma': { const a = ex(node.a, sc), b = ex(node.b, sc); return mk(`(${a.c}, ${b.c})`, b.t); }
        case 'id': return identifier(node, sc);
        case 'list': return mk(`[${node.items.map((x) => val(x, sc).c).join(', ')}]`, ANY);
        case 'scoped': {
          const [a, b] = node.path;
          if (sc.get(`${a}::${b}`)) { const v = sc.get(`${a}::${b}`); return mk(v.js, v.type); }
          if (structs.has(a)) {
            const f = findField(a, b);
            if (f) return mk(`${J(a)}.${J(b)}`, f.type, { lv: true });
            const m = findMethod(a, b, 0);
            if (m) return mk(`${J(a)}.prototype.${methodJs(a, m)}`, ANY, { method: m, owner: a });
          }
          if (LIB_RE.test(a)) { warnings.add(`${a}::*`); return mk('__stub()', ANY); }
          return fail(`Unknown ${node.path.join('::')}`, node.line);
        }
        case 'un': {
          if (node.op === '&') {
            const e = ex(node.a, sc);
            if (e.func || e.method) return e;
            return mk(ref(node.a, sc), { k: 'ptr', to: e.t });
          }
          if (node.op === '*') {
            const e = ex(node.a, sc);
            if (e.t.self) return mk('this', e.t.to, { lv: false });
            if (e.t.k === 'arr') return mk(`${e.c}[0]`, e.t.of, { lv: true });
            return mk(`${e.c}.v`, e.t.k === 'ptr' ? e.t.to : ANY, { lv: true });
          }
          const a = val(node.a, sc);
          if (node.op === '!') return mk(`(!${a.c})`, BOOL);
          if (node.op === '~') { const t = arith(a.t, INT); return mk(t.s === false ? `((~${a.c}) >>> 0)` : `(~${a.c})`, t); }
          return mk(`(${node.op} ${a.c})`, arith(a.t, INT));
        }
        case 'incdec': {
          const a = ex(node.a, sc);
          if (a.konst) fail('Cannot modify const', node.line);
          const op = node.op[0];
          if (a.t.k === 'atomic') return mk(node.pre ? `(${a.c}.v ${op}= 1)` : `(${a.c}.v${node.op})`, a.t.of);
          if (!a.lv) fail(`${node.op} needs a variable`, node.line);
          if (a.t.k === 'int') {
            const next = coerce(`${a.c} ${op} 1`, a.t);
            return mk(node.pre ? `(${a.c} = ${next})` : `__post(${a.c}, ${a.c} = ${next})`, a.t);
          }
          return mk(node.pre ? `(${node.op}${a.c})` : `(${a.c}${node.op})`, a.t);
        }
        case 'bin': return binop(node.op, val(node.a, sc), val(node.b, sc), node.line);
        case 'assign': {
          const a = ex(node.a, sc);
          if (!a.lv) fail("Left side of '=' must be a variable", node.line);
          if (a.konst) fail(`Cannot modify const ${a.c}`, node.line);
          const atomic = a.t.k === 'atomic';
          const target = atomic ? `${a.c}.v` : a.c;
          const t = atomic ? a.t.of : a.t;
          if (node.op === '=') {
            const v = node.b.k === 'list' ? initValue(t, node.b, sc, node.line) : (() => { const b = val(node.b, sc); return coerce(b.c, t, b.t); })();
            return mk(`(${target} = ${v})`, t);
          }
          const b = val(node.b, sc);
          const r = binop(node.op.slice(0, -1), mk(target, t), b, node.line);
          return mk(`(${target} = ${coerce(r.c, t, r.t)})`, t);
        }
        case 'cond': {
          const c = val(node.c, sc), a = val(node.a, sc), b = val(node.b, sc);
          const t = a.t.k === b.t.k && a.t.k !== 'int' ? a.t : arith(a.t, b.t);
          return mk(`(${c.c} ? ${a.c} : ${b.c})`, t);
        }
        case 'cast': {
          const a = val(node.a, sc);
          if (node.type.k === 'int' || node.type.k === 'bool' || node.type.k === 'float' || node.type.k === 'str') return mk(coerce(a.c, node.type, a.t), node.type);
          return mk(a.c, node.type.k === 'void' ? VOID : node.type);
        }
        case 'sizeof': {
          if (node.type) return mk(String(BYTES(node.type, structs)), UINT);
          const inner = node.e.k === 'paren' ? node.e.e : node.e;
          if (inner.k === 'id' && !sc.get(inner.name) && structs.has(inner.name)) return mk(String(BYTES({ k: 'struct', n: inner.name }, structs)), UINT);
          const e = ex(inner, sc);
          if (e.t.k === 'arr') return mk(`(${e.c}.length * ${BYTES(e.t.dims.length > 1 ? INT : e.t.of, structs)})`, UINT);
          return mk(String(BYTES(e.t, structs)), UINT);
        }
        case 'mkstr': {
          if (!node.args.length) return mk('""', STR);
          const a = val(node.args[0], sc);
          if (node.args[1]) { const d = val(node.args[1], sc); return mk(`__fmtNum(${a.c}, ${d.c}, ${a.t.k === 'float' ? 1 : 0})`, STR); }
          return mk(coerce(a.c, STR, a.t), STR);
        }
        case 'construct': return mk(construct(node.n, node.args, sc, node.line), { k: 'struct', n: node.n });
        case 'new': {
          if (node.type.k === 'struct') return mk(`__box(${construct(node.type.n, node.args, sc, node.line)})`, { k: 'ptr', to: node.type });
          return mk(`__box(${node.args[0] ? val(node.args[0], sc).c : defaultValue(node.type, sc)})`, { k: 'ptr', to: node.type });
        }
        case 'newarr': return mk(`Array.from({length: ${val(node.n, sc).c}}, () => (${defaultValue(node.type, sc)}))`, { k: 'arr', of: node.type, dims: [null] });
        case 'lambda': {
          const inner = new Scope(sc, null, { ret: node.ret });
          const names = node.params.map((pm) => declParam(pm, inner));
          return mk(`__lambda(this, function*(${names.join(', ')}) ${stmtBlock(node.body, inner)})`, ANY, { lambda: node });
        }
        case 'index': {
          const a = ex(node.a, sc), i = val(node.i, sc);
          if (a.t.k === 'str') return mk(`${a.c}.charCodeAt(${i.c})`, CHAR);
          let t = ANY;
          if (a.t.k === 'arr') t = a.t.dims.length > 1 ? { ...a.t, dims: a.t.dims.slice(1) } : a.t.of;
          else if (a.t.k === 'vec') t = a.t.of;
          else if (a.t.k === 'ptr') t = a.t.to;
          return mk(`${a.c}[__ix(${a.c}, ${i.c}, ${node.line})]`, t, { lv: true, konst: a.konst });
        }
        case 'member': {
          const a = ex(node.a, sc);
          let obj = a.c, t = a.t;
          if (node.arrow) {
            if (t.self) { t = t.to; }
            else if (t.k === 'ptr') { obj = `${obj}.v`; t = t.to; }
            else obj = `__deref(${obj})`;
          }
          if (t.k === 'struct' && structs.has(t.n)) {
            const f = findField(t.n, node.name);
            if (f) return mk(`${f.isStatic ? J(t.n) : obj}.${J(node.name)}`, f.type, { lv: true, konst: a.konst });
            const m = findMethod(t.n, node.name, 0);
            if (m) return mk(`${obj}.${methodJs(t.n, m)}`, ANY, { method: m });
            if (!structs.get(t.n).base || structs.has(structs.get(t.n).base)) fail(`${t.n} has no member '${node.name}'`, node.line);
          }
          return mk(`${obj}.${J(node.name)}`, ANY, { lv: true });
        }
        case 'call': return call(node, sc);
        default: return fail(`Unsupported expression (${node.k})`, node.line);
      }
    }

    function call(node, sc) {
      const f = node.f;
      // direct user function
      if (f.k === 'id' && !sc.get(f.name)) {
        if (sc.struct) {
          const m = findMethod(sc.struct, f.name, node.args.length);
          if (m) return mk(`(yield* this.${methodJs(sc.struct, m)}(${callArgs(m.params, node.args, sc, node.line)}))`, m.ret);
        }
        if (funcs.has(f.name)) {
          const list = funcs.get(f.name);
          let cands = list.filter((x) => node.args.length >= x.params.filter((y) => !y.def).length && node.args.length <= x.params.length);
          if (cands.length > 1) {
            const ts = node.args.map((a) => ex(a, sc).t);
            const score = (x) => x.params.reduce((s, pm, i) => s + (ts[i] && pm.type.k === ts[i].k ? 2 : 0), 0);
            cands = cands.slice().sort((x, y) => score(y) - score(x));
          }
          const fn = cands[0] || fail(`Wrong argument count for ${f.name}()`, node.line);
          if (!fn.body) { warnings.add(`${f.name}()`); return mk('0', fn.ret); }
          return mk(`(yield* ${fn.js}(${callArgs(fn.params, node.args, sc, node.line)}))`, fn.ret);
        }
        if (structs.has(f.name)) return mk(construct(f.name, node.args, sc, node.line), { k: 'struct', n: f.name });
        if (f.name === 'delay' || f.name === 'vTaskDelay') return mk(`(yield __rt.sleep(${val(node.args[0], sc).c}))`, VOID);
        if (f.name === 'vTaskDelayUntil' || f.name === 'xTaskDelayUntil') return mk(`(yield __rt.sleepUntil(${rawArgs(node.args, sc).join(', ')}))`, VOID);
        if (f.name === 'delayMicroseconds' || f.name === 'taskYIELD') return mk('0', VOID);
        const es = node.args.map((a) => val(a, sc));
        const cs = es.map((e) => e.c);
        if (GENERIC_FN.has(f.name)) {
          const t = es.reduce((acc, e) => arith(acc, e.t), INT);
          return mk(`__rt.${f.name}(${cs.join(', ')})`, t);
        }
        if (f.name === 'map') return mk(`__rt.map(${cs.join(', ')})`, INT);
        if (BUILTIN_RET[f.name] || NOOP_FN.has(f.name)) {
          if (typeof RUNTIME_NAMES !== 'undefined' && !RUNTIME_NAMES.has(f.name)) { warnings.add(`${f.name}()`); return mk('0', BUILTIN_RET[f.name] || INT); }
          return mk(`__rt.${f.name}(${node.args.map((a) => ex(a, sc).c).join(', ')})`, BUILTIN_RET[f.name] || ANY);
        }
        if (HOST_STUBS.has(f.name)) return mk('__stub()', ANY);
        if (LIB_RE.test(f.name)) { warnings.add(`${f.name}()`); return mk(`__stub()`, ANY); }
        return fail(`Unknown function ${f.name}()`, node.line);
      }
      if (f.k === 'member') {
        const a = ex(f.a, sc);
        let obj = a.c, t = a.t;
        if (f.arrow) {
          if (t.self) t = t.to;
          else if (t.k === 'ptr') { obj = `${obj}.v`; t = t.to; }
          else obj = `__deref(${obj})`;
        }
        const cs = () => node.args.map((x) => val(x, sc).c).join(', ');
        if (t.k === 'struct' && structs.has(t.n)) {
          const m = findMethod(t.n, f.name, node.args.length);
          if (m) return mk(`(yield* ${obj}.${methodJs(t.n, m)}(${callArgs(m.params, node.args, sc, node.line)}))`, m.ret);
          if (!structs.get(t.n).base && !findField(t.n, f.name)) fail(`${t.n} has no method '${f.name}()'`, node.line);
        }
        if (t.k === 'atomic') return mk(`${obj}.${f.name}(${cs()})`, f.name === 'store' ? VOID : t.of);
        if (t.k === 'str') {
          const mutating = ['trim', 'toUpperCase', 'toLowerCase', 'replace', 'remove', 'concat'];
          if (mutating.includes(f.name)) {
            const es = node.args.map((x) => val(x, sc));
            return mk(`(${obj} = __S.${f.name}(${[obj, ...es.map((e) => (e.t.ch ? `String.fromCharCode(${e.c})` : e.c))].join(', ')}))`, STR);
          }
          const ret = { length: UINT, toInt: INT, toFloat: FLOAT, indexOf: INT, lastIndexOf: INT, charAt: CHAR, substring: STR, startsWith: BOOL, endsWith: BOOL, equals: BOOL, c_str: STR, equalsIgnoreCase: BOOL, compareTo: INT }[f.name] || fail(`String has no ${f.name}()`, node.line);
          const es = node.args.map((x) => val(x, sc));
          return mk(`__S.${f.name}(${[obj, ...es.map((e) => (e.t.ch ? `String.fromCharCode(${e.c})` : e.c))].join(', ')})`, ret);
        }
        if (t.k === 'vec' || t.k === 'arr') {
          const M = {
            size: [`${obj}.length`, UINT], push_back: [`${obj}.push(${t.k === 'vec' && node.args[0] ? initValue(t.of, node.args[0], sc, node.line) : ''})`, VOID],
            pop_back: [`${obj}.pop()`, VOID], clear: [`(${obj}.length = 0)`, VOID], empty: [`(${obj}.length === 0)`, BOOL],
            front: [`${obj}[0]`, t.of], back: [`${obj}[${obj}.length - 1]`, t.of]
          }[f.name] || fail(`Container has no ${f.name}()`, node.line);
          return mk(M[0], M[1]);
        }
        if (/^__rt\.Serial/.test(obj)) {
          const es = node.args.map((x) => val(x, sc));
          if (f.name === 'print' || f.name === 'println') {
            const e = es[0];
            const text = !e ? '""' : es[1] ? `__fmtNum(${e.c}, ${es[1].c}, ${e.t.k === 'float' ? 1 : 0})` : coerce(e.c, STR, e.t);
            return mk(`${obj}.${f.name}(${text})`, VOID);
          }
          const ret = { available: INT, read: INT, peek: INT, parseInt: INT, parseFloat: FLOAT, readString: STR, readStringUntil: STR }[f.name];
          return mk(`${obj}.${f.name}(${es.map((e) => e.c).join(', ')})`, ret || ANY);
        }
        // library object / unknown
        return mk(`(yield* __invoke(${obj}, ${JSON.stringify(J(f.name))}, [${cs()}]))`, ANY);
      }
      if (f.k === 'scoped') {
        const [a, b] = f.path;
        if (structs.has(a)) {
          const m = findMethod(a, b, node.args.length) || fail(`${a} has no method ${b}()`, node.line);
          const self = sc.struct ? 'this' : `${J(a)}.prototype`;
          return mk(`(yield* ${J(a)}.prototype.${methodJs(a, m)}.call(${self}, ${callArgs(m.params, node.args, sc, node.line)}))`, m.ret);
        }
        if (LIB_RE.test(a)) { warnings.add(`${a}::${b}()`); return mk('__stub()', ANY); }
        if (BUILTIN_RET[b] || GENERIC_FN.has(b)) return call({ ...node, f: { k: 'id', name: b, line: node.line } }, sc);
        return fail(`Unknown ${f.path.join('::')}()`, node.line);
      }
      const callee = ex(f, sc);
      const cs = node.args.map((x) => val(x, sc).c).join(', ');
      return mk(`(yield* __call(${callee.c}, [${cs}], ${node.line}))`, ANY);
    }

    // ----- statements -----
    function declParam(pm, sc) {
      const js = J(pm.name);
      const box = pm.ref && !['struct', 'arr', 'vec', 'atomic'].includes(pm.type.k) && !(pm.type.q && pm.type.q.const);
      sc.add(pm.name, { js, type: pm.type.k === 'auto' ? ANY : pm.type, box });
      return js;
    }
    const tr = (line, tag, color = 'teal') => `__t(${line}, ${tag}, "${color}");`;

    function declareVar(d, v, sc, isGlobal) {
      let t = v.type;
      const konst = !!((d.q.const || d.q.constexpr) && t.k !== 'ptr');
      let init, js = J(v.name);
      if (isGlobal && globals.has(v.name)) js = globals.get(v.name).js;
      if (t.k === 'auto') {
        const e = v.init ? ex(v.init, sc) : fail('auto needs an initializer', v.line);
        t = e.t.k === 'atomic' && !v.ref ? e.t.of : e.t;
        const code = v.ref ? e.c : coerce(e.c, t, t.k === 'struct' ? t : e.t);
        if (v.ref && !['struct', 'arr', 'vec', 'atomic'].includes(t.k)) { sc.add(v.name, { js, type: t, box: true }); return { js, init: ref(v.init, sc) }; }
        init = code;
      } else if (v.ref) {
        if (!v.init) fail('A reference needs an initializer', v.line);
        const needBox = !['struct', 'arr', 'vec', 'atomic'].includes(t.k);
        init = needBox ? ref(v.init, sc) : ex(v.init, sc).c;
        sc.add(v.name, { js, type: t, box: needBox, konst });
        return { js, init };
      } else {
        if (t.k === 'arr' && !t.dims[0] && v.init) t = { ...t, dims: [{ k: 'num', v: v.init.k === 'list' ? v.init.items.length : (v.init.v?.length || 0) + 1, type: INT }, ...t.dims.slice(1)] };
        if (v.ctor) init = t.k === 'struct' ? construct(t.n, v.ctor, sc, v.line) : initValue(t, v.ctor[0], sc, v.line);
        else init = initValue(t, v.init, sc, v.line);
      }
      sc.add(v.name, { js, type: t, konst });
      return { js, init };
    }

    function varStmt(d, sc) {
      if (d.q.static && sc.fn) {
        return d.list.map((v) => {
          const tmp = new Scope(sc);
          const { js, init } = declareVar(d, v, tmp, false);
          const name = `__s${++uid}_${js}`;
          hoisted.push(`let ${name}, ${name}_ok = false;`);
          sc.add(v.name, { ...tmp.m.get(v.name), js: name });
          return `if (!${name}_ok) { ${name} = ${init}; ${name}_ok = true; }`;
        }).join(' ');
      }
      if (d.q.extern) return '';
      return d.list.map((v) => {
        const { js, init } = declareVar(d, v, sc, false);
        const info = sc.m.get(v.name);
        const probe = v.init && (info.type.k === 'int' || info.type.k === 'float' || info.type.k === 'bool') && !info.box;
        return `let ${js} = ${init}; ${tr(v.line, probe ? `"${v.name}:" + __fmt(${js})` : '"EXEC"')}`;
      }).join(' ');
    }

    const body = (s, sc) => (s.k === 'block' ? stmtBlock(s, new Scope(sc)) : `{ ${stmt(s, new Scope(sc))} }`);
    const stmtBlock = (b, sc) => `{\n${b.body.map((s) => stmt(s, sc)).join('\n')}\n}`;
    const condT = (node, sc) => val(node, sc).c;
    function stmt(s, sc) {
      switch (s.k) {
        case 'empty': return '';
        case 'multi': return s.list.map((x) => stmt(x, sc)).join('\n');
        case 'block': return stmtBlock(s, new Scope(sc));
        case 'var': return varStmt(s, sc);
        case 'enum': return enumCode(s, sc);
        case 'struct': return fail('Define struct/class outside functions', s.line);
        case 'func': return fail("Nested function (missing '}'?)", s.line);
        case 'expr': {
          const e = ex(s.e, sc);
          let tag = '"EXEC"';
          const x = s.e.k === 'assign' || s.e.k === 'incdec' ? s.e.a : null;
          if (x && (x.k === 'id' || x.k === 'member')) {
            const t = ex(x, sc);
            if (t.t.k === 'int' || t.t.k === 'float' || t.t.k === 'bool') tag = `"${x.k === 'id' ? x.name : x.name}:" + __fmt(${t.c})`;
          }
          return `${e.c};\n${tr(s.line, tag)}`;
        }
        case 'if': return `if (__c(${s.line}, ${condT(s.c, sc)})) ${body(s.a, sc)}${s.b ? ` else ${body(s.b, sc)}` : ''}`;
        case 'while': return `while (${condT(s.c, sc)}) { __op(${s.line}); ${body(s.body, sc)} }`;
        case 'do': return `do { __op(${s.line}); ${body(s.body, sc)} } while (${condT(s.c, sc)});`;
        case 'for': {
          const inner = new Scope(sc);
          let init = '';
          if (s.init) init = s.init.k === 'var' ? varStmt(s.init, inner) : `${ex(s.init.e, inner).c};`;
          const c = s.c ? condT(s.c, inner) : '';
          const step = s.step ? ex(s.step, inner).c : '';
          return `{ ${init}\nfor (; ${c}; ${step}) { __op(${s.line}); ${body(s.body, inner)} } }`;
        }
        case 'range': {
          const r = ex(s.range, sc);
          const inner = new Scope(sc);
          const elem = r.t.k === 'arr' || r.t.k === 'vec' ? r.t.of : r.t.k === 'str' ? CHAR : ANY;
          const t = s.type.k === 'auto' ? elem : s.type;
          const js = J(s.name), k = `__i${++uid}`;
          const box = s.ref && !['struct', 'arr', 'vec', 'atomic'].includes(t.k);
          inner.add(s.name, { js, type: t, box });
          const src = r.c.startsWith('[') ? `__a${uid}` : r.c;
          const bind = box ? `const ${js} = __ref(() => ${src}[${k}], (__v) => { ${src}[${k}] = __v; });` : `let ${js} = ${r.t.k === 'str' ? `${src}.charCodeAt(${k})` : s.ref ? `${src}[${k}]` : coerce(`${src}[${k}]`, t, elem)};`;
          return `{ ${src !== r.c ? `const ${src} = ${r.c};` : ''} for (let ${k} = 0; ${k} < ${src}.length; ${k}++) { __op(${s.line}); ${bind} ${body(s.body, inner)} } }`;
        }
        case 'switch': {
          const inner = new Scope(sc);
          const c = condT(s.c, sc);
          return `switch (${c}) {\n${s.cases.map((cs) => `${cs.test ? `case ${val(cs.test, inner).c}` : 'default'}:\n${cs.body.map((x) => stmt(x, inner)).join('\n')}`).join('\n')}\n}`;
        }
        case 'return': {
          if (!s.e) return `{ ${tr(s.line, '"void"', 'amber')} return; }`;
          const rt = sc.fn?.ret;
          let code;
          if (s.e.k === 'list') code = initValue(rt, s.e, sc, s.line);
          else { const e = val(s.e, sc); code = rt && rt.k !== 'auto' ? coerce(e.c, rt, e.t) : e.c; }
          return `return __r(${s.line}, ${code});`;
        }
        case 'break': return 'break;';
        case 'continue': return 'continue;';
        default: return fail(`Unsupported statement (${s.k})`, s.line);
      }
    }

    function enumCode(d, sc) {
      let prev = null;
      return d.items.map((it) => {
        const js = d.scoped ? `${d.name}__${it.name}` : J(it.name);
        const v = it.e ? val(it.e, sc).c : prev ? `${prev} + 1` : '0';
        prev = js;
        const info = { js, type: INT, konst: true };
        if (d.scoped) sc.add(`${d.name}::${it.name}`, info);
        else { sc.add(it.name, info); if (d.name) sc.add(`${d.name}::${it.name}`, info); }
        return `${sc === root ? 'var' : 'const'} ${js} = ${v};`;
      }).join(' ');
    }

    function funcCode(fn, jsName, structName, isMethod) {
      const sc = new Scope(root, structName, fn);
      const names = fn.params.map((pm) => declParam(pm, sc));
      let pre = tr(fn.line, '"CALL"');
      if (fn.name === '__ctor') {
        for (const it of fn.inits) {
          const f = findField(structName, it.name);
          if (f) pre += `\nthis.${J(it.name)} = ${f.type.k === 'struct' ? construct(f.type.n, it.args, sc, fn.line) : initValue(f.type, it.args[0], sc, fn.line)};`;
          else if (it.name === structs.get(structName).base && structs.has(it.name)) {
            const m = findMethod(it.name, '__ctor', it.args.length);
            if (m) pre += `\nyield* ${J(it.name)}.prototype.${methodJs(it.name, m)}.call(this, ${callArgs(m.params, it.args, sc, fn.line)});`;
          }
        }
      }
      const inner = fn.body.body.map((s) => stmt(s, sc)).join('\n');
      const ret = fn.ret && ['int', 'float'].includes(fn.ret.k) ? '\nreturn 0;' : '';
      return `${isMethod ? '*' : 'function* '}${jsName}(${names.join(', ')}) {\n${pre}\n${inner}${ret}\n}`;
    }

    // 1) register globals so functions may reference later declarations
    const out = [];
    const globalCode = [];
    const registerOrder = [];
    for (const d of flat) {
      if (d.k === 'enum') registerOrder.push(enumCode(d, root));
    }
    const classCode = [];
    const emitted = new Set();
    for (const d of flat) {
      if (d.k !== 'var') continue;
      if (d.owner) continue;
      for (const v of d.list) {
        if (d.q.extern && !v.init) continue;
        const { js, init } = declareVar(d, v, root, true);
        globals.set(v.name, root.m.get(v.name));
        globalCode.push(`${js} = ${init}; ${tr(v.line, '"INIT"')}`);
        out.push(`let ${js};`);
      }
    }
    function emitStruct(s) {
      if (!s || s.builtin || emitted.has(s.name)) return;
      emitted.add(s.name);
      const base = s.base && structs.get(s.base);
      emitStruct(base);
      if (s.base && !base) warnings.add(s.base);
      const sc = new Scope(root, s.name);
      const inner = (s.inner || []).map((e) => enumCode(e, root)).join('\n');
      const fields = s.fields.filter((f) => !f.isStatic).map((f) => {
        const init = f.type.k === 'struct' && structs.has(f.type.n) && !f.init ? `new ${J(f.type.n)}()` : initValue(f.type, f.init, sc, f.line);
        if (init.includes('yield')) fail('Member default too complex; set it in the constructor', f.line);
        return `this.${J(f.name)} = ${init};`;
      });
      const methods = s.methods.filter((m) => m.body).map((m) => funcCode(m, methodJs(s.name, m), s.name, true));
      classCode.push(`${inner}\nclass ${J(s.name)}${base ? ` extends ${J(s.base)}` : ''} {\nconstructor() { ${base ? 'super();' : ''} ${fields.join(' ')} }\n${methods.join('\n')}\n}`);
      for (const f of s.fields.filter((x) => x.isStatic)) classCode.push(`${J(s.name)}.${J(f.name)} = ${initValue(f.type, f.init, root, f.line)};`);
    }
    for (const d of flat) if (d.k === 'struct') emitStruct(structs.get(d.name));
    if (!structs.get('ControlCmd') || structs.get('ControlCmd').builtin) classCode.unshift('class ControlCmd { constructor() { this.x = 0; this.y = 0; this.r = 0; this.flags = 0; this.timestamp = 0; } }');

    const fnCode = [];
    for (const list of funcs.values()) for (const fn of list) if (fn.body) fnCode.push(funcCode(fn, fn.js, null, false));
    for (const d of flat) if (d.k === 'var' && d.owner) for (const v of d.list) globalCode.push(`${J(d.owner)}.${J(v.name)} = ${initValue(v.type, v.init, root, v.line)};`);

    if (!funcs.has('setup') && !funcs.has('loop')) fail('Missing setup() or loop()');

    const has = (n) => globals.get(n);
    const hostCmd = has('cmdQueue') ? globals.get('cmdQueue').js : '__rt.cmdQueue';
    const hostConn = has('deviceConnected');
    const js = `"use strict";
${registerOrder.join('\n')}
${classCode.join('\n')}
${out.join('\n')}
${hoisted.join('\n')}
${fnCode.join('\n')}
return {
  init: function*() {
${globalCode.join('\n')}
  },
  setup: ${funcs.has('setup') ? 'setup' : 'null'},
  loop: ${funcs.has('loop') ? 'loop' : 'null'},
  newCmd: () => new ControlCmd(),
  queue: () => ${hostCmd},
  setConnected: (b) => { ${hostConn ? (hostConn.type.k === 'atomic' ? `${hostConn.js}.v = b;` : `${hostConn.js} = b;`) : '__rt.deviceConnected.v = b;'} }
};`;

    // function / struct ranges for the split view
    const sections = [];
    for (const list of funcs.values()) for (const fn of list) if (fn.body) sections.push({ kind: 'func', name: fn.name, startLine: fn.line, endLine: fn.endLine });
    for (const d of flat) if (d.k === 'struct' && d.methods.length) sections.push({ kind: 'struct', name: d.name, startLine: d.line, endLine: d.endLine });
    return { js, warnings, sections };
  }

  // ---------- runtime ----------
  const OP_LIMIT = 200000;
  const wrapS = (bits) => { const m = 2 ** bits, h = m / 2; return (v) => { v = Math.trunc(Number(v)) || 0; if (v >= -h && v < h) return v; v %= m; return v >= h ? v - m : v < -h ? v + m : v; }; };
  const wrapU = (bits) => { const m = 2 ** bits; return (v) => { v = Math.trunc(Number(v)) || 0; if (v >= 0 && v < m) return v; v %= m; return v < 0 ? v + m : v; }; };

  function makeStub() {
    const target = function () {};
    const proxy = new Proxy(target, {
      get(_, k) {
        if (k === Symbol.toPrimitive) return () => 0;
        if (k === 'then' || k === Symbol.iterator) return undefined;
        if (k === '__isStub') return true;
        return proxy;
      },
      set() { return true; },
      apply() { return proxy; },
      construct() { return proxy; }
    });
    return proxy;
  }
  const STUB = makeStub();
  const fmtNum = (v, d, isFloat) => (isFloat ? Number(v).toFixed(d) : Math.trunc(v).toString(d || 10).toUpperCase());
  const toStr = (v, isChar, isFloat) => {
    if (typeof v === 'string') return v;
    if (Array.isArray(v)) { const end = v.indexOf(0); return String.fromCharCode(...(end < 0 ? v : v.slice(0, end))); }
    if (isChar) return String.fromCharCode(v);
    if (typeof v === 'boolean') return v ? '1' : '0';
    if (isFloat) return Number(v).toFixed(2);
    return String(v);
  };
  const S = {
    length: (s) => s.length, toInt: (s) => parseInt(s, 10) || 0, toFloat: (s) => parseFloat(s) || 0,
    indexOf: (s, a, b) => s.indexOf(a, b), lastIndexOf: (s, a) => s.lastIndexOf(a), charAt: (s, i) => s.charCodeAt(i) || 0,
    substring: (s, a, b) => s.substring(a, b), startsWith: (s, a) => s.startsWith(a), endsWith: (s, a) => s.endsWith(a),
    equals: (s, a) => s === toStr(a), equalsIgnoreCase: (s, a) => s.toLowerCase() === toStr(a).toLowerCase(), compareTo: (s, a) => s.localeCompare(a), c_str: (s) => s,
    trim: (s) => s.trim(), toUpperCase: (s) => s.toUpperCase(), toLowerCase: (s) => s.toLowerCase(),
    replace: (s, a, b) => s.split(a).join(b), remove: (s, i, n) => s.slice(0, i) + (n === undefined ? '' : s.slice(i + n)), concat: (s, a) => s + toStr(a)
  };
  const cformat = (fmt, args) => {
    let i = 0;
    return toStr(fmt).replace(/%([-+ 0#]*)(\d*)(?:\.(\d+))?(?:hh|h|ll|l|z)?([diuxXfFeEgcs%])/g, (_, flags, width, prec, c) => {
      if (c === '%') return '%';
      let v = args[i++], s;
      if ('di'.includes(c)) s = String(Math.trunc(v));
      else if (c === 'u') s = String(Math.trunc(v) >>> 0);
      else if (c === 'x' || c === 'X') { s = (Math.trunc(v) >>> 0).toString(16); if (c === 'X') s = s.toUpperCase(); }
      else if ('fFeEg'.includes(c)) s = Number(v).toFixed(prec === undefined ? 6 : Number(prec));
      else if (c === 'c') s = String.fromCharCode(v);
      else s = toStr(v);
      if (flags.includes('+') && 'dif'.includes(c) && v >= 0) s = '+' + s;
      const w = Number(width) || 0;
      return flags.includes('-') ? s.padEnd(w) : s.padStart(w, flags.includes('0') ? '0' : ' ');
    });
  };

  function createRuntime(io) {
    const pins = new Map();       // pin -> { level, pwm }  (pwm: 0..255 or null)
    const channels = new Map();   // ledc channel -> { bits, pins:[] }
    const pinBits = new Map();
    let analogBits = 8;
    const pin = (n) => { let s = pins.get(n); if (!s) pins.set(n, (s = { level: 0, pwm: null, written: false })); return s; };
    const setPwm = (n, duty, bits) => {
      const max = 2 ** bits - 1;
      const s = pin(n);
      s.pwm = Math.round(Math.max(0, Math.min(max, duty)) * 255 / max);
      s.level = s.pwm > 0 ? 1 : 0;
      s.written = true;
    };
    let serialBuf = '';
    let serialLine = '';
    const emit = (text) => {
      serialLine += text;
      const parts = serialLine.split('\n');
      serialLine = parts.pop();
      for (const l of parts) io.log(l.replace(/\r$/, ''));
      if (serialLine.length > 200) { io.log(serialLine); serialLine = ''; }
    };
    const takeUntil = (re) => { serialBuf = serialBuf.replace(/^[^\d\-.]+/, ''); const m = serialBuf.match(re); if (!m) return '0'; serialBuf = serialBuf.slice(m[0].length); return m[0]; };
    const Serial = {
      begin() {}, end() {}, flush() {}, setTimeout() {},
      print: (s) => emit(s), println: (s) => emit((s || '') + '\n'),
      printf: (f, ...a) => emit(cformat(f, a)),
      write: (v) => emit(typeof v === 'number' ? String.fromCharCode(v) : toStr(v)),
      available: () => serialBuf.length,
      read: () => { if (!serialBuf) return -1; const c = serialBuf.charCodeAt(0); serialBuf = serialBuf.slice(1); return c; },
      peek: () => (serialBuf ? serialBuf.charCodeAt(0) : -1),
      parseInt: () => parseInt(takeUntil(/^-?\d+/), 10) || 0,
      parseFloat: () => parseFloat(takeUntil(/^-?\d*\.?\d+/)) || 0,
      readString: () => { const s = serialBuf; serialBuf = ''; return s; },
      readStringUntil: (c) => { const i = serialBuf.indexOf(String.fromCharCode(c)); const s = i < 0 ? serialBuf : serialBuf.slice(0, i); serialBuf = i < 0 ? '' : serialBuf.slice(i + 1); return s; }
    };
    const queue = (len) => ({ len: Math.max(1, len), items: [] });
    const send = (q, ref) => { if (!q || !q.items || q.items.length >= q.len) return 0; q.items.push(clone(ref && typeof ref === 'object' && 'v' in ref ? ref.v : ref)); return 1; };

    const rt = {
      now: 0, threads: [], current: null,
      HIGH: 1, LOW: 0, OUTPUT: 3, INPUT: 1, INPUT_PULLUP: 5, INPUT_PULLDOWN: 9, LED_BUILTIN: 2, CHANGE: 3, RISING: 1, FALLING: 2,
      PI: Math.PI, M_PI: Math.PI, TWO_PI: Math.PI * 2, HALF_PI: Math.PI / 2, DEG_TO_RAD: Math.PI / 180, RAD_TO_DEG: 180 / Math.PI,
      pdTRUE: 1, pdFALSE: 0, pdPASS: 1, portMAX_DELAY: 0xFFFFFFFF, portTICK_PERIOD_MS: 1, tskIDLE_PRIORITY: 0, configTICK_RATE_HZ: 1000, portMUX_INITIALIZER_UNLOCKED: 0,
      INT8_MAX: 127, INT16_MAX: 32767, INT32_MAX: 2147483647, INT_MAX: 2147483647, INT_MIN: -2147483648, UINT32_MAX: 4294967295, FLT_MAX: 3.4e38, NAN: NaN,
      joyX: 0, joyY: 0, joyR: 0, joyFlags: 0, Serial, Serial1: Serial, Serial2: Serial,
      cmdQueue: queue(1), deviceConnected: atomic(false), lastMotorActiveMs: atomic(0),
      isConnected: () => io.connected(),

      millis: () => Math.floor(rt.now) >>> 0, micros: () => Math.floor(rt.now * 1000) >>> 0,
      xTaskGetTickCount: () => Math.floor(rt.now) >>> 0, pdMS_TO_TICKS: (ms) => ms,
      sleep: (ms) => ({ wake: ms >= 0xFFFFFFFF ? Infinity : rt.now + Math.max(0, ms) }),
      sleepUntil: (ref, inc) => { ref.v = (ref.v + inc) >>> 0; let delta = (ref.v - (Math.floor(rt.now) >>> 0)) | 0; if (delta < -200) { ref.v = Math.floor(rt.now) >>> 0; delta = 0; } return { wake: Math.floor(rt.now) + Math.max(0, delta) }; },
      yield: () => 0,

      abs: Math.abs, max: Math.max, min: Math.min, sq: (x) => x * x,
      constrain: (x, a, b) => (x < a ? a : x > b ? b : x),
      map: (x, a, b, c, d) => (b === a ? c : Math.trunc((x - a) * (d - c) / (b - a)) + c),
      fmod: (a, b) => a % b, fmodf: (a, b) => a % b, radians: (d) => d * Math.PI / 180, degrees: (r) => r * 180 / Math.PI,
      round: (x) => Math.sign(x) * Math.round(Math.abs(x)), isnan: Number.isNaN, isinf: (x) => x === Infinity || x === -Infinity,
      random: (a, b) => { if (b === undefined) { b = a; a = 0; } return a >= b ? a : a + Math.floor(Math.random() * (b - a)); }, randomSeed() {},
      bitRead: (v, b) => (v >>> b) & 1, lowByte: (v) => v & 255, highByte: (v) => (v >> 8) & 255,
      bitSet() {}, bitClear() {}, bitWrite() {},
      isDigit: (c) => c >= 48 && c <= 57, isAlpha: (c) => /[a-z]/i.test(String.fromCharCode(c)), isSpace: (c) => /\s/.test(String.fromCharCode(c)),
      atoi: (s) => parseInt(toStr(s), 10) || 0, atol: (s) => parseInt(toStr(s), 10) || 0, atof: (s) => parseFloat(toStr(s)) || 0,
      strlen: (s) => toStr(s).length, strcmp: (a, b) => { a = toStr(a); b = toStr(b); return a < b ? -1 : a > b ? 1 : 0; },
      strncmp: (a, b, n) => rt.strcmp(toStr(a).slice(0, n), toStr(b).slice(0, n)),
      strcpy: (d, s) => writeC(d, toStr(s), d.length), strncpy: (d, s, n) => writeC(d, toStr(s).slice(0, n), d.length), strcat: (d, s) => writeC(d, toStr(d) + toStr(s), d.length),
      sprintf: (d, f, ...a) => writeC(d, cformat(f, a), d.length), snprintf: (d, n, f, ...a) => writeC(d, cformat(f, a), n),
      memset: (d, v) => { if (Array.isArray(d)) d.fill(v); }, memcpy: (d, s, n) => { const src = s && s.v !== undefined ? s.v : s; const dst = d && d.v !== undefined ? d.v : d; if (Array.isArray(dst) && Array.isArray(src)) for (let i = 0; i < Math.min(n, src.length, dst.length); i++) dst[i] = src[i]; else if (dst && src) Object.assign(dst, src); },
      F: (s) => s,

      pinMode: (n) => { pin(n); },
      digitalWrite: (n, v) => { const s = pin(n); s.level = v ? 1 : 0; s.pwm = null; s.written = true; },
      digitalRead: (n) => pin(n).level, analogRead: () => 3100, touchRead: () => 60, pulseIn: () => 0,
      analogWrite: (n, v) => setPwm(n, v, analogBits), analogWriteResolution: (a, b) => { analogBits = b === undefined ? a : b; }, analogWriteFrequency() {}, analogReadResolution() {}, analogSetAttenuation() {},
      ledcAttach: (n, f, bits) => { pinBits.set(n, bits); return true; },
      ledcAttachChannel: (n, f, bits, ch) => { pinBits.set(n, bits); channels.set(ch, { bits, pins: [n] }); return true; },
      ledcSetup: (ch, f, bits) => { channels.set(ch, { bits, pins: channels.get(ch)?.pins || [] }); return f; },
      ledcAttachPin: (n, ch) => { const c = channels.get(ch) || { bits: 8, pins: [] }; c.pins.push(n); channels.set(ch, c); },
      ledcDetach() {}, ledcDetachPin() {},
      ledcWrite: (x, duty) => {
        if (pinBits.has(x)) return setPwm(x, duty, pinBits.get(x));
        const c = channels.get(x);
        if (c) for (const n of c.pins) setPwm(n, duty, c.bits);
        else setPwm(x, duty, 8);
      },
      tone() {}, noTone() {}, attachInterrupt() {}, detachInterrupt() {}, digitalPinToInterrupt: (n) => n, noInterrupts() {}, interrupts() {},

      xQueueCreate: (len) => queue(len),
      xQueueSend: send, xQueueSendToBack: send, xQueueSendFromISR: send,
      xQueueOverwrite: (q, ref) => { if (q?.items) q.items.length = 0; return send(q, ref); },
      xQueueOverwriteFromISR: (q, ref) => rt.xQueueOverwrite(q, ref),
      xQueueReceive: (q, ref) => { if (!q?.items?.length) return 0; ref.v = q.items.shift(); return 1; },
      xQueuePeek: (q, ref) => { if (!q?.items?.length) return 0; ref.v = clone(q.items[0]); return 1; },
      xSemaphoreCreateMutex: () => ({}), xSemaphoreCreateBinary: () => ({}), xSemaphoreTake: () => 1, xSemaphoreGive: () => 1, portENTER_CRITICAL() {}, portEXIT_CRITICAL() {},
      xTaskCreate: (fn, name, stack, param, prio, handle) => rt.spawn(fn, name, param, prio, handle),
      xTaskCreatePinnedToCore: (fn, name, stack, param, prio, handle) => rt.spawn(fn, name, param, prio, handle),
      spawn(fn, name, param, prio, handle) {
        if (typeof fn !== 'function' || fn.__isStub) return 1;
        if (rt.threads.length >= 16) throw new Error('Too many tasks (max 16)');
        const th = { name, prio: prio || 0, wake: rt.now, gen: fn(param), trace: new Map(), done: false };
        rt.threads.push(th);
        if (handle) handle.v = th;
        return 1;
      },
      vTaskDelete: (h) => { const th = h || rt.current; if (th) th.done = true; }, vTaskSuspend: (h) => { const th = h || rt.current; if (th) th.suspended = true; }, vTaskResume: (h) => { if (h) h.suspended = false; },

      pins,
      serialInput: (s) => { serialBuf = (serialBuf + s).slice(-2000); }
    };
    return rt;
  }
  function atomic(v) {
    return { v, load() { return this.v; }, store(x) { this.v = x; }, exchange(x) { const o = this.v; this.v = x; return o; }, fetch_add(x) { const o = this.v; this.v += x; return o; }, fetch_sub(x) { const o = this.v; this.v -= x; return o; } };
  }
  function clone(v) {
    if (Array.isArray(v)) return v.map(clone);
    if (!v || typeof v !== 'object' || v.__isStub) return v;
    const o = Object.create(Object.getPrototypeOf(v));
    for (const k of Object.keys(v)) o[k] = clone(v[k]);
    return o;
  }
  function writeC(dst, s, n) {
    const len = Math.max(0, Math.min(s.length, n - 1));
    for (let i = 0; i < len; i++) dst[i] = s.charCodeAt(i);
    dst[len] = 0;
    return s.length;
  }

  const RUNTIME_NAMES = new Set([...Object.keys(createRuntime({ log() {}, connected: () => false })), ...F_FLOAT, 'lround', 'lroundf']);

  function instantiate(factory, io) {
    const rt = createRuntime(io);
    // float math falls through to Math.*
    for (const n of F_FLOAT) {
      if (rt[n]) continue;
      const base = n.endsWith('f') && !Math[n] ? n.slice(0, -1) : n;
      rt[n] = rt[base] || Math[base === 'fabs' ? 'abs' : base === 'fmin' ? 'min' : base === 'fmax' ? 'max' : base];
    }
    rt.lround = rt.lroundf = (x) => rt.round(x);

    const COLOR_RANK = { teal: 1, green: 2, amber: 3, red: 4 };
    function formatLineHits(rec) {
      const { hits, count, last } = rec;
      if (count <= 1) {
        const h = hits[0];
        return { text: h.text, color: h.color, title: h.text };
      }
      let color = 'teal';
      const allSamples = last ? [...hits, last] : hits;
      for (const h of allSamples) {
        if ((COLOR_RANK[h.color] || 0) > (COLOR_RANK[color] || 0)) color = h.color;
      }
      const fullTitle = hits.map((h, i) => `#${i + 1}: ${h.text}`).join(' | ')
        + (count > hits.length ? ` | … (#${count}: ${last ? last.text : hits[hits.length - 1].text})` : '');

      const firstText = hits[0].text;
      if (allSamples.every((h) => h.text === firstText)) {
        return { text: `${firstText} ×${count}`, color, title: fullTitle };
      }

      if (allSamples.every((h) => h.text === 'true' || h.text === 'false')) {
        const tCount = hits.filter((h) => h.text === 'true').length;
        const fCount = hits.filter((h) => h.text === 'false').length;
        const suffix = count > hits.length ? ` (×${count})` : '';
        return { text: `true×${tCount} | false×${fCount}${suffix}`, color, title: fullTitle };
      }

      const kvMatch = firstText.match(/^([A-Za-z_]\w*:)(.+)$/);
      if (kvMatch) {
        const prefix = kvMatch[1];
        if (allSamples.every((h) => h.text.startsWith(prefix))) {
          const vals = hits.map((h) => h.text.slice(prefix.length));
          if (count <= 4) {
            return { text: `${prefix}${vals.join(' | ')}`, color, title: fullTitle };
          }
          const lastVal = (last ? last.text : hits[hits.length - 1].text).slice(prefix.length);
          return { text: `${prefix}${vals[0]} | ${vals[1]} | … | ${lastVal} (×${count})`, color, title: fullTitle };
        }
      }

      const texts = hits.map((h) => h.text);
      if (count <= 4) {
        return { text: texts.join(' | '), color, title: fullTitle };
      }
      const lastText = last ? last.text : texts[texts.length - 1];
      return { text: `${texts[0]} | ${texts[1]} | … | ${lastText} (×${count})`, color, title: fullTitle };
    }

    let ops = 0;
    let trace = new Map();
    const put = (line, text, color) => {
      let rec = trace.get(line);
      if (!rec) {
        rec = { hits: [], count: 0, last: null };
        trace.set(line, rec);
      }
      const prev = rec.hits[rec.hits.length - 1];
      if (text === 'EXEC' && prev && (prev.text === 'true' || prev.text === 'false')) return;
      rec.count++;
      if (rec.hits.length < 32) {
        rec.hits.push({ text, color });
      } else {
        rec.last = { text, color };
      }
    };
    const helpers = {
      __rt: rt, __S: S,
      __t: put,
      __c: (line, v) => { const b = Boolean(v); put(line, b ? 'true' : 'false', b ? 'amber' : 'teal'); return b; },
      __r: (line, v) => { put(line, `ret:${helpers.__fmt(v)}`, 'green'); return v; },
      __fmt: (v) => (typeof v === 'number' ? (Number.isInteger(v) ? String(v) : v.toFixed(2)) : typeof v === 'object' ? '{…}' : String(v)),
      __op: (line) => { if (++ops > OP_LIMIT) throw new Error(`L${line}: Loop never yields (missing delay?)`); },
      __wi8: wrapS(8), __wi16: wrapS(16), __wi32: wrapS(32), __wi64: (v) => Math.trunc(v) || 0,
      __wu8: wrapU(8), __wu16: wrapU(16), __wu32: wrapU(32), __wu64: (v) => Math.trunc(v) || 0,
      __idiv: (a, b) => { if (!+b) throw new Error('Division by zero'); return Math.trunc(a / b); },
      __imod: (a, b) => { if (!+b) throw new Error('Modulo by zero'); return a % b; },
      __bool: (v) => Boolean(v), __str: toStr, __fmtNum: fmtNum, __clone: clone, __atomic: atomic,
      __post: (old) => old,
      __ix: (a, i, line) => { if (a && a.length !== undefined && (i < 0 || i >= a.length)) throw new Error(`L${line}: Index ${i} out of range (size ${a.length})`); return i; },
      __ref: (get, set) => ({ get v() { return get(); }, set v(x) { set(x); } }),
      __box: (v) => ({ v }),
      __deref: (o) => (o && o.__isStub ? o : o && 'v' in o ? o.v : o),
      __fill: (items, n, make) => { while (items.length < n) items.push(make()); return items; },
      __cstr: (s, n) => { const a = new Array(n).fill(0); writeC(a, s, n); return a; },
      __stub: () => STUB,
      __servo: () => ({ angle: 90, *attach() { return 1; }, *write(a) { this.angle = a; }, *writeMicroseconds() {}, *read() { return this.angle; }, *detach() {}, *setPeriodHertz() {} }),
      __lambda: (self, fn) => fn.bind(self),
      __call: function* (fn, args, line) { if (fn && fn.__isStub) return STUB; if (typeof fn !== 'function') throw new Error(`L${line}: Not a function`); const r = fn(...args); return r && typeof r.next === 'function' ? yield* r : r; },
      __invoke: function* (o, name, args) { if (!o || o.__isStub) return STUB; if (typeof o[name] !== 'function') return STUB; const r = o[name](...args); return r && typeof r.next === 'function' ? yield* r : r; },
      __new: function* (obj, name, args) { yield* obj[name](...args); return obj; }
    };
    const mod = factory(...Object.values(helpers));

    const MAX_RESUMES = 400;
    function resume(th) {
      ops = 0;
      rt.current = th;
      trace = th.trace = new Map();
      const r = th.gen.next();
      if (r.done) { th.done = true; return; }
      th.wake = r.value && typeof r.value === 'object' ? r.value.wake : rt.now;
    }
    function* mainThread() {
      if (mod.setup) yield* mod.setup();
      for (;;) {
        if (!mod.loop) return;
        yield* mod.loop();
        yield { wake: rt.now + 1 };
      }
    }
    let started = false;
    return {
      rt, mod,
      start(now) {
        rt.now = now;
        const g = mod.init();
        ops = 0;
        for (let r = g.next(); !r.done; r = g.next()) { /* global initializers */ }
        rt.threads.push({ name: 'loopTask', prio: 1, wake: now, gen: mainThread(), trace: new Map(), done: false });
        started = true;
        this.step(now);
      },
      // run every thread that is due up to `target` (virtual ms)
      step(target) {
        if (!started) return;
        for (const th of rt.threads) th.trace.clear();
        if (target - rt.now > 250) rt.now = target - 20;
        let budget = MAX_RESUMES;
        while (budget-- > 0) {
          let best = null;
          for (const th of rt.threads) {
            if (th.done || th.suspended || th.wake > target) continue;
            if (!best || th.wake < best.wake || (th.wake === best.wake && th.prio > best.prio)) best = th;
          }
          if (!best) break;
          rt.now = Math.max(rt.now, best.wake);
          resume(best);
          if (best.wake <= rt.now && !best.done) best.wake = rt.now + 1;
        }
        rt.now = Math.max(rt.now, target);
      },
      traces() {
        const merged = new Map();
        for (const th of rt.threads) {
          for (const [k, rec] of th.trace) {
            let dst = merged.get(k);
            if (!dst) {
              dst = { hits: rec.hits.slice(), count: rec.count, last: rec.last };
              merged.set(k, dst);
            } else {
              for (const h of rec.hits) {
                if (dst.hits.length < 32) dst.hits.push(h);
              }
              dst.count += rec.count;
              if (rec.last) dst.last = rec.last;
              else if (rec.count > 0 && dst.hits.length >= 32) dst.last = rec.hits[rec.hits.length - 1];
            }
          }
        }
        const all = new Map();
        for (const [k, rec] of merged) all.set(k, formatLineHits(rec));
        return all;
      },
      // host -> firmware: latest control packet
      feed(cmd, connected, isNew = true) {
        mod.setConnected(connected);
        rt.joyX = connected && cmd ? cmd.x : 0;
        rt.joyY = connected && cmd ? cmd.y : 0;
        rt.joyR = connected && cmd ? cmd.r : 0;
        rt.joyFlags = connected && cmd ? cmd.flags : 0;
        if (!cmd || !isNew) return;
        const q = mod.queue();
        if (q && q.items) {
          const c = mod.newCmd();
          for (const k of ['x', 'y', 'r', 'flags', 'timestamp']) c[k] = k === 'timestamp' ? Math.floor(Math.min(cmd[k], rt.now)) >>> 0 : cmd[k];
          if (q.items.length >= q.len) q.items.shift();
          q.items.push(c);
        }
      }
    };
  }

  // ---------- hardware wiring (override with  // @sim FL=26,25,14  comments) ----------
  const DEFAULT_WIRING = { FL: [26, 25, 14], FR: [32, 33, 27], RL: [22, 21, 23], RR: [16, 17, 18], FIRE: [19], DEFEND: [13] };
  function parseWiring(src) {
    const w = JSON.parse(JSON.stringify(DEFAULT_WIRING));
    for (const line of src.split('\n')) {
      const m = line.match(/^\s*\/\/\s*@sim\s+(.*)$/);
      if (!m) continue;
      for (const part of m[1].trim().split(/\s+/)) {
        const kv = part.match(/^(FL|FR|RL|RR|FIRE|DEFEND)=((?:(?:DIR:|PWM:)?\d+)(?:,(?:(?:DIR:|PWM:)?\d+))*)$/i);
        if (!kv) fail(`Bad @sim wiring: ${part}`);
        const key = kv[1].toUpperCase();
        const list = kv[2].split(',');
        const nums = list.map((x) => Number(x.replace(/^\D+/, '')));
        if (/DIR:/i.test(kv[2])) nums.dirMode = true;
        w[key] = nums;
      }
    }
    return w;
  }
  function readWheel(pins, w) {
    const get = (n) => pins.get(n) || { level: 0, pwm: null, written: false };
    const duty = (s) => (s.pwm === null ? s.level * 255 : s.pwm);
    if (w.dirMode) { const d = get(w[0]), p = get(w[1]); return { pwm: duty(p) * (d.level ? 1 : -1), brake: false, wired: d.written || p.written }; }
    const a = get(w[0]), b = get(w[1]);
    const wired = a.written || b.written;
    if (w.length === 2) {
      const x = duty(a), y = duty(b);
      return { pwm: x - y, brake: x > 0 && x === y, wired };
    }
    const en = get(w[2]);
    const power = en.written ? duty(en) : 255;
    if (a.level && b.level) return { pwm: 0, brake: power > 0, wired };
    return { pwm: a.level ? power : b.level ? -power : 0, brake: false, wired };
  }

  function compile(source, io) {
    const wiring = parseWiring(source);
    let gen, factory;
    try {
      gen = generate(parse(preprocess(source)));
    } catch (e) {
      if (e instanceof RangeError) fail('Code is nested too deeply');
      throw e;
    }
    const helperNames = ['__rt', '__S', '__t', '__c', '__r', '__fmt', '__op', '__wi8', '__wi16', '__wi32', '__wi64', '__wu8', '__wu16', '__wu32', '__wu64', '__idiv', '__imod', '__bool', '__str', '__fmtNum', '__clone', '__atomic', '__post', '__ix', '__ref', '__box', '__deref', '__fill', '__cstr', '__stub', '__servo', '__lambda', '__call', '__invoke', '__new'];
    try { factory = new Function(...helperNames, gen.js); }
    catch (e) { fail(`Code generation failed: ${e.message}`); }
    // dry run on a throw-away instance
    const probe = instantiate(factory, { log() {}, connected: () => false });
    probe.start(1000);
    for (let t = 1020; t <= 1100; t += 20) probe.step(t);
    return {
      warnings: [...gen.warnings], sections: gen.sections, wiring, js: gen.js,
      create: (realIo) => instantiate(factory, realIo || io)
    };
  }

  return { compile, readWheel };
})();
