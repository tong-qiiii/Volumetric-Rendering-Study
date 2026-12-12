"""Regression checks for paired Unity renders. Error units are 8-bit display levels."""
from pathlib import Path
import json
import numpy as np
from PIL import Image

root=Path(__file__).resolve().parent
def frame(number):
    with Image.open(next(root.glob(f'{number:02d}-*.png'))) as im:
        assert im.size == (1280,720)
        return np.asarray(im.convert('RGB'), dtype=float)

def changed(a,b):
    return int((np.abs(a-b).sum(axis=2)>6).sum())

band=np.s_[290:555,330:1090]
near=np.s_[395:555,320:960]
ridge=np.s_[380:420,1250:1270]
def contrast(im):
    # 400 non-overlapping 16 x 16 windows, no sky or mountain silhouettes.
    y=im[near]@[.2126,.7152,.0722]
    return round(float(y.reshape(10,16,40,16).std(axis=(1,3)).mean()),4)

reference=frame(5)[band]
def errors(im):
    delta=im[band]-reference
    luma=delta@[.2126,.7152,.0722]
    return {k:round(float(v),4) for k,v in {
        'mae':np.abs(delta).mean(), 'rmse':np.sqrt((delta**2).mean()),
        'p99':np.percentile(np.abs(delta),99),
        'adjacent_x_error':np.abs(np.diff(luma,axis=1)).mean(),
        'adjacent_y_error':np.abs(np.diff(luma,axis=0)).mean()
    }.items()}

before,sampling,detail,final=[frame(i) for i in range(1,5)]
clear=frame(9)
stats={
    'sampling_error':{'old':errors(detail),'midpoint':errors(frame(6)),
                      'integrated_192':errors(frame(17)),'integrated_384':errors(final)},
    'local_contrast':{'before':contrast(before),'sampling_only':contrast(sampling),
                      'detail_only':contrast(detail),'new':contrast(final),'reference':contrast(frame(5))},
    'sky':changed(final[:180],before[:180]),
    'ridge':changed(final[ridge],clear[ridge]),
    'no_depth':changed(frame(8)[ridge],clear[ridge]),
    'wind':changed(frame(7)[band],final[band]),
    'return':changed(frame(16),final),
    'old_baseline':changed(before,np.asarray(Image.open(root/'../CloudBanks/02-sunset-after.png').convert('RGB'),float)),
    'clipped_fraction':float((final[band].max(axis=2)==255).mean())
}
for i,name in [(10,'overlook'),(12,'day'),(14,'dusk')]:
    a,b=frame(i),frame(i+1)
    stats[name]={'cloud':changed(a[band],b[band]),'sky':changed(a[:180],b[:180])}
    assert stats[name]['cloud']>1000 and stats[name]['sky']==0,name
print(json.dumps(stats,indent=2))
assert stats['sky']==stats['ridge']==stats['return']==0
assert stats['no_depth']>300 and stats['wind']>1000
assert stats['clipped_fraction']<.01
for key in ('rmse','mae','adjacent_x_error','adjacent_y_error'):
    assert stats['sampling_error']['integrated_384'][key]<stats['sampling_error']['old'][key],key
assert stats['local_contrast']['new']>stats['local_contrast']['sampling_only']
(root/'validation.json').write_text(json.dumps(stats,indent=2)+'\n',encoding='utf-8')
