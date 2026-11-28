import numpy as np

import edl
import sfx


def make_capture(root, name, frames, events):
    d = root / "captures/raw" / name
    d.mkdir(parents=True)
    for i in range(frames):
        (d / f"f{i:04d}.png").write_bytes(b"")
    (d / "events.txt").write_text(events, encoding="utf-8")


def test_events_in_the_window_land_on_the_trailer_clock(tmp_path, monkeypatch):
    monkeypatch.setattr(edl, "MARKETING", tmp_path)
    make_capture(tmp_path, "FP_corpse", 300, "30 strike Grave\n100 pickup 1\n250 drop 0\n")
    # 2 s shot starting 5 s into the trailer, filming FP_corpse from 3.0 s (frame 90): only the pickup is inside.
    shot = edl.Shot(id="FP_carry", start=5.0, end=7.0, raw={"clip": "FP_corpse", "in": 3.0})
    cues = sfx.cues_for([shot])
    assert [round(c.t, 3) for c in cues] == [round(5.0 + 10 / 30, 3)]
    assert "Pick Up Organic" in cues[0].src


def test_a_strike_gets_a_whoosh_just_before_the_hit(tmp_path, monkeypatch):
    monkeypatch.setattr(edl, "MARKETING", tmp_path)
    make_capture(tmp_path, "FP_dig_bare", 90, "45 strike Grave\n")
    shot = edl.Shot(id="FP_dig_bare", start=0.0, end=3.0, raw={})
    cues = sfx.cues_for([shot])
    assert [c.src.split("/")[1] for c in cues] == ["Swing whoosh", "Bare hands scooping"]
    assert cues[0].t < cues[1].t == 1.5


def test_minion_openings_and_deposits_are_ignored(tmp_path, monkeypatch):
    monkeypatch.setattr(edl, "MARKETING", tmp_path)
    make_capture(tmp_path, "FP_deposit", 150, "8 open X\n20 deposit 1\n40 drop 2\n52 deposit 1\n120 deposit 1\n")
    shot = edl.Shot(id="FP_deposit", start=0.0, end=5.0, raw={})
    cues = sfx.cues_for([shot])
    # the toss: whoosh, the portal draws it in 0.35 s later, the first coin jingle at 0.45 s; nothing for 8, 20, 52, 120
    assert [round(c.t * 30, 1) for c in cues] == [40.0, 50.5, 53.5]


def test_shot_cues_follow_the_shot_id_and_stop_at_its_end(tmp_path, monkeypatch):
    monkeypatch.setattr(edl, "MARKETING", tmp_path)
    shot = edl.Shot(id="TITLE", start=30.0, end=36.0, raw={"clip": "W_portal_fog"})
    cues = sfx.cues_for([shot])
    assert [(c.t, c.gain) for c in cues] == [(30.0, -2)]


def test_levels_follow_the_music_under_each_cue(monkeypatch):
    # a cue at 0 s over loud music and one at 1 s over quiet music: the same relative gain, 20 dB apart in absolute level
    music = np.concatenate([np.full(sfx.SR, 0.5, np.float32), np.full(sfx.SR, 0.05, np.float32)])
    monkeypatch.setattr(sfx, "_read", lambda p, ff: np.full(sfx.SR, 0.1, np.float32))
    g = sfx.levels([sfx.Cue(0.0, "x.wav", -3), sfx.Cue(1.0, "x.wav", -3)], music, "ffmpeg")
    assert round(g[0] - g[1], 1) == 20.0
    assert round(g[0], 1) == round(20 * np.log10(0.5) - 3 - 20 * np.log10(0.1), 1)


def test_every_cue_file_exists():
    files = {f for v in sfx.SHOT_CUES.values() for _, f, _ in v}
    files |= set(sfx.SHOVEL + sfx.HANDS + sfx.WHOOSH + sfx.PICKUP + sfx.DRAWN + sfx.RISE + sfx.SUMMON + sfx.OPEN
                 + [sfx.WIND, sfx.BODY, sfx.COINS])
    missing = [f for f in files if not (sfx.OVANI / f).is_file()]
    assert not missing, missing
