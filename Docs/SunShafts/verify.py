"""Image-space checks on real Unity sun-shaft renders, no image modification."""
import json
from pathlib import Path
import numpy as np
from PIL import Image

folder=Path(__file__).resolve().parent

def load(name):
    with Image.open(name) as img:
        assert img.size==(1280,720)
        return np.asarray(img.convert("RGB"),dtype=np.int16)

def shot(i):
    return load(next(folder.glob(f"{i:02d}-*.png")))

def diff(a,b):
    return int((np.abs(a-b).sum(axis=-1)>6).sum())

off,on = shot(3),shot(4)
# Sample inside the right front ridge and the parapet.
stone=np.s_[380:420,1250:1270]
rail=np.s_[610:660,280:960]
delta=on-off
moved=shot(6)-shot(5)
archive=load(folder/"../CloudDetail/04-final.png")
metrics={
    "legacy_vs_archive":diff(off,archive),
    "legacy_max_channel_diff":int(np.abs(off-archive).max()),
    "sky":diff(off[:250],on[:250]),
    "shaft_mean_rgb_gain":delta[348:373,800:820].mean(axis=(0,1)).round(2).tolist(),
    "low_view":diff(shot(1),shot(2)),
    "sunset":diff(off,on),
    "wind_response":diff(moved,delta),
    "alternate_view":diff(shot(7),shot(8)),
    "dusk":diff(shot(9),shot(10)),
    "day":diff(shot(11),shot(12)),
    "return":diff(on,shot(13)),
    "empty":diff(shot(15),shot(16)),
    "ridge":diff(off[stone],on[stone]),
    "ignore_depth":diff(shot(14)[stone],on[stone]),
    "parapet":diff(off[rail],on[rail]),
    "highlight_clipping":float((on.max(axis=2)>=255).mean()),
}
print(json.dumps(metrics,indent=2))
for key in ("sunset","low_view","wind_response","alternate_view"):
    assert metrics[key]>1000,key
for key in ("sky","dusk","empty","return","ridge","parapet"):
    assert metrics[key]==0,key
red,green,blue=metrics["shaft_mean_rgb_gain"]
assert red>green>blue>0
assert metrics["ignore_depth"]>300
assert metrics["highlight_clipping"]<.01
(folder/"checks.json").write_text(json.dumps(metrics,indent=2)+"\n",encoding="utf-8")
