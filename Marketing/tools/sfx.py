"""The sound-effects stem of a trailer cut (owner cleared the Ovani packs for trailers, 2026-11-23).

Three sources, all placed on the trailer's clock:
- game events the first-person captures logged (captures/raw/<id>/events.txt: "<frame> strike|open|pickup|drop|deposit
  <detail>"), inside the frames the cut uses;
- cues per capture id (SHOT_CUES: seconds into the shot) for wide and UI shots, plus the green rise beams found in the
  frames (rise shots);
- a quiet night-wind bed under the whole cut.
Levels are relative to the music: each cue's gain is dB against the music's RMS in the quarter second it plays over
(an impact sits ~3 dB under it, a whoosh ~12), so a cue reads the same over a loud chorus or a quiet bar.
Files come from the git-ignored Assets/_Game/Audio/Ovani (never copied anywhere public).
"""
from __future__ import annotations

import random
import subprocess
from dataclasses import dataclass
from pathlib import Path

import numpy as np
from PIL import Image

import edl

OVANI = edl.GAME / "Assets/_Game/Audio/Ovani"
FPS = 30
SR = 48000


@dataclass
class Cue:
    t: float      # seconds on the trailer's clock
    src: str      # path under OVANI
    gain: float   # dB relative to the music under it (render_sfx sets the real level)


D = "02 Digging/"
L = "03 Loot/"
W = "09 Workshop/"
A = "11 Ambience/"
SHOVEL = [D + "Shovel into dirt/Shovel A.wav", D + "Shovel into dirt/Dig A.wav", D + "Shovel into dirt/Shovel B.wav",
          D + "Shovel into dirt/Dig B.wav", D + "Shovel into dirt/Dig C.wav"]
HANDS = [D + "Bare hands scooping/Forage A.wav", D + "Bare hands scooping/Forage B.wav", D + "Bare hands scooping/Forage C.wav"]
WHOOSH = [D + "Swing whoosh/Air Whoosh Tiny A.wav", D + "Swing whoosh/Air Whoosh Tiny B.wav", D + "Swing whoosh/Air Whoosh Tiny C.wav"]
PICKUP = [L + "Pick up wood/Pick Up Wood B.wav", L + "Pick up metal/Pick Up Metal B.wav", L + "Pick up bones/Simple Bone Snap B.wav"]
BODY = L + "Pick up body/Pick Up Organic B.wav"
COINS = L + "Coin jingle/Coins Handle Many B.wav"
OPEN = [D + "Bare hands scooping/Mud Work B.wav", "06 Minions/Skeleton rises (earth)/Earth Lift C.wav"]
DRAWN = ["04 Portal/Loot drawn in/Air Reverse Fast A.wav", "04 Portal/Loot drawn in/Air Reverse Fast B.wav",
         "04 Portal/Loot drawn in/Air Reverse Fast C.wav"]
RISE = ["06 Minions/Skeleton rises (earth)/Earth Lift C.wav", "06 Minions/Skeleton rises/Body Crackle.wav"]
SUMMON = ["07 Graves/Grave summoned/Earth Whoosh A.wav", "07 Graves/Grave summoned/Earth Whoosh B.wav",
          "07 Graves/Grave summoned/Earth Whoosh C.wav"]
WIND = A + "Graveyard night/Eerie Wind Loop A.wav"

