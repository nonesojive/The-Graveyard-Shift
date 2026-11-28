from pathlib import Path

import pytest

import edl

TRAILERS = Path(__file__).resolve().parent.parent / "trailers"
NAMES = ["recruitment", "growth", "spooky"]


def test_shot_times_follow_beats():
    e = {"bpm": 120.0, "music": [{"src": "x.wav", "from": 0, "to": 10}], "end_at": 3.0,
         "shots": [{"id": "A", "beats": 2}, {"id": "B", "beats": 4, "full_id": "B2"}]}
    demo = edl.resolve(e, "demo")
    assert [(s.id, s.start, s.end) for s in demo] == [("A", 0.0, 1.0), ("B", 1.0, 3.0)]
    assert edl.resolve(e, "full")[1].id == "B2"


def test_shot_bpm_overrides_the_trailers():
    e = {"bpm": 60.0, "music": [], "end_at": 2.5,
         "shots": [{"id": "A", "beats": 1}, {"id": "B", "beats": 2, "bpm": 80.0}]}
    assert [(s.start, s.end) for s in edl.resolve(e, "demo")] == [(0.0, 1.0), (1.0, 2.5)]


def test_full_card_overrides_card():
    e = {"bpm": 60, "music": [], "end_at": 1, "shots": [{"id": "T", "beats": 1, "card": {"text": "a"}, "full_card": {"text": "b"}}]}
    assert edl.resolve(e, "demo")[0].card["text"] == "a"
    assert edl.resolve(e, "full")[0].card["text"] == "b"


def test_music_timeline_places_silence():
    e = {"music": [{"src": "a.wav", "from": 0, "to": 5}, {"silence": 0.5}, {"src": "a.wav", "from": 20, "to": 23}]}
    t = edl.music_timeline(e)
    assert [round(x["at"], 3) for x in t] == [0.0, 5.0, 5.5]
    assert round(edl.music_length(e), 3) == 8.5


@pytest.mark.parametrize("name", NAMES)
def test_real_edl_is_consistent(name):
    e = edl.load(TRAILERS / name / "edl.json")
    for cut in ("demo", "full"):
        shots = edl.resolve(e, cut)
        assert abs(shots[-1].end - e["end_at"]) < 0.05, f"{name} {cut}: shots end {shots[-1].end:.2f}, end_at {e['end_at']}"
        assert 40.0 <= e["end_at"] <= 45.0
        title = next(s for s in shots if s.id == "TITLE")
        splice = edl.music_timeline(e)[-1]["at"]
        assert abs(title.start - splice) < 0.05, f"{name}: title at {title.start:.2f}, music returns at {splice:.2f}"
        assert e["end_at"] <= edl.music_length(e) + 0.05
        for s in shots:
            assert s.end - s.start >= 1.2, f"{name}: {s.id} is {s.end - s.start:.2f} s (a shot must read for 1.2 s)"
