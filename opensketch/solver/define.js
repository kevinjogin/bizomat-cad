// Fully Define: adds the relations and dimensions a careful SOLIDWORKS user would, until a sketch has no degrees
// of freedom left (black in SOLIDWORKS). Works on a sketch whose coordinates already satisfy its own relations and
// dimensions (solveSketch first): every added item holds at the current geometry, so nothing moves.
//
// Order, as a designer works: relations first (on the origin, horizontal and vertical lines, points on curves,
// tangent joints, concentric and equal circles, perpendicular and parallel slanted lines, symmetry about the
// origin with a centerline), then dimensions (diameters of holes and radii of arcs; lengths of lines, longest
// first so the overall sizes come before the details; positions of lines and points from the origin, the
// sketch's datum). An item is kept only if it removes a degree of freedom without repeating another one, so no
// dimension closes a chain and no relation is redundant (the rank of the constraint Jacobian decides, the same
// test solveSketch uses).

import { _internals } from './solver.js';

const { buildVars, buildEquations, jacobian, entityMap } = _internals;

/** Largest sketch (variables) this defines: the rank test is dense. Bigger sketches are left to SOLIDWORKS. */
export const MAX_VARS = 600;

const norm = (v) => { let s = 0; for (const x of v) s += x * x; return Math.sqrt(s); };

/** Incremental row space (Gram-Schmidt) over a fixed variable list: adds a set of rows only if every row is
 * independent of the rows already in. */
class RowSpace {
  constructor(n) { this.n = n; this.Q = []; }
  tryAdd(rows) {
    const keep = this.Q.length;
    for (const row of rows) {
      const v = Float64Array.from(row);
      const n0 = norm(v);
      if (n0 < 1e-12) { this.Q.length = keep; return false; }
      for (let pass = 0; pass < 2; pass++) {
        for (const q of this.Q) {
          let d = 0; for (let j = 0; j < this.n; j++) d += v[j] * q[j];
          if (d) for (let j = 0; j < this.n; j++) v[j] -= d * q[j];
        }
      }
      const nv = norm(v);
      if (nv < 1e-7 * n0) { this.Q.length = keep; return false; }
      for (let j = 0; j < this.n; j++) v[j] /= nv;
      this.Q.push(v);
    }
    return true;
  }
  get rank() { return this.Q.length; }
}

/** Jacobian rows of these constraints alone (no arc rows) at the sketch's current coordinates. */
function rowsOf(sketch, V, ents, constraints, withArcs = false) {
  const eqs = buildEquations({ entities: withArcs ? sketch.entities : [], constraints }, V, ents);
  const p = Float64Array.from(V.vals);
  return jacobian(eqs, p, V.vals.length);
}

/** Degrees of freedom and whether any constraint repeats another, from scratch. */
export function analyseDof(sketch) {
  const ents = entityMap(sketch);
  const V = buildVars(sketch);
  const space = new RowSpace(V.vals.length);
  const rows = rowsOf(sketch, V, ents, sketch.constraints || [], true);
  let redundant = 0;
  for (const r of rows) if (!space.tryAdd([r])) redundant += 1;
  return { dof: V.vals.length - space.rank, redundant, vars: V.vals.length };
}

/**
 * Add relations and dimensions until the sketch is fully defined (or nothing more can be added).
 * Changes `sketch` in place (constraints, and centerline entities for symmetry). Returns
 * {added: [constraint...], entities: [entity...], dof_before, dof_after, skipped?: reason}.
 */
