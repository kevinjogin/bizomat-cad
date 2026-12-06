"""Fully defined sketches and feature order for SOLIDWORKS (sw_tools._solve, define.js, _position_arg)."""

import pytest

from opensketch import sw_tools


def _plate(constraints=None):
    pts = [("a", 0, 0), ("b", 80, 0), ("c", 80, 40), ("d", 0, 40), ("h", 20, 20)]
    ents = [{"id": i, "type": "point", "x": x, "y": y} for i, x, y in pts]
    ents += [{"id": f"l{k}", "type": "line", "p1": p, "p2": q} for k, (p, q) in
             enumerate([("a", "b"), ("b", "c"), ("c", "d"), ("d", "a")], 1)]
    ents.append({"id": "hole", "type": "circle", "center": "h", "r": 4})
    return {"id": "s1", "type": "sketch", "name": "Sketch1", "plane": {"ref": "Front Plane"},
            "entities": ents, "constraints": constraints or []}


def test_auto_makes_every_sketch_fully_defined_and_says_what_it_added():
    feats, problems, notes = sw_tools._solve([_plate()])
    assert problems == []
    sk = feats[0]
    assert notes["s1"]["status"] == "fully" and notes["s1"]["dof"] == 0
    added = notes["s1"]["auto_defined"]
    assert "D1 = 8 (diameter hole)" in added
    assert any(a.startswith("D2 = 80 ") for a in added) and any(a.startswith("D3 = 40 ") for a in added)
    assert sk["define"] is True
    dims = [c for c in sk["constraints"] if c.get("value") is not None]
    assert [c["name"] for c in dims] == [f"D{i}" for i in range(1, len(dims) + 1)]
    assert {"type": "coincident", "refs": ["a", "origin"]}.items() <= next(
        c for c in sk["constraints"] if c["refs"] == ["a", "origin"]).items()


def test_strict_refuses_an_under_defined_sketch_and_names_what_is_free():
    _, problems, _ = sw_tools._solve([_plate()], "strict")
    assert len(problems) == 1 and "under defined" in problems[0] and "Sketch1" in problems[0]


def test_off_sends_the_sketch_as_written():
    feats, problems, notes = sw_tools._solve([_plate()], "off")
    assert problems == [] and feats[0]["constraints"] == [] and "define" not in feats[0]
    assert notes["s1"]["status"] == "under"


def test_a_fully_defined_sketch_is_left_as_written():
    full = [{"id": "o", "type": "coincident", "refs": ["a", "origin"]}]
    full += [{"id": f"r{k}", "type": t, "refs": [l]} for k, (t, l) in
             enumerate([("horizontal", "l1"), ("vertical", "l2"), ("horizontal", "l3"), ("vertical", "l4")])]
    full += [{"id": "w", "name": "W", "type": "distance", "refs": ["l1"], "value": 80},
             {"id": "t", "name": "T", "type": "distance", "refs": ["l2"], "value": 40},
             {"id": "dh", "name": "DH", "type": "diameter", "refs": ["hole"], "value": 8},
             {"id": "x", "name": "X", "type": "distance", "refs": ["l4", "h"], "value": 20},
             {"id": "y", "name": "Y", "type": "distance", "refs": ["l1", "h"], "value": 20}]
    feats, problems, notes = sw_tools._solve([_plate(full)])
    assert problems == [] and notes["s1"]["status"] == "fully"
    assert "auto_defined" not in notes["s1"] and len(feats[0]["constraints"]) == len(full)


@pytest.mark.parametrize("given,sent", [(None, "auto"), ("auto", "auto"), ("end", "end"),
                                        ({"before": " Fillet1 "}, {"before": "Fillet1"}), ({"after": "Cut-Extrude2"}, {"after": "Cut-Extrude2"})])
def test_positions(given, sent):
    assert sw_tools._position_arg(given) == sent


@pytest.mark.parametrize("bad", ["top", {"before": ""}, {"before": "A", "after": "B"}, {"under": "Fillet1"}, 3])
def test_bad_positions_are_refused(bad):
    with pytest.raises(ValueError):
        sw_tools._position_arg(bad)


def test_the_guide_teaches_professional_practice():
    g = sw_tools.sw_get_guide()
    for words in ("fully defined", "fillets and chamfers", "design intent", "rollback", "position"):
        assert words in g, words
