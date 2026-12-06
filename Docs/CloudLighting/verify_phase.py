"""Numerical checks for the HG--Draine fit and scattering-octave integration.

Independent double-precision evaluation of the cited equations; this does not
replace Unity shader compilation or rendered-image validation.
Run from the repository root: python Docs/CloudLighting/verify_phase.py
"""
import csv
import json
import math
from pathlib import Path

OUTPUT = Path(__file__).resolve().parent


def parameters(d):
    return (math.exp(-0.0990567 / (d - 1.67154)),
            math.exp(-2.20679 / (d + 3.91029) - 0.428934),
            math.exp(3.62489 - 8.29288 / (d + 5.52825)),
            math.exp(-0.599085 / (d - 0.641583) - 0.665888))


def hg(mu, g):
    denominator = (1-g)**2 + 2*g*(1-mu)
    return (1-g)*(1+g) / denominator**1.5


def mie(mu, diameter, scale=1):
    g_hg, g_d, alpha, weight = parameters(diameter)
    g_hg *= scale
    g_d *= scale
    alpha *= scale**2
    draine = hg(mu, g_d) * (1+alpha*mu*mu) / (1+alpha*(1+2*g_d*g_d)/3)
    return (1-weight)*hg(mu, g_hg) + weight*draine


def integrate(f, left=-1., right=1., tolerance=1e-8):
    def recurse(a, b, fa, fm, fb, whole, tol, depth):
        mid = (a+b)/2
        fl, fr = f((a+mid)/2), f((mid+b)/2)
        first = (mid-a)*(fa+4*fl+fm)/6
        second = (b-mid)*(fm+4*fr+fb)/6
        delta = first+second-whole
        if depth == 0 or abs(delta) <= 15*tol:
            return first+second+delta/15
        return (recurse(a, mid, fa, fl, fm, first, tol/2, depth-1)
                + recurse(mid, b, fm, fr, fb, second, tol/2, depth-1))
    fa, fm, fb = f(left), f((left+right)/2), f(right)
    return recurse(left, right, fa, fm, fb, (right-left)*(fa+4*fm+fb)/6, tolerance, 36)


results = []
for diameter in (5, 10, 20, 50):
    for order in range(4):
        scale = .45**order
        norm = integrate(lambda mu: mie(mu, diameter, scale))/2
        g_hg, g_d, alpha, weight = parameters(diameter)
        g_hg *= scale
        g_d *= scale
        alpha *= scale**2
        expected_mean = ((1-weight)*g_hg + weight*(g_d+alpha*(3*g_d+2*g_d**3)/5)
                         / (1+alpha*(1+2*g_d*g_d)/3))
        measured_mean = integrate(lambda mu: mu*mie(mu, diameter, scale))/2
        assert abs(norm-1) < 2e-6, (diameter, order, norm)
        assert abs(expected_mean-measured_mean) < 2e-6
        for angle in range(181):
            value = mie(math.cos(math.radians(angle)), diameter, scale)
            assert math.isfinite(value) and value >= 0
        results.append(dict(diameter_um=diameter, octave=order,
                            sphere_integral=norm, mean_cosine=measured_mean))

# With constant incident radiance, segmented analytical integration must agree
# with the closed-form homogeneous-slab solution, including each thinner octave.
slab_error = 0
for optical_depth in (.01, .5, 4, 20):
    for order in range(4):
        e, s = .60**order, .45**order
        assert 0 <= s/e <= 1
        expected = s/e * (-math.expm1(-optical_depth*e))
        transmittance, total = 1., 0.
        local_t = math.exp(-optical_depth*e/192)
        for _ in range(192):
            total += transmittance*(1-local_t)*s/e
            transmittance *= local_t
        slab_error = max(slab_error, abs(total-expected))
assert slab_error < 1e-10

with (OUTPUT/'phase-values.csv').open('w', newline='', encoding='utf-8') as f:
    writer = csv.writer(f)
    writer.writerow(('angle_degrees', 'legacy_double_hg_relative', 'mie_10um_relative'))
    for angle in (.1, 1, 2, 5, 10, 20, 30, 45, 60, 90, 120, 150, 180):
        mu = math.cos(math.radians(angle))
        writer.writerow((angle, .75*hg(mu, .45)+.25*hg(mu, -.2), mie(mu, 10)))

report = dict(normalization_and_first_moment=results,
              max_homogeneous_slab_integration_error=slab_error,
              effective_octave_albedos=[(.45/.60)**i for i in range(4)],
              checks_passed=True)
(OUTPUT/'phase-validation.json').write_text(json.dumps(report, indent=2), encoding='utf-8')
print(json.dumps(dict(checks_passed=True, tested_fits=len(results),
                     max_normalization_error=max(abs(r['sphere_integral']-1) for r in results),
                     slab_error=slab_error)))