# Per capture id (or shot id): (seconds into the shot, file, dB relative to the music). Wide shots log no events.
SHOT_CUES: dict[str, list[tuple[float, str, float]]] = {
    "UI_tree": [(0.05, W + "Tree open close/Close Journal A.wav", -6)],
    "UI_newspaper": [(0.05, W + "Paper unfold/Open Map A.wav", -5)],
    "W_workshop_gary": [(0.0, A + "Workshop/Brewing Potion A.wav", -12), (0.6, A + "Workshop/Dungeon Drip A.wav", -9)],
    "BUTTON_mailman": [(0.1, W + "Paper unfold/Pick Up Paper A.wav", -6), (0.7, A + "Workshop/Dungeon Drip B.wav", -10)],
    "W_mound_twitch": [(0.8, "06 Minions/Skeleton rises (earth)/Earth Lift C.wav", -8)],
    "TITLE": [(0.0, D + "Tree fall thud/Large Stones Impact B.wav", -2)],
    "W_district_open": [(0.3, A + "Wind gusts/High Mountain Wind Gust A.wav", -12)],
}
# Shots whose green rise or summon beams are found in the frames (one cue per onset).
BEAMS = {"W_rise": RISE, "W_rise_close": RISE, "W_yard_dusk": SUMMON}
BED_DB = -22.0  # the wind bed against the whole cut's music RMS


def read_events(capture: str) -> list[tuple[int, str, str]]:
    p = edl.MARKETING / "captures/raw" / capture / "events.txt"
    if not p.is_file():
        return []
    out = []
    for line in p.read_text(encoding="utf-8").splitlines():
        parts = line.split(maxsplit=2)
        if len(parts) >= 2 and parts[0].isdigit():
            out.append((int(parts[0]), parts[1], parts[2] if len(parts) > 2 else ""))
    return out