export function autoDefine(sketch, opts = {}) {
  sketch.constraints = sketch.constraints || [];
  const before = analyseDof(sketch);
  const out = { added: [], entities: [], dof_before: before.dof, dof_after: before.dof };
  if (before.dof === 0) return out;
  if (before.vars > (opts.maxVars || MAX_VARS)) { out.skipped = `too large to define here (${before.vars} variables)`; return out; }

  const ents0 = entityMap(sketch);
  const pts = sketch.entities.filter((e) => e.type === 'point');
  const lines = sketch.entities.filter((e) => e.type === 'line');
  const curves = sketch.entities.filter((e) => e.type === 'circle' || e.type === 'arc');
  const P = (id) => (id === 'origin' ? [0, 0] : [ents0.get(id).x, ents0.get(id).y]);
  const radius = (e) => (e.type === 'circle' ? e.r : Math.hypot(P(e.start)[0] - P(e.center)[0], P(e.start)[1] - P(e.center)[1]));
  let ext = 1;
  for (const q of pts) ext = Math.max(ext, Math.abs(q.x), Math.abs(q.y));
  for (const c of curves) ext = Math.max(ext, radius(c));
  const tol = 1e-6 * ext;
  const near = (a, b) => Math.hypot(a[0] - b[0], a[1] - b[1]) < tol;
  const len = (l) => { const a = P(l.p1), b = P(l.p2); return Math.hypot(b[0] - a[0], b[1] - a[1]); };
  const isH = (l) => Math.abs(P(l.p1)[1] - P(l.p2)[1]) < tol && len(l) > tol;
  const isV = (l) => Math.abs(P(l.p1)[0] - P(l.p2)[0]) < tol && len(l) > tol;
  const ends = (e) => (e.type === 'line' ? [e.p1, e.p2] : e.type === 'arc' ? [e.start, e.end] : []);

  // names: D<n> after the highest the sketch already uses, ids auto_<n>
  let dn = 0;
  for (const c of sketch.constraints) { const m = /^D(\d+)$/.exec(c.name || ''); if (m) dn = Math.max(dn, +m[1]); }
  const used = new Set([...sketch.constraints.map((c) => c.id), ...sketch.entities.map((e) => e.id)]);
  let k = 0;
  const fresh = (stem) => { let id; do { id = `auto_${stem}${++k}`; } while (used.has(id)); used.add(id); return id; };

  // Relations already given, so the same one is not proposed again.
  const have = new Set(sketch.constraints.map((c) => `${c.type}:${[...c.refs].sort().join(',')}`));
  const hasRel = (type, refs) => have.has(`${type}:${[...refs].sort().join(',')}`);

  let V = buildVars(sketch);
  let ents = entityMap(sketch);
  let space = new RowSpace(V.vals.length);
  for (const r of rowsOf(sketch, V, ents, sketch.constraints, true)) space.tryAdd([r]);
  let dof = V.vals.length - space.rank;

  const tryAdd = (c) => {
    if (dof === 0) return false;
    if (c.type !== 'distance' && c.type !== 'diameter' && c.type !== 'radius' && c.type !== 'angle' && hasRel(c.type, c.refs)) return false;
    let rows;
    try { rows = rowsOf(sketch, V, ents, [c]); } catch (_) { return false; }
    if (!rows.length || !space.tryAdd(rows)) return false;
    c.id = fresh(c.type === 'distance' || c.type === 'diameter' || c.type === 'radius' || c.type === 'angle' ? 'dim' : 'rel');
    if (c.value !== undefined) c.name = `D${++dn}`;
    sketch.constraints.push(c);
    have.add(`${c.type}:${[...c.refs].sort().join(',')}`);
    out.added.push(c);
    dof -= rows.length;
    return true;
  };

  // ---- relations
  for (const q of pts) if (near(P(q.id), [0, 0])) tryAdd({ type: 'coincident', refs: [q.id, 'origin'] });
  for (let i = 0; i < pts.length; i++) for (let j = i + 1; j < pts.length; j++) {
    if (near(P(pts[i].id), P(pts[j].id))) tryAdd({ type: 'coincident', refs: [pts[i].id, pts[j].id] });
  }
  for (const l of lines) {
    if (isH(l)) tryAdd({ type: 'horizontal', refs: [l.id] });
    else if (isV(l)) tryAdd({ type: 'vertical', refs: [l.id] });
  }
  const onLine = (q, l) => {
    const a = P(l.p1), b = P(l.p2), L = len(l);
    if (L < tol) return false;
    const t = ((q[0] - a[0]) * (b[0] - a[0]) + (q[1] - a[1]) * (b[1] - a[1])) / (L * L);
    const d = Math.abs((q[0] - a[0]) * (b[1] - a[1]) - (q[1] - a[1]) * (b[0] - a[0])) / L;
    return d < tol && t > 1e-6 && t < 1 - 1e-6;
  };
  const pointIds = ['origin', ...pts.map((q) => q.id)];
  for (const l of lines) for (const pid of pointIds) {
    if (pid === l.p1 || pid === l.p2 || near(P(pid), P(l.p1)) || near(P(pid), P(l.p2))) continue;
    if (onLine(P(pid), l)) tryAdd({ type: 'coincident', refs: [pid, l.id] });
  }
  for (const c of curves) for (const pid of pointIds) {
    if (pid === c.center || ends(c).includes(pid)) continue;
    if (near(P(pid), P(c.center))) continue;
    if (Math.abs(Math.hypot(P(pid)[0] - P(c.center)[0], P(pid)[1] - P(c.center)[1]) - radius(c)) < tol) {
      if (c.type === 'arc') {
        // on the arc itself, not only its circle
        const a0 = Math.atan2(P(c.start)[1] - P(c.center)[1], P(c.start)[0] - P(c.center)[0]);
        let a1 = Math.atan2(P(c.end)[1] - P(c.center)[1], P(c.end)[0] - P(c.center)[0]);
        let a = Math.atan2(P(pid)[1] - P(c.center)[1], P(pid)[0] - P(c.center)[0]);
        if (a1 <= a0) a1 += 2 * Math.PI;
        if (a < a0) a += 2 * Math.PI;
        if (a > a1) continue;
      }
      tryAdd({ type: 'coincident', refs: [pid, c.id] });
    }
  }
  // tangent joints: a line or arc meeting an arc at a shared end, smoothly
  const segs = [...lines, ...curves.filter((c) => c.type === 'arc')];
  const tanAt = (e, pid) => {
    if (e.type === 'line') { const a = P(e.p1), b = P(e.p2); return [b[0] - a[0], b[1] - a[1]]; }
    const c = P(e.center), q = P(pid); return [-(q[1] - c[1]), q[0] - c[0]];
  };
  for (let i = 0; i < segs.length; i++) for (let j = i + 1; j < segs.length; j++) {
    const a = segs[i], b = segs[j];
    if (a.type === 'line' && b.type === 'line') continue;
    const joint = ends(a).find((q) => ends(b).includes(q));
    if (!joint) continue;
    const u = tanAt(a, joint), v = tanAt(b, joint);
    const cross = Math.abs(u[0] * v[1] - u[1] * v[0]) / ((Math.hypot(...u) * Math.hypot(...v)) || 1);
    if (cross < 1e-6) tryAdd({ type: 'tangent', refs: [a.id, b.id] });
  }
  for (let i = 0; i < curves.length; i++) for (let j = i + 1; j < curves.length; j++) {
    const a = curves[i], b = curves[j];
    if (a.center !== b.center && near(P(a.center), P(b.center))) tryAdd({ type: 'concentric', refs: [a.id, b.id] });
  }
  // the same size twice is one size: holes of a pattern, the arcs of a slot
  for (const kind of ['circle', 'arc']) {
    const list = curves.filter((c) => c.type === kind);
    for (let i = 0; i < list.length; i++) for (let j = 0; j < i; j++) {
      if (Math.abs(radius(list[i]) - radius(list[j])) < tol) { tryAdd({ type: 'equal', refs: [list[j].id, list[i].id] }); break; }
    }
  }
  const slanted = lines.filter((l) => !isH(l) && !isV(l) && len(l) > tol);
  for (let i = 0; i < slanted.length; i++) for (let j = i + 1; j < slanted.length; j++) {
    const a = slanted[i], b = slanted[j];
    const u = tanAt(a), v = tanAt(b);
    const nu = Math.hypot(...u), nv = Math.hypot(...v);
    const cross = (u[0] * v[1] - u[1] * v[0]) / (nu * nv), dot = (u[0] * v[0] + u[1] * v[1]) / (nu * nv);
    if (Math.abs(dot) < 1e-6 && ends(a).some((q) => ends(b).includes(q))) tryAdd({ type: 'perpendicular', refs: [a.id, b.id] });
    else if (Math.abs(cross) < 1e-6) {
      if (onLineInf(P(b.p1), a) && onLineInf(P(b.p2), a)) tryAdd({ type: 'collinear', refs: [a.id, b.id] });
      else tryAdd({ type: 'parallel', refs: [a.id, b.id] });
    }
  }
  function onLineInf(q, l) {
    const a = P(l.p1), b = P(l.p2), L = len(l);
    return Math.abs((q[0] - a[0]) * (b[1] - a[1]) - (q[1] - a[1]) * (b[0] - a[0])) / L < tol;
  }
  // the origin at the middle of a line (a centred edge)
  for (const l of lines) {
    const a = P(l.p1), b = P(l.p2);
    if (near([(a[0] + b[0]) / 2, (a[1] + b[1]) / 2], [0, 0]) && l.p1 !== 'origin' && l.p2 !== 'origin') tryAdd({ type: 'midpoint', refs: ['origin', l.id] });
  }
  // symmetry about the origin: a centerline from the origin to the middle of the longest centred edge
  const symmetric = (axis) => {
    const cand = lines.filter((l) => !l.construction && (axis === 'v' ? isH(l) : isV(l))).filter((l) => {
      const a = P(l.p1), b = P(l.p2), m = [(a[0] + b[0]) / 2, (a[1] + b[1]) / 2];
      return Math.abs(axis === 'v' ? m[0] : m[1]) < tol && !near(m, [0, 0]);
    }).sort((x, y) => len(y) - len(x));
    for (const l of cand) {
      if (dof === 0) return;
      const a = P(l.p1), b = P(l.p2);
      const m = { id: fresh('mid'), type: 'point', x: (a[0] + b[0]) / 2, y: (a[1] + b[1]) / 2 };
      const cl = { id: fresh('cl'), type: 'line', p1: 'origin', p2: m.id, construction: true };
      const rels = [{ type: 'midpoint', refs: [m.id, l.id] }, { type: axis === 'v' ? 'vertical' : 'horizontal', refs: [cl.id] }];
      const trial = { entities: [...sketch.entities, m, cl], constraints: [...sketch.constraints, ...rels] };
      const r = analyseDof(trial);
      if (r.redundant === 0 && r.dof < dof) {
        sketch.entities.push(m, cl);
        for (const c of rels) { c.id = fresh('rel'); sketch.constraints.push(c); out.added.push(c); }
        out.entities.push(m, cl);
        V = buildVars(sketch); ents = entityMap(sketch);
        space = new RowSpace(V.vals.length);
        for (const row of rowsOf(sketch, V, ents, sketch.constraints, true)) space.tryAdd([row]);
        dof = V.vals.length - space.rank;
        return;
      }
    }
  };
  symmetric('v');
  symmetric('h');

  // ---- dimensions
  const round = (x) => Math.round(x * 1e6) / 1e6;
  for (const c of curves) {
    if (c.type === 'circle') tryAdd({ type: 'diameter', refs: [c.id], value: round(2 * radius(c)) });
    else tryAdd({ type: 'radius', refs: [c.id], value: round(radius(c)) });
  }
  const byLength = [...lines].filter((l) => !l.construction && len(l) > tol).sort((a, b) => len(b) - len(a));
  for (const l of byLength) tryAdd({ type: 'distance', refs: [l.id], value: round(len(l)) });
  // slanted lines: an angle to a horizontal or vertical line they meet, else to any line they meet
  const angle = (a, b) => {
    const u = tanAt(a), v = tanAt(b);
    return Math.abs(Math.atan2(u[0] * v[1] - u[1] * v[0], u[0] * v[0] + u[1] * v[1])) * 180 / Math.PI;
  };
  for (const l of slanted) {
    // lines it meets first (horizontal or vertical ones before slanted), then any horizontal or vertical line
    const meet = lines.filter((m) => m !== l && ends(m).some((q) => ends(l).includes(q)));
    meet.sort((x, y) => (isH(y) || isV(y) ? 1 : 0) - (isH(x) || isV(x) ? 1 : 0));
    for (const m of lines) if (m !== l && (isH(m) || isV(m)) && !meet.includes(m)) meet.push(m);
    for (const m of meet) {
      const a = angle(l, m);
      if (a > 1e-3 && a < 180 - 1e-3 && tryAdd({ type: 'angle', refs: [m.id, l.id], value: round(a), supplement: false })) break;
    }
  }
  // positions from the origin: edges first (a line's distance), nearest first, then points
  const lineDist = (l) => {
    const a = P(l.p1), b = P(l.p2), L = len(l);
    return Math.abs(a[0] * (b[1] - a[1]) - a[1] * (b[0] - a[0])) / L;
  };
  const located = [...lines].filter((l) => (isH(l) || isV(l)) && lineDist(l) > tol).sort((a, b) => lineDist(a) - lineDist(b));
  for (const l of located) tryAdd({ type: 'distance', refs: ['origin', l.id], value: round(lineDist(l)) });
  // Points (hole centres first) from the datums: the origin when it lies inside the outline (a centred part, a
  // part drawn about its axis), else the outline's edge nearest the origin (the face the part is located by).
  const outline = lines.filter((l) => !l.construction);
  const datum = (axis) => {
    const along = outline.filter((l) => (axis === 'x' ? isV(l) : isH(l)));
    if (!along.length) return null;
    const at = (l) => P(l.p1)[axis === 'x' ? 0 : 1];
    const lo = Math.min(...along.map(at)), hi = Math.max(...along.map(at));
    if (lo < -tol && hi > tol) return null;  // the origin is inside: measure from it
    const best = along.reduce((m, l) => (Math.abs(at(l)) < Math.abs(at(m)) ? l : m));
    return Math.abs(at(best)) < tol ? null : best;
  };
  const dX = datum('x'), dY = datum('y');
  const centres = new Set(curves.map((c) => c.center));
  const order = [...pts].sort((a, b) => (centres.has(b.id) ? 1 : 0) - (centres.has(a.id) ? 1 : 0)
    || Math.hypot(a.x, a.y) - Math.hypot(b.x, b.y));
  for (const q of order) {
    const [x, y] = P(q.id);
    const fromX = dX && !ends(dX).includes(q.id) ? Math.abs(x - P(dX.p1)[0]) : null;
    if (fromX !== null && fromX > tol) tryAdd({ type: 'distance', refs: [dX.id, q.id], value: round(fromX) });
    if (Math.abs(x) > tol) tryAdd({ type: 'distance', refs: ['origin', q.id], value: round(Math.abs(x)), orient: 'horizontal' });
    else tryAdd({ type: 'vertical', refs: ['origin', q.id] });
    const fromY = dY && !ends(dY).includes(q.id) ? Math.abs(y - P(dY.p1)[1]) : null;
    if (fromY !== null && fromY > tol) tryAdd({ type: 'distance', refs: [dY.id, q.id], value: round(fromY) });
    if (Math.abs(y) > tol) tryAdd({ type: 'distance', refs: ['origin', q.id], value: round(Math.abs(y)), orient: 'vertical' });
    else tryAdd({ type: 'horizontal', refs: ['origin', q.id] });
  }
  // anything left (an arc's end on its circle, a slanted line's length): aligned distances between its points
  for (const l of lines) if (len(l) > tol) tryAdd({ type: 'distance', refs: [l.p1, l.p2], value: round(len(l)) });
  for (const c of curves.filter((e) => e.type === 'arc')) {
    for (const q of [c.start, c.end]) {
      const [x, y] = P(q);
      if (Math.abs(x) > tol) tryAdd({ type: 'distance', refs: ['origin', q], value: round(Math.abs(x)), orient: 'horizontal' });
      if (Math.abs(y) > tol) tryAdd({ type: 'distance', refs: ['origin', q], value: round(Math.abs(y)), orient: 'vertical' });
    }
  }
  out.dof_after = analyseDof(sketch).dof;
  for (const c of out.added) if (c.supplement === false) delete c.supplement;
  return out;
}
