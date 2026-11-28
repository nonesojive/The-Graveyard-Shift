import numpy as np

import beats


def click_track(bpm: float, seconds: float, sr: int = 22050, offset: float = 0.25, accent_every: int = 4):
    y = np.zeros(int(seconds * sr), dtype=np.float32)
    period = 60.0 / bpm
    t, i = offset, 0
    click = np.hanning(int(0.01 * sr)).astype(np.float32)
    while t < seconds - 0.02:
        s = int(t * sr)
        y[s:s + len(click)] += click * (1.0 if i % accent_every == 0 else 0.5)
        t += period
        i += 1
    return y, sr


def test_finds_tempo_of_click_track():
    y, sr = click_track(120.0, 20.0)
    r = beats.analyse(y, sr)
    assert abs(r["bpm"] - 120.0) < 1.0


def test_beats_land_on_clicks():
    y, sr = click_track(100.0, 20.0, offset=0.4)
    r = beats.analyse(y, sr)
    expected = 0.4 + np.arange(30) * 0.6
    got = np.array(r["beats"][:30])
    assert np.max(np.abs(got - expected)) < 0.03


def test_downbeats_every_four_beats_on_the_accent():
    y, sr = click_track(120.0, 20.0, offset=0.25)
    r = beats.analyse(y, sr)
    assert abs(r["downbeats"][0] - 0.25) < 0.03
    assert abs((r["downbeats"][1] - r["downbeats"][0]) - 2.0) < 0.03