def window(shot: edl.Shot) -> tuple[str, int, int]:
    """The capture a shot uses and its first frame and frame count, as cut.shot_frames picks them."""
    capture = shot.raw.get("clip", shot.id)
    raw = edl.MARKETING / "captures/raw" / capture
    total = len(list(raw.glob("f*.png"))) if raw.is_dir() else 0
    n = round((shot.end - shot.start) * FPS)
    off = round(shot.raw["in"] * FPS) if "in" in shot.raw else max(0, (total - n) // 2)
    off = min(off, max(0, total - n))
    return capture, off, n


def beam_onsets(capture: str, off: int, n: int, jump: float = 0.004) -> list[int]:
    """Frames (relative to off) where the share of bright green pixels jumps: a rise or summon beam appearing."""
    raw = edl.MARKETING / "captures/raw" / capture
    prev, hits = None, []
    for i in range(n):
        f = raw / f"f{off + i:04d}.png"
        if not f.is_file():
            break
        px = np.asarray(Image.open(f).convert("RGB").resize((160, 90)), dtype=np.float32)
        r, g, b = px[..., 0], px[..., 1], px[..., 2]
        share = float(np.mean((g > 150) & (g > r * 1.4) & (g > b * 1.2)))
        if prev is not None and share - prev > jump and (not hits or i - hits[-1] > 12):
            hits.append(i)
        prev = share
    return hits


def cues_for(shots: list[edl.Shot], seed: int = 7) -> list[Cue]:
    rng = random.Random(seed)
    out: list[Cue] = []
    for shot in shots:
        capture, off, n = window(shot)
        base = shot.start
        hands = capture == "FP_dig_bare"
        corpse = capture == "FP_corpse"
        coin_done = False
        events = read_events(capture)
        # Grave.Opened fires for the minions' graves too: keep an opening only on a player strike's frame. Deposits are
        # skipped: the toss carries the portal's draw-in (the deposit often lands after the cut).
        strikes = {f for f, k, _ in events if k == "strike"}
        for frame, kind, _ in events:
            if not off <= frame < off + n:
                continue
            t = base + (frame - off) / FPS
            if kind == "strike":
                out.append(Cue(max(base, t - 0.12), rng.choice(WHOOSH), -12))
                out.append(Cue(t, rng.choice(HANDS if hands else SHOVEL), -3))
            elif kind == "open" and frame in strikes:
                out.append(Cue(t, OPEN[0], -5))
                out.append(Cue(t + 0.05, OPEN[1], -4))
            elif kind == "pickup":
                out.append(Cue(t, BODY if corpse else rng.choice(PICKUP), -4))
            elif kind == "drop":
                out.append(Cue(t, rng.choice(WHOOSH), -7))
                out.append(Cue(t + 0.35, rng.choice(DRAWN), -5))
                if not coin_done:
                    out.append(Cue(t + 0.45, COINS, -9))
                    coin_done = True
        # cues by the shot's own id (TITLE over another shot's footage) and by the capture it films
        for key in dict.fromkeys((shot.id, capture)):
            for at, src, gain in SHOT_CUES.get(key, []):
                if at < shot.end - shot.start:
                    out.append(Cue(base + at, src, gain))
        if capture in BEAMS:
            files = BEAMS[capture]
            for k, i in enumerate(beam_onsets(capture, off, n)):
                out.append(Cue(base + i / FPS, files[k % len(files)], -3))
    # overlapping shot windows (an action cut) would play the same kind of sound twice: keep the first within 0.5 s
    kept: list[Cue] = []
    for c in sorted(out, key=lambda c: c.t):
        folder = c.src.rsplit("/", 1)[0]
        if any(k.src.rsplit("/", 1)[0] == folder and c.t - k.t < 0.5 for k in kept):
            continue
        kept.append(c)
    return kept


def _read(path: Path, ffmpeg: str) -> np.ndarray:
    b = subprocess.run([ffmpeg, "-v", "error", "-i", str(path), "-f", "f32le", "-ac", "1", "-ar", str(SR), "-"],
                       capture_output=True, check=True).stdout
    return np.frombuffer(b, np.float32)


def _rms_db(x: np.ndarray) -> float:
    return float(20 * np.log10(np.sqrt(np.mean(np.square(x))) + 1e-9)) if len(x) else -120.0


def levels(cues: list[Cue], music: np.ndarray, ffmpeg: str) -> list[float]:
    """The absolute gain (dB) for each cue: its RMS over its first quarter second lands `gain` dB from the music's RMS
    over the same quarter second (music under -40 dB counts as -40, so a cue in a silence stays modest)."""
    out, cache = [], {}
    q = SR // 4
    for c in cues:
        if c.src not in cache:
            cache[c.src] = _rms_db(_read(OVANI / c.src, ffmpeg)[:q])
        a = int(c.t * SR)
        m = max(_rms_db(music[a:a + q]), -40.0)
        out.append(float(np.clip(m + c.gain - cache[c.src], -40.0, 30.0)))
    return out


def render_sfx(cues: list[Cue], length: float, out_wav: Path, ffmpeg: str, music_wav: Path):
    """All cues and the wind bed, levelled against the music (music_wav), mixed into one 48 kHz stereo WAV."""
    music = _read(music_wav, ffmpeg)
    bed = float(np.clip(_rms_db(music) + BED_DB - _rms_db(_read(OVANI / WIND, ffmpeg)), -40.0, 30.0))
    inputs = ["-stream_loop", "-1", "-i", str(OVANI / WIND)]
    parts = [f"[0:a]atrim=0:{length},asetpts=PTS-STARTPTS,aresample={SR},aformat=channel_layouts=stereo,"
             f"volume={bed:.2f}dB,afade=t=in:d=1.5,afade=t=out:st={max(0, length - 2)}:d=2[b]"]
    labels = ["[b]"]
    for k, (c, g) in enumerate(zip(cues, levels(cues, music, ffmpeg)), start=1):
        src = OVANI / c.src
        if not src.is_file():
            raise FileNotFoundError(src)
        inputs += ["-i", str(src)]
        ms = max(0, round(c.t * 1000))
        parts.append(f"[{k}:a]aresample={SR},aformat=channel_layouts=stereo,volume={g:.2f}dB,adelay={ms}|{ms}[c{k}]")
        labels.append(f"[c{k}]")
    graph = ";".join(parts) + f";{''.join(labels)}amix=inputs={len(labels)}:normalize=0:dropout_transition=0,atrim=0:{length}[o]"
    subprocess.run([ffmpeg, "-v", "error", "-y", *inputs, "-filter_complex", graph, "-map", "[o]", "-ar", str(SR), "-ac", "2",
                    "-c:a", "pcm_f32le", str(out_wav)], check=True)  # float: stacked cues may pass 0 dBFS before loudnorm
