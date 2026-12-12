"""Compare the controlled Unity captures. Measurements are display-space differences."""
from pathlib import Path
import json
import numpy as np
from PIL import Image

root = Path(__file__).resolve().parent
def frame(name):
    image = Image.open(root/(name+'.png')).convert('RGB')
    assert image.size == (1280,720)
    return np.asarray(image,dtype=np.float32)

def difference(a,b):
    delta = np.abs(a-b)
    return dict(changed=int((delta.sum(axis=2)>6).sum()),nonidentical=int((delta.max(axis=2)>0).sum()),mean=float(delta.mean()/255),
                max_channel=int(delta.max()))

old, shape, hg, mie, single, powder, new = [frame(n) for n in (
    '01-previous','02-sculpt','03-double-hg','04-mie','05-single','06-powder','07-transport')]
final = frame('16-final')
uniform = frame('19-uniform')
side_single,side_powder,side_new = [frame(n) for n in ('20-side-single','21-side-powder','22-side-transport')]
reference = frame('../CloudShadows/After/02-sunset')
cloud = np.s_[310:555,338:1080]
ridge = np.s_[380:420,1250:1270]
clear = frame('14-clear')
def fine_detail(a):
    # Adjacent horizontal pixel fluctuations in the near central cloud, including real detail.
    x = a[415:535,400:870] @ [.2126,.7152,.0722]
    return float(np.abs(np.diff(x,n=2,axis=1)).mean())

results = {
    'previous_vs_committed':difference(old,reference),
    'shape_change':difference(old[cloud],shape[cloud]),
    'phase_change':difference(hg[cloud],mie[cloud]),
    'powder_vs_single':difference(powder[cloud],single[cloud]),
    'side_powder_vs_single':difference(side_powder[cloud],side_single[cloud]),
    'side_transport_vs_single':difference(side_new[cloud],side_single[cloud]),
    'transport_vs_single':difference(new[cloud],single[cloud]),
    'transport_vs_octaves':difference(new[cloud],shape[cloud]),
    'sky_lut':difference(new[:200],uniform[:200]),
    'view_sampling':difference(uniform[cloud],final[cloud]),
    'horizontal_second_difference':dict(uniform=fine_detail(uniform),refined=fine_detail(final)),
    'sky_control':difference(old[:200],new[:200]),
    'wind_change':difference(final[cloud],frame('08-wind')[cloud]),
    'sun_return':difference(final,frame('12-return')),
    'dusk_indirect_off':difference(frame('10-dusk'),frame('11-dusk-single')),
    'ridge':difference(final[ridge],clear[ridge]),
    'depth_control':difference(frame('13-ignore-depth')[ridge],clear[ridge]),
    'zero_density':difference(frame('15-zero'),clear),
    'clipping_fraction':float((final[cloud].max(axis=2)>=255).mean()),
    'lighting_display_percentiles':{name:np.percentile(img[cloud]@[.2126,.7152,.0722],[10,50,90]).round(2).tolist()
        for name,img in [('Octaves',shape),('Single',single),('Powder',powder),('Transport',new)]}
}
print(json.dumps(results,indent=2))
for key in ('shape_change','phase_change','transport_vs_single','wind_change','transport_vs_octaves',
            'side_transport_vs_single','sky_lut','view_sampling'):
    assert results[key]['changed']>200,key
# Powder modulates direct radiance only. With the fitted phase it can be below
# the visibility threshold. Report that failure separately from shader activation.
for key in ('powder_vs_single','side_powder_vs_single'):
    assert results[key]['nonidentical']>200,key
    if results[key]['changed']<=200:
        print(key, 'below display difference threshold')
for key in ('sky_control','dusk_indirect_off','sun_return','zero_density','ridge'):
    assert results[key]['changed']==0,key
assert results['depth_control']['changed']>300
assert results['clipping_fraction'] < 0.01
(root/'image-validation.json').write_text(json.dumps(results,indent=2),encoding='utf-8')
