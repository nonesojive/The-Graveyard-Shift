import subprocess
from pathlib import Path

from PIL import Image

import check_sizes as cs


def png(path: Path, w: int, h: int, mode: str = "RGB", fmt: str = "PNG"):
    path.parent.mkdir(parents=True, exist_ok=True)
    Image.new(mode, (w, h)).save(path, fmt)


def test_wrong_size_reported(tmp_path):
    png(tmp_path / "store/steam/header_capsule.png", 921, 430)
    m = {"items": [{"path": "store/steam/header_capsule.png", "w": 920, "h": 430, "formats": ["png", "jpg"]}]}
    problems = cs.check(tmp_path, m)
    assert len(problems) == 1 and "920x430" in problems[0]


def test_right_size_passes(tmp_path):
    png(tmp_path / "a.png", 920, 430)
    assert cs.check(tmp_path, {"items": [{"path": "a.png", "w": 920, "h": 430}]}) == []


def test_jpg_app_icon_rejects_alpha(tmp_path):
    png(tmp_path / "icon.png", 184, 184, "RGBA")
    m = {"items": [{"path": "icon.png", "w": 184, "h": 184, "formats": ["jpg"], "alpha": False}]}
    problems = cs.check(tmp_path, m)
    assert any("format" in p for p in problems)
    assert any("alpha" in p for p in problems)


def test_logo_requires_alpha(tmp_path):
    png(tmp_path / "logo.png", 1280, 400, "RGB")
    m = {"items": [{"path": "logo.png", "w": 1280, "h": None, "formats": ["png"], "alpha": True}]}
    assert any("alpha" in p for p in cs.check(tmp_path, m))


def test_missing_file_reported(tmp_path):
    problems = cs.check(tmp_path, {"items": [{"path": "nope.png", "w": 1, "h": 1}]})
    assert problems and "missing" in problems[0]


def test_screenshot_glob_counts(tmp_path):
    for i in range(4):
        png(tmp_path / f"shots/{i}.png", 1920, 1080)
    m = {"items": [{"glob": "shots/*.png", "w": 1920, "h": 1080, "min_count": 5}]}
    problems = cs.check(tmp_path, m)
    assert len(problems) == 1 and "5" in problems[0]


def test_max_mb(tmp_path):
    png(tmp_path / "big.png", 64, 64)
    m = {"items": [{"path": "big.png", "w": 64, "h": 64, "max_mb": 0.00001}]}
    assert any("MB" in p for p in cs.check(tmp_path, m))


def test_store_filter(tmp_path):
    m = {"items": [{"path": "x.png", "w": 1, "h": 1, "store": "steam"}]}
    assert cs.check(tmp_path, m, store="itch") == []
    assert cs.check(tmp_path, m, store="steam") != []


def test_video_probe(tmp_path):
    clip = tmp_path / "t.mp4"
    subprocess.run([cs.FFMPEG, "-v", "error", "-y", "-f", "lavfi", "-i", "testsrc=size=1920x1080:rate=30",
                    "-f", "lavfi", "-i", "sine=frequency=440:sample_rate=48000", "-t", "2",
                    "-c:v", "libx264", "-b:v", "8M", "-pix_fmt", "yuv420p", "-c:a", "aac", str(clip)], check=True)
    ok = {"w": 1920, "h": 1080, "fps": 30, "min_s": 1, "max_s": 3, "min_kbps": 100, "vcodec": "h264", "acodec": "aac"}
    assert cs.check(tmp_path, {"items": [{"path": "t.mp4", "video": ok}]}) == []
    long = dict(ok, min_s=40)
    assert any("duration" in p for p in cs.check(tmp_path, {"items": [{"path": "t.mp4", "video": long}]}))
    rich = dict(ok, min_kbps=5000)
    assert any("kbps" in p for p in cs.check(tmp_path, {"items": [{"path": "t.mp4", "video": rich}]}))
