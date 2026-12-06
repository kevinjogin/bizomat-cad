// Fully Define (opensketch/solver/define.js): node --test tests/js
import test from 'node:test';
import assert from 'node:assert/strict';
import { solveSketch } from '../../opensketch/solver/solver.js';
import { autoDefine, analyseDof } from '../../opensketch/solver/define.js';

const pt = (id, x, y) => ({ id, type: 'point', x, y });
const ln = (id, p1, p2, extra = {}) => ({ id, type: 'line', p1, p2, ...extra });

function rect(x0, y0, x1, y1) {
  return {
    entities: [pt('a', x0, y0), pt('b', x1, y0), pt('c', x1, y1), pt('d', x0, y1),
      ln('l1', 'a', 'b'), ln('l2', 'b', 'c'), ln('l3', 'c', 'd'), ln('l4', 'd', 'a')],
    constraints: [],
  };
}

/** Fully defined, nothing repeated, and the geometry exactly where it was drawn. */
function check(s) {
  const before = JSON.stringify(s.entities.filter((e) => e.type === 'point').map((e) => [e.id, e.x, e.y]));
  const d = autoDefine(s);
  assert.equal(d.dof_after, 0, JSON.stringify(d.added));
  const r = solveSketch(s);
  assert.equal(r.status, 'fully');
  assert.equal(analyseDof(s).redundant, 0);
  const after = s.entities.filter((e) => e.type === 'point' && !e.id.startsWith('auto_')).map((e) => [e.id, e.x, e.y]);
  for (const [id, x, y] of JSON.parse(before)) {
    const q = after.find((a) => a[0] === id);
    assert.ok(Math.abs(q[1] - x) < 1e-6 && Math.abs(q[2] - y) < 1e-6, `${id} moved`);
  }
  return d;
}
const dims = (d) => d.added.filter((c) => c.value !== undefined);
const has = (d, type, refs) => d.added.some((c) => c.type === type && c.refs.join() === refs.join());

test('a plate on the origin: corner on the origin, overall sizes, equal holes from the datums', () => {
  const s = rect(0, 0, 80, 40);
  s.entities.push(pt('h1', 15, 10), { id: 'c1', type: 'circle', center: 'h1', r: 3 },
    pt('h2', 65, 10), { id: 'c2', type: 'circle', center: 'h2', r: 3 });
  const d = check(s);
  assert.ok(has(d, 'coincident', ['a', 'origin']));
  assert.ok(has(d, 'equal', ['c1', 'c2']));
  assert.equal(dims(d).filter((c) => c.type === 'diameter').length, 1, 'one diameter for equal holes');
  assert.deepEqual(dims(d).slice(1, 3).map((c) => c.value), [80, 40], 'overall sizes before details');
  assert.deepEqual(dims(d).map((c) => c.name), dims(d).map((_, i) => `D${i + 1}`));
});

test('a centred plate is symmetric about the origin with centerlines', () => {
  const s = rect(-40, -20, 40, 20);
  const d = check(s);
  const cls = d.entities.filter((e) => e.type === 'line');
  assert.equal(cls.length, 2);
  assert.ok(cls.every((l) => l.construction && l.p1 === 'origin'));
  assert.deepEqual(dims(d).map((c) => c.value), [80, 40]);
});

test('an offset plate is located from the origin by its nearest edges, holes from the edges', () => {
  const s = rect(10, 5, 90, 45);
  s.entities.push(pt('h1', 25, 15), { id: 'c1', type: 'circle', center: 'h1', r: 3 });
  const d = check(s);
  assert.ok(has(d, 'distance', ['origin', 'l1']) && has(d, 'distance', ['origin', 'l4']));
  assert.ok(has(d, 'distance', ['l4', 'h1']) && has(d, 'distance', ['l1', 'h1']));
});

