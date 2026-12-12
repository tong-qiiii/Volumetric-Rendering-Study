"""Compare frozen Unity captures in display RGB. Requires NumPy and Pillow."""
from pathlib import Path
import json
import numpy as np
from PIL import Image

folder = Path(__file__).resolve().parent


def rgb(path):
    with Image.open(path) as im:
        assert im.size == (1280, 720)
        return np.asarray(im.convert("RGB"), dtype=np.int16)


def frame(i):
    return rgb(next(folder.glob(f"{i:02d}-*.png")))


def count(delta):
    return int((np.abs(delta).sum(axis=2) > 6).sum())


before, after = frame(1), frame(2)
shadow = before - after
without_beams = frame(3) - frame(4)
archive = rgb(folder.parent / "SunShafts/04-after.png")
data = {
    "previous_max_channel_diff": int(np.abs(before-archive).max()),
    "sunset": count(shadow),
    "darker": int((shadow.sum(axis=2) > 6).sum()),
    "brighter": int((shadow.sum(axis=2) < -6).sum()),
    "no_beams": count(without_beams),
    "beam_interaction": count(shadow-without_beams),
    "overlook": count(frame(5)-frame(6)),
    "near": count(frame(7)-frame(8)),
    "peak": count(frame(9)-frame(10)),
    "wind": count(frame(11)-frame(12)),
    "day": count(frame(13)-frame(14)),
    "dusk": count(frame(15)-frame(16)),
    "return": count(after-frame(17)),
    "clear_sky": count(shadow[:200]),
    "parapet": count(shadow[610:660, 280:960]),
}
print(json.dumps(data, indent=2))
for key in ("clear_sky","parapet","dusk","return"):
    assert data[key] == 0, key
for key in ("sunset","no_beams","beam_interaction","near","wind"):
    assert data[key] > 100, key
assert data["darker"] > 100 * data["brighter"]
(folder / "checks.json").write_text(json.dumps(data, indent=2)+"\n", encoding="utf-8")
