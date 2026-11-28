"""Beat map for a music track, so trailer cuts land on the beat.

    python beats.py <wav> [--out beats.json]

Writes {"bpm", "beats": [s...], "downbeats": [s...], "duration"}. Method: spectral-flux onset envelope,
coarse tempo from its autocorrelation (60-180 BPM), then a fine comb search over tempo and phase, beats snapped to
the nearest onset peak within 40 ms, downbeats = the beat phase (of 4) with the most onset energy.
"""
from __future__ import annotations

import argparse
import json
import os
import subprocess
from pathlib import Path

import numpy as np

SR = 22050
HOP = 128
FFMPEG = os.path.expandvars(r"%USERPROFILE%\AppData\Local\Microsoft\WinGet\Packages\Gyan.FFmpeg_Microsoft.Winget.Source_8wekyb3d8bbwe\ffmpeg-8.1.2-full_build\bin\ffmpeg.exe")


def load(path: str | Path, sr: int = SR) -> np.ndarray:
    raw = subprocess.run([FFMPEG, "-v", "error", "-i", str(path), "-ac", "1", "-ar", str(sr), "-f", "f32le", "-"],
                         capture_output=True, check=True).stdout
    return np.frombuffer(raw, dtype=np.float32)


def onset_envelope(y: np.ndarray, sr: int) -> np.ndarray:
    n = 1024
    win = np.hanning(n).astype(np.float32)
    frames = 1 + max(0, (len(y) - n) // HOP)
    idx = np.arange(n)[None, :] + HOP * np.arange(frames)[:, None]
    mag = np.abs(np.fft.rfft(y[idx] * win, axis=1))
    mag = np.log1p(100 * mag)
    flux = np.maximum(0.0, np.diff(mag, axis=0)).sum(axis=1)
    flux = np.concatenate([[0.0], flux])
    flux -= np.convolve(flux, np.ones(16) / 16, mode="same")  # remove the slow trend
    return np.maximum(flux, 0.0)


def _comb(env: np.ndarray, fps: float, period: float, phase: float) -> float:
    t = np.arange(phase, len(env) / fps, period)
    return float(np.interp(t * fps, np.arange(len(env)), env).sum() / max(1, len(t)))


def analyse(y: np.ndarray, sr: int = SR) -> dict:
    env = onset_envelope(y, sr)
    fps = sr / HOP
    # Frame i of the envelope compares STFT window i-1 with window i, centred at (i * HOP + n/2): shift to seconds.
    lag_offset = (1024 / 2) / sr
    ac = np.correlate(env, env, mode="full")[len(env) - 1:]
    lo, hi = int(fps * 60 / 200), int(fps * 60 / 50)
    lags = np.arange(lo, hi)
    bpm = 60.0 * fps / lags
    prior = np.exp(-0.5 * (np.log2(bpm / 120.0) / 0.9) ** 2)  # tempo-octave prior, as in standard beat trackers
    coarse = lags[int(np.argmax(ac[lo:hi] * prior))] / fps
    best = (-1.0, coarse, 0.0)
    for period in np.linspace(coarse * 0.98, coarse * 1.02, 81):
        for phase in np.arange(0, period, 1 / fps):
            s = _comb(env, fps, period, phase)
            if s > best[0]:
                best = (s, period, phase)
    _, period, phase = best
    duration = len(y) / sr
    grid = np.arange(phase, len(env) / fps, period)
    beats = []
    w = int(0.04 * fps)
    for t in grid:
        i = int(round(t * fps))
        a, b = max(0, i - w), min(len(env), i + w + 1)
        j = a + int(np.argmax(env[a:b])) if b > a and env[a:b].max() > 0 else i
        beats.append(j / fps + lag_offset - 0.5 / fps)
    beats = [round(float(b), 4) for b in beats if 0 <= b < duration]
    strength = [np.mean([env[min(len(env) - 1, int((beats[k] - lag_offset) * fps + 0.5))] for k in range(p, len(beats), 4)])
                for p in range(4)]
    first = int(np.argmax(strength))
    return {"bpm": round(60.0 / period, 2), "beats": beats, "downbeats": beats[first::4], "duration": round(duration, 3)}


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("wav")
    ap.add_argument("--out")
    a = ap.parse_args()
    r = analyse(load(a.wav))
    out = Path(a.out) if a.out else Path(a.wav).with_suffix(".beats.json")
    out.write_text(json.dumps(r, indent=1), encoding="utf-8")
    print(f"{Path(a.wav).name}: {r['bpm']} BPM, {len(r['beats'])} beats, first downbeat {r['downbeats'][0]:.3f} s -> {out}")


if __name__ == "__main__":
    main()