test('a slot: tangent arcs, equal radii, one radius', () => {
  const s = {
    entities: [pt('c1', 0, 0), pt('c2', 30, 0), pt('a', 0, -5), pt('b', 30, -5), pt('c', 30, 5), pt('d', 0, 5),
      ln('l1', 'a', 'b'), { id: 'r1', type: 'arc', center: 'c2', start: 'b', end: 'c' }, ln('l2', 'c', 'd'),
      { id: 'r2', type: 'arc', center: 'c1', start: 'd', end: 'a' }],
    constraints: [],
  };
  const d = check(s);
  assert.equal(d.added.filter((c) => c.type === 'tangent').length >= 2, true);
  assert.equal(dims(d).filter((c) => c.type === 'radius').length, 1);
});

test('a chamfered corner: defined by its edges, no closed chain', () => {
  const s = {
    entities: [pt('a', 0, 0), pt('b', 50, 0), pt('c', 50, 25), pt('e', 40, 35), pt('d', 0, 35),
      ln('l1', 'a', 'b'), ln('l2', 'b', 'c'), ln('l3', 'c', 'e'), ln('l4', 'e', 'd'), ln('l5', 'd', 'a')],
    constraints: [],
  };
  const d = check(s);
  assert.equal(dims(d).length, 4, 'five edges, one on the origin: four sizes');
});

test('a tilted rectangle: perpendicular and parallel edges, one angle', () => {
  const c = Math.cos(Math.PI / 6), n = Math.sin(Math.PI / 6);
  const at = (u, v) => [10 + u * c - v * n, 5 + u * n + v * c];
  const s = {
    entities: [pt('a', ...at(0, 0)), pt('b', ...at(30, 0)), pt('c', ...at(30, 10)), pt('d', ...at(0, 10)),
      ln('l1', 'a', 'b'), ln('l2', 'b', 'c'), ln('l3', 'c', 'd'), ln('l4', 'd', 'a'), ln('ref', 'origin', 'e'), pt('e', 20, 0)],
    constraints: [],
  };
  const d = check(s);
  assert.ok(d.added.some((x) => x.type === 'perpendicular'));
  assert.ok(d.added.some((x) => x.type === 'angle'));
});

test('a sketch already fully defined is left alone', () => {
  const s = rect(0, 0, 10, 5);
  s.constraints = [{ id: 'k', type: 'coincident', refs: ['a', 'origin'] }, { id: 'h1', type: 'horizontal', refs: ['l1'] },
    { id: 'h2', type: 'horizontal', refs: ['l3'] }, { id: 'v1', type: 'vertical', refs: ['l2'] }, { id: 'v2', type: 'vertical', refs: ['l4'] },
    { id: 'D1', name: 'D1', type: 'distance', refs: ['l1'], value: 10 }, { id: 'D2', name: 'D2', type: 'distance', refs: ['l2'], value: 5 }];
  const d = autoDefine(s);
  assert.equal(d.added.length, 0);
  assert.equal(d.dof_before, 0);
});

test('names continue after the sketch\'s own dimensions; given relations are kept', () => {
  const s = rect(0, 0, 10, 5);
  s.constraints = [{ id: 'mine', name: 'D7', type: 'distance', refs: ['l1'], value: 10 }, { id: 'h', type: 'horizontal', refs: ['l1'] }];
  const d = check(s);
  assert.ok(!has(d, 'horizontal', ['l1']));
  assert.ok(dims(d).every((c) => +c.name.slice(1) > 7));
  assert.ok(!dims(d).some((c) => c.refs.join() === 'l1'), 'the width is not dimensioned twice');
});

test('a revolve profile with its axis on the origin', () => {
  const s = {
    entities: [pt('a', 0, 0), pt('b', 20, 0), pt('c', 20, 10), pt('e', 12, 10), pt('f', 12, 40), pt('g', 0, 40),
      ln('l1', 'a', 'b'), ln('l2', 'b', 'c'), ln('l3', 'c', 'e'), ln('l4', 'e', 'f'), ln('l5', 'f', 'g'), ln('l6', 'g', 'a'),
      ln('ax', 'origin', 'g', { construction: true })],
    constraints: [],
  };
  check(s);
});
