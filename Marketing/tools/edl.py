"""Trailer edit lists (trailers/<name>/edl.json): shots timed in beats of the track, the music edit, demo/full variants.

Shot fields: id, beats, card, ph (placeholder still for the animatic), dim; full_id / full_card / full_ph replace them
in the full cut. Music: a list of {"src", "from", "to"} segments and {"silence": seconds} gaps, played back to back.
"""
from __future__ import annotations

import json
from dataclasses import dataclass, field
from pathlib import Path

MARKETING = Path(__file__).resolve().parent.parent
GAME = MARKETING.parent


@dataclass
class Shot:
    id: str
    start: float
    end: float
    card: dict | None = None
    ph: str | None = None
    dim: float = 0.0
    raw: dict = field(default_factory=dict)


def load(path: str | Path) -> dict:
    return json.loads(Path(path).read_text(encoding="utf-8"))


def resolve(e: dict, cut: str) -> list[Shot]:
    t, out = 0.0, []
    for s in e["shots"]:
        full = cut == "full"
        # "bpm" on a shot: timed in another track's beats (spooky switches to the recruitment track mid-film).
        dur = s["beats"] * 60.0 / s.get("bpm", e["bpm"])
        out.append(Shot(id=s.get("full_id", s["id"]) if full else s["id"], start=round(t, 4), end=round(t + dur, 4),
                        card=s.get("full_card", s.get("card")) if full else s.get("card"),
                        ph=s.get("full_ph", s.get("ph")) if full else s.get("ph"), dim=s.get("dim", 0.0), raw=s))
        t += dur
    return out


def music_timeline(e: dict) -> list[dict]:
    """Each music element with its start time on the trailer's clock ("at")."""
    t, out = 0.0, []
    for m in e["music"]:
        out.append(dict(m, at=t))
        t += m["silence"] if "silence" in m else m["to"] - m["from"]
    return out


def music_length(e: dict) -> float:
    tl = music_timeline(e)
    if not tl:
        return 0.0
    last = tl[-1]
    return last["at"] + (last["silence"] if "silence" in last else last["to"] - last["from"])


def render_music(e: dict, out_wav: Path, ffmpeg: str, end_at: float | None = None):
    """The music edit as a 48 kHz stereo WAV: segments with 8 ms fades at each splice, silences as digital near-zero
    (-80 dB noise floor, never true zero), trimmed to end_at."""
    inputs, parts = [], []
    for i, m in enumerate(e["music"]):
        if "silence" in m:
            # room tone, not digital silence: about -75 dBFS RMS (a hole under -90 dB reads as a dropout)
            parts.append(f"anoisesrc=d={m['silence']}:c=pink:r=48000:a=0.0006,lowpass=f=900,aformat=channel_layouts=stereo[p{i}]")
        else:
            inputs += ["-i", str(MARKETING / m["src"])]
            k = len(inputs) // 2 - 1
            d = m["to"] - m["from"]
            parts.append(f"[{k}:a]atrim={m['from']}:{m['to']},asetpts=PTS-STARTPTS,aresample=48000,"
                         f"afade=t=in:d=0.008,afade=t=out:st={max(0, d - 0.008)}:d=0.008[p{i}]")
    labels = "".join(f"[p{i}]" for i in range(len(e["music"])))
    graph = ";".join(parts) + f";{labels}concat=n={len(e['music'])}:v=0:a=1[m]"
    if end_at:
        graph += f";[m]atrim=0:{end_at}[o]"
    import subprocess
    subprocess.run([ffmpeg, "-v", "error", "-y", *inputs, "-filter_complex", graph, "-map", "[o]" if end_at else "[m]",
                    "-ar", "48000", "-ac", "2", str(out_wav)], check=True)
