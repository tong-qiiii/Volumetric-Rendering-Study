"""Numerical checks for height-dependent aerial perspective and composition."""
import json
import math
from pathlib import Path


def exponential_mean(x):
    return 1-x*.5+x*x/6 if x < .001 else -math.expm1(-x)/x


def optical_length(distance, camera_y, ray_y, start=20, scale=200):
    length = max(distance-start, 0)
    if not length:
        return 0
    a = camera_y+ray_y*start
    b = a+ray_y*length
    low, high = sorted((a,b))
    if high <= 0:
        return length
    if high-low < .001:
        return length*math.exp(-max(a,0)/scale)
    positive_low = max(low,0)
    span = high-positive_low
    fraction = span/(high-low)
    return length*(1-fraction+fraction*math.exp(-positive_low/scale)*exponential_mean(span/scale))


def numeric_length(distance,camera_y,ray_y,start=20,scale=200):
    length = max(distance-start,0)
    count = 12000
    return length/count*sum(math.exp(-max(camera_y+ray_y*(start+(i+.5)*length/count),0)/scale)
                            for i in range(count))


max_error = 0
cases = 0
for camera_y in (-30,0,39.2,1000):
    for ray_y in (-1,-.2,0,.3,1):
        previous_t = 1
        for distance in (0,20,21,80,200,650):
            optical = optical_length(distance,camera_y,ray_y)
            max_error = max(max_error,abs(optical-numeric_length(distance,camera_y,ray_y)))
            t = math.exp(-.0025*optical)
            assert 0 <= t <= previous_t+1e-12
            previous_t = t
            cases += 1
assert max_error < .0005

# A cloud represented at its visible mean depth must combine with the separately
# hazed opaque background without adding foreground in-scattering twice.
errors = []
for alpha in (0,.2,.7,1):
    for beta in (0,.001,.01):
        dc,dg = 150,500
        tau_c = beta*optical_length(dc,39.2,-.05)
        tau_g = beta*optical_length(dg,39.2,-.05)
        tc,tg = math.exp(-tau_c),math.exp(-tau_g)
        cloud,background,air = alpha*.8,.2,.6
        background_ap = tg*background+(1-tg)*air
        cloud_ap = tc*cloud+alpha*(1-tc)*air
        composed = cloud_ap+(1-alpha)*background_ap
        behind = math.exp(-(tau_g-tau_c))
        expected = ((1-tc)*air+tc*(cloud+(1-alpha)*(behind*background+(1-behind)*air)))
        errors.append(abs(composed-expected))
        assert abs(composed-expected) < 1e-12

# Visible opacity weights, rather than lighting or empty samples, set cloud depth.
weights = []
transmittance = 1
for distance,density in ((10,0),(50,.01),(100,.2),(150,.1),(200,0)):
    step_t = math.exp(-density*10)
    weight = transmittance*(1-step_t)
    weights.append((distance,weight))
    transmittance *= step_t
mean_depth = sum(d*w for d,w in weights)/sum(w for _,w in weights)
assert 50 <= mean_depth <= 150
assert weights[0][1] == weights[-1][1] == 0

report = dict(checks_passed=True,height_integral_cases=cases,
              max_midpoint_reference_error_metres=max_error,
              max_premultiplied_composition_error=max(errors),
              visible_weighted_depth_example_metres=mean_depth,
              transmittance_example={str(d):[math.exp(-.0025*c*optical_length(d,39.2,-.05))
                                            for c in (.75,1,1.3)] for d in (20,80,200,650)})
Path(__file__).with_name('math-validation.json').write_text(json.dumps(report,indent=2),encoding='utf-8')
print(json.dumps(report))
