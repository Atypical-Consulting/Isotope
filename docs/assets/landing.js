/* Isotope landing: the signature move.
   A build's target graph, real markup in CSS 3D, driven by the same track the
   engine flies: restore and lint rise as one level, compile, then test and pack
   side by side, then publish. test fails and, instead of a stack trace, lifts
   out of the plane and turns into a ToolFailed record; publish is skipped, pack
   and lint stay green. Everything is a pure function of scroll position, so
   scrolling back re-folds it exactly. The engine is untouched. */
(function () {
  'use strict';

  var root = document.querySelector('[data-sc-mode="worldflight"]');
  if (!root || !window.ScrollCraft) return;
  var RM = matchMedia('(prefers-reduced-motion: reduce)').matches;
  var fine = matchMedia('(hover: hover) and (pointer: fine)');

  // Must match the data-sc-w weights in index.html.
  var TOTAL = [].reduce.call(root.querySelectorAll('[data-sc-segment]'),
    function (s, el) { return s + (parseFloat(el.getAttribute('data-sc-w')) || 1.3); }, 0);

  var clamp = function (x, a, b) { return x < a ? a : x > b ? b : x; };
  var c01 = function (x) { return clamp(x, 0, 1); };
  var ease = function (x) { x = c01(x); return x * x * (3 - 2 * x); };
  var span = function (p, a, b) { return ease((p - a) / (b - a)); };
  var mix = function (a, b, t) { return a + (b - a) * t; };

  var schem = document.getElementById('schem');
  var plane = document.getElementById('plane');
  var wires = document.getElementById('wires');
  var card = document.getElementById('card');
  var tile = document.getElementById('filetile');
  var dim = document.getElementById('dim');
  var nodes = {};
  [].forEach.call(plane.querySelectorAll('.node'), function (n) {
    nodes[n.getAttribute('data-id')] = { el: n, label: n.querySelector('i'), level: +n.getAttribute('data-level'), state: '' };
  });
  var EDGES = [['restore', 'compile'], ['compile', 'test'], ['compile', 'pack'], ['test', 'publish'], ['pack', 'publish']];

  // Two art-directed layouts: levels left to right on a wide screen, top to
  // bottom on a phone. Coordinates are in plane pixels.
  var LAYOUTS = {
    wide: {
      w: 1060, h: 520, nw: 170, rx: 54, rz: -16,
      bands: [[20, 230], [280, 230], [540, 230], [800, 230]], vertical: false,
      at: { restore: [50, 150], lint: [50, 360], compile: [310, 150], test: [570, 70], pack: [570, 250], publish: [830, 150] }
    },
    tall: {
      w: 420, h: 760, nw: 150, rx: 42, rz: 0,
      bands: [[10, 170], [190, 170], [370, 170], [550, 170]], vertical: true,
      at: { restore: [40, 60], lint: [230, 60], compile: [40, 240], test: [40, 420], pack: [230, 420], publish: [135, 600] }
    }
  };
  var L, wireEls = [], pulseEls = [], bandEls = [];
  var SVGNS = 'http://www.w3.org/2000/svg';

  function el(tag, attrs, parent) {
    var e = document.createElementNS(SVGNS, tag);
    for (var k in attrs) e.setAttribute(k, attrs[k]);
    parent.appendChild(e);
    return e;
  }

  function build() {
    var tall = innerWidth <= 860;
    var next = tall ? LAYOUTS.tall : LAYOUTS.wide;
    if (next === L) return;
    L = next;
    plane.style.setProperty('--pw', L.w + 'px');
    plane.style.setProperty('--ph', L.h + 'px');
    plane.style.setProperty('--nw', L.nw + 'px');
    while (wires.firstChild) wires.removeChild(wires.firstChild);
    wireEls = []; pulseEls = []; bandEls = [];
    wires.setAttribute('viewBox', '0 0 ' + L.w + ' ' + L.h);
    L.bands.forEach(function (b, i) {
      var g = el('g', {}, wires);
      if (L.vertical) {
        el('rect', { class: 'band', x: 0, y: b[0], width: L.w, height: b[1], rx: 14 }, g);
        el('text', { class: 'band-label', x: L.w - 14, y: b[0] + 22, 'text-anchor': 'end' }, g).textContent = 'level ' + i;
      } else {
        el('rect', { class: 'band', x: b[0], y: 0, width: b[1], height: L.h, rx: 14 }, g);
        el('text', { class: 'band-label', x: b[0] + 16, y: L.h - 18 }, g).textContent = 'level ' + i;
      }
      bandEls.push(g);
    });
    EDGES.forEach(function (e) {
      var a = L.at[e[0]], b = L.at[e[1]], d;
      if (L.vertical) {
        var x1 = a[0] + L.nw / 2, y1 = a[1] + 64, x2 = b[0] + L.nw / 2, y2 = b[1], my = (y1 + y2) / 2;
        d = 'M' + x1 + ' ' + y1 + ' C' + x1 + ' ' + my + ' ' + x2 + ' ' + my + ' ' + x2 + ' ' + y2;
      } else {
        var X1 = a[0] + L.nw, Y1 = a[1] + 32, X2 = b[0], Y2 = b[1] + 32, mx = (X1 + X2) / 2;
        d = 'M' + X1 + ' ' + Y1 + ' C' + mx + ' ' + Y1 + ' ' + mx + ' ' + Y2 + ' ' + X2 + ' ' + Y2;
      }
      var w = el('path', { class: 'wire', d: d }, wires);
      var p = el('path', { class: 'pulse', d: d }, wires);
      var len = w.getTotalLength();
      w.style.strokeDasharray = len; p.style.strokeDasharray = '18 ' + (len + 18);
      wireEls.push({ el: w, len: len, from: e[0], to: e[1] });
      pulseEls.push({ el: p, len: len, from: e[0] });
    });
    for (var id in nodes) {
      nodes[id].el.style.left = L.at[id][0] + 'px';
      nodes[id].el.style.top = L.at[id][1] + 'px';
    }
  }

  // Track position, in the same terms as the engine: 0..1 over the flight.
  function progress() {
    var top = root.getBoundingClientRect().top + scrollY;
    return c01((scrollY - top) / Math.max(innerHeight, 1) / TOTAL);
  }

  // ---- timeline (all values are fractions of the whole track) ------------
  var P0 = 0.33, P1 = 0.715;            // the peak
  var LEVEL_IN = [0.06, 0.13, 0.20, 0.27]; // assembly, local to the peak
  var RUN_AT = [0.40, 0.47, 0.54, 0.61];   // each level's run start, local
  var RUN_LEN = 0.06;

  function setState(n, s, text) {
    if (n.state === s) return;
    n.el.classList.remove('is-running', 'is-ok', 'is-failed', 'is-skipped');
    if (s) n.el.classList.add('is-' + s);
    n.label.textContent = text;
    n.state = s;
  }

  var ptr = { x: 0, y: 0, tx: 0, ty: 0 };

  function frame() {
    var pr = progress();
    var vw = innerWidth, vh = innerHeight, tall = L.vertical;
    var q = c01((pr - P0) / (P1 - P0));            // local peak progress
    var post = c01((pr - P1) / (0.86 - P1));        // concepts: flatten
    var fin = span(pr, 0.85, 0.95);                 // arrival: fold into one file

    // Hero foreshadow: the graph as a faint engraving, gone before Why lands.
    var ghost = RM ? 0 : (1 - span(pr, 0.04, 0.14)) * 0.22;
    var appear = span(q, 0, 0.12);
    var planeOp = Math.max(ghost, appear) * (1 - fin);
    if (RM && pr > 0.73) planeOp = 0; // no flatten without motion: the blueprint step is skipped

    // Scale the plane to fit its region of the screen.
    var region = tall ? { cx: 0.5, cy: 0.37, w: 0.94, h: 0.5 } : { cx: 0.6, cy: 0.44, w: 0.72, h: 0.7 };
    var s = Math.min(vw * region.w / L.w, vh * region.h / (L.h * Math.cos(L.rx * Math.PI / 180) + 80));
    var cx = vw * region.cx, cy = vh * region.cy;

    // The card opens: the graph steps aside on a wide screen, dims on a phone.
    var open = RM ? (q > 0.66 ? 1 : 0) : span(q, 0.64, 0.8);
    var close = RM ? (pr > 0.73 ? 1 : 0) : span(pr, 0.715, 0.76);
    var cardT = open * (1 - close);
    if (!tall) cx -= vw * 0.15 * cardT;

    // Concepts: the graph lays down flat as a blueprint, on the lit side.
    var flat = RM ? 0 : ease(post);
    var rx = RM ? L.rx : mix(L.rx + 14 * (1 - appear), L.rx, appear);
    rx = mix(rx, 0, flat);
    var rz = mix(L.rz, 0, flat);
    if (!tall) { cx = mix(cx, vw * 0.32, flat); s *= mix(1, 0.62, flat); }
    else { cy = mix(cy, vh * 0.26, flat); s *= mix(1, 0.72, flat); }
    s *= mix(1, 0.3, fin);
    var drift = RM ? 0 : (1 - appear) * 40;
    var px = fine.matches && !RM ? ptr.x * 10 : 0, py = fine.matches && !RM ? ptr.y * 6 : 0;

    plane.style.opacity = planeOp.toFixed(3);
    plane.style.transform =
      'translate3d(' + (cx - L.w / 2 + px).toFixed(1) + 'px,' + (cy - L.h / 2 + drift + py).toFixed(1) + 'px,0) ' +
      'scale(' + s.toFixed(4) + ') rotateX(' + rx.toFixed(2) + 'deg) rotateZ(' + rz.toFixed(2) + 'deg)';

    // Bands and nodes rise level by level.
    bandEls.forEach(function (b, i) { b.style.opacity = (pr < P0 ? 1 : span(q, LEVEL_IN[i] - 0.04, LEVEL_IN[i] + 0.04)).toFixed(3); });
    for (var id in nodes) {
      var n = nodes[id], lv = n.level;
      var rise = pr < P0 ? 1 : span(q, LEVEL_IN[lv], LEVEL_IN[lv] + 0.07);
      var lift = RM ? 18 : 18 * rise;
      n.el.style.opacity = rise.toFixed(3);
      n.el.style.setProperty('--lift', lift.toFixed(1) + 'px');

      // Run states. test fails, publish is skipped, the rest succeed.
      var t0 = RUN_AT[lv];
      if (pr < P0 || q < t0) setState(n, '', 'queued');
      else if (id === 'publish') setState(n, 'skipped', 'skipped');
      else if (q < t0 + RUN_LEN) setState(n, 'running', 'running');
      else if (id === 'test') setState(n, 'failed', 'ToolFailed');
      else setState(n, 'ok', 'succeeded');
    }
    // The failed node gives its body to the card while the card is out.
    nodes.test.el.querySelector('.node__top').style.opacity = (1 - cardT * 0.85).toFixed(3);

    wireEls.forEach(function (w) {
      var lvTo = nodes[w.to].level;
      var drawn = pr < P0 ? 1 : span(q, LEVEL_IN[lvTo] - 0.02, LEVEL_IN[lvTo] + 0.07);
      w.el.style.strokeDashoffset = (w.len * (1 - drawn)).toFixed(1);
      var cut = w.from === 'test' && q > RUN_AT[2] + RUN_LEN;
      w.el.classList.toggle('is-cut', cut);
      if (cut) w.el.style.strokeDasharray = '';
      else w.el.style.strokeDasharray = w.len;
    });
    pulseEls.forEach(function (p) {
      // A signal runs along each wire while its source level is running, and
      // never leaves a failed node.
      var lv = nodes[p.from].level, a = RUN_AT[lv] + RUN_LEN * 0.6, b = a + 0.06;
      var on = !RM && pr >= P0 && q > a && q < b && p.from !== 'test';
      p.el.style.opacity = on ? '1' : '0';
      if (on) p.el.style.strokeDashoffset = (-(p.len + 18) * ((q - a) / (b - a)) + 18).toFixed(1);
    });

    // The card: from the failed node, lifted and turned to face the reader.
    var cw = card.offsetWidth, ch = card.offsetHeight;
    var nr = nodes.test.el.querySelector('.node__base').getBoundingClientRect();
    var fromX = nr.left + nr.width / 2, fromY = nr.top + nr.height / 2;
    var toX = tall ? vw / 2 : vw * 0.76, toY = tall ? vh * 0.36 : vh * 0.52;
    var k = RM ? 1 : ease(cardT);
    var x = mix(fromX, toX, k) - cw / 2, y = mix(fromY, toY, k) - ch / 2 - Math.sin(k * Math.PI) * 60;
    var sc = mix(Math.max(nr.width / cw, 0.2), 1, k);
    card.style.opacity = (RM ? cardT : c01(cardT * 3)).toFixed(3);
    card.style.transform = 'translate3d(' + x.toFixed(1) + 'px,' + y.toFixed(1) + 'px,0) ' +
      'rotateX(' + (L.rx * (1 - k)).toFixed(2) + 'deg) rotateZ(' + (L.rz * (1 - k)).toFixed(2) + 'deg) scale(' + sc.toFixed(4) + ')';
    if (tall) plane.style.opacity = (planeOp * (1 - 0.7 * cardT)).toFixed(3);

    // Arrival: one object, build.cs, resting on the lit plate.
    var tw = tile.offsetWidth, th = tile.offsetHeight;
    var tx = tall ? vw / 2 : vw * 0.7, ty = tall ? vh * 0.3 : vh * 0.42;
    var tk = RM ? (fin > 0.5 ? 1 : 0) : fin;
    tile.style.opacity = tk.toFixed(3);
    tile.style.transform = 'translate3d(' + (tx - tw / 2).toFixed(1) + 'px,' + (ty - th / 2 + (RM ? 0 : (1 - tk) * 30)).toFixed(1) + 'px,0) ' +
      'rotateX(' + (RM ? 0 : (1 - tk) * 28).toFixed(2) + 'deg) scale(' + (RM ? 1 : mix(0.9, 1, tk)).toFixed(4) + ')';

    // Scrims follow their copy windows.
    [].forEach.call(document.querySelectorAll('[data-scrim]'), function (sEl) {
      var w = sEl.getAttribute('data-scrim').split(' ').map(parseFloat);
      var v = Math.min(span(pr, w[0] - 0.03, w[0] + 0.01), 1 - span(pr, w[1] - 0.01, w[1] + 0.03));
      if (w[0] <= 0) v = 1 - span(pr, w[1] - 0.04, w[1]);
      sEl.style.opacity = v.toFixed(3);
    });

    // The world's light goes out for the answer, and comes back after it.
    var dimOp = 0.78 * Math.min(span(pr, 0.31, 0.37), 1 - span(pr, 0.7, 0.76));
    // Without the clip, the light still has to go down before the answer.
    if (RM) dimOp = Math.max(dimOp, 0.62 * span(pr, 0.11, 0.16) * (1 - span(pr, 0.7, 0.76)));
    dim.style.opacity = dimOp.toFixed(3);

    route(pr);
  }

  // ---- the route rail ----------------------------------------------------
  var stops = [].map.call(document.querySelectorAll('.route a'), function (a) {
    return { el: a, at: parseFloat(a.getAttribute('data-at')) };
  });
  var current = -1;
  function route(pr) {
    var k = 0;
    stops.forEach(function (s, i) { if (pr >= s.at - 0.04) k = i; });
    if (k === current) return;
    current = k;
    stops.forEach(function (s, i) {
      if (i === k) s.el.setAttribute('aria-current', 'step'); else s.el.removeAttribute('aria-current');
      s.el.classList.toggle('is-past', i < k);
    });
  }
  stops.forEach(function (s) {
    s.el.addEventListener('click', function (e) {
      e.preventDefault();
      var top = root.getBoundingClientRect().top + scrollY;
      scrollTo({ top: top + s.at * TOTAL * innerHeight, behavior: RM ? 'instant' : 'smooth' });
    });
  });

  // Keyboard: focusing a link inside the copy layer brings its window on screen.
  document.addEventListener('focusin', function (e) {
    var block = e.target.closest && e.target.closest('[data-sc-copy]');
    if (!block) return;
    var spec = block.getAttribute('data-sc-window');
    var at = spec === 'hero' ? 0 : parseFloat(spec) + 0.04;
    if (block.id === 'start') at = 1;
    var top = root.getBoundingClientRect().top + scrollY;
    scrollTo({ top: top + at * TOTAL * innerHeight, behavior: 'instant' });
  });

  // ---- loop --------------------------------------------------------------
  var ticking = false;
  function request() { if (!ticking) { ticking = true; requestAnimationFrame(function () { ticking = false; frame(); }); } }
  addEventListener('scroll', request, { passive: true });
  addEventListener('resize', function () { build(); request(); });
  if (!RM) {
    addEventListener('pointermove', function (e) {
      if (!fine.matches) return;
      ptr.x = e.clientX / innerWidth - 0.5; ptr.y = e.clientY / innerHeight - 0.5;
      request();
    }, { passive: true });
  }

  build();
  window.__sc = ScrollCraft.mount(document);

  // The engine sizes its spacer once at mount; re-measure after load and fonts.
  function relayout() { dispatchEvent(new Event('resize')); }
  addEventListener('load', relayout);
  if (document.fonts && document.fonts.ready) document.fonts.ready.then(relayout);
  frame();
})();
