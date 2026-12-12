"""Check the captured density comparison. Measurements are in display space."""
import json
from pathlib import Path
import numpy as np
from PIL import Image

root = Path(__file__).resolve().parent

def load(index):
    with Image.open(next(root.glob(f'{index:02d}-*.png'))) as image:
        assert image.size == (1280, 720)
        return np.asarray(image.convert('RGB'), dtype=np.int16)

def changed(a, b):
    return int((np.abs(a-b).sum(axis=2)>6).sum())

cloud = np.s_[305:550, 335:1080]
ridge = np.s_[380:420, 1250:1270]
final = load(2)
clear = load(11)
results = {}
for i, name in enumerate(('sunset','overlook','day','dusk')):
    a,b = load(2*i+1),load(2*i+2)
    results[name] = {'cloud':changed(a[cloud],b[cloud]),'sky':changed(a[:180],b[:180])}
    assert results[name]['sky']==0 and results[name]['cloud']>1000, name

results['ridge'] = changed(final[ridge],clear[ridge])
results['no_depth'] = changed(load(10)[ridge],clear[ridge])
results['wind'] = changed(final[cloud],load(9)[cloud])
results['return'] = changed(final,load(12))
assert results['ridge']==0 and results['no_depth']>300
assert results['wind']>1000 and results['return']==0

# Use the first visible cloud pixel against the cloud-free background.
# Restrict the measurement to the distant band, avoiding the three mountain silhouettes.
def contour(image):
    runs = []
    for x0,x1 in [(85,190),(330,595),(748,1140)]:
        delta = np.abs(image[220:375,x0:x1]-clear[220:375,x0:x1]).sum(axis=2)
        mask = delta>25
        assert mask.any(axis=0).all()
        runs.append(mask.argmax(axis=0))
    return {'mean_vertical_range_in_32px': round(float(np.mean(np.concatenate([
        np.ptp(np.lib.stride_tricks.sliding_window_view(run,32),axis=1) for run in runs]))),2)}
results['previous_contour'] = contour(load(1))
results['new_contour'] = contour(final)
print(json.dumps(results,indent=2))
(root/'validation.json').write_text(json.dumps(results,indent=2)+'\n',encoding='utf-8')
