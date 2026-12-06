#ifndef CLOUD_STUDY_SCATTERING_INCLUDED
#define CLOUD_STUDY_SCATTERING_INCLUDED

// Independent implementation of Jendersie & d'Eon, SIGGRAPH 2023,
// "An Approximate Mie Scattering Function for Fog and Cloud Rendering".
// Large-droplet fit, diameter in micrometres, valid over [5, 50].
// Phase values are relative to 1/(4*pi), matching this renderer's light units.
float4 CloudMieParameters(float diameter)
{
    float d = clamp(diameter, 5.0, 50.0);
    return float4(exp(-0.0990567 / (d - 1.67154)),
        exp(-2.20679 / (d + 3.91029) - 0.428934),
        exp(3.62489 - 8.29288 / (d + 5.52825)),
        exp(-0.599085 / (d - 0.641583) - 0.665888));
}

float CloudRelativeHG(float mu, float g)
{
    // Stable near the narrow forward peak; do not reuse the legacy g<=0.8 clamp.
    float denominator = max((1.0-g)*(1.0-g) + 2.0*g*(1.0-mu), 1e-8);
    return (1.0-g)*(1.0+g) / (denominator * sqrt(denominator));
}

float CloudRelativeMie(float mu, float4 parameters, float phaseScale)
{
    float gHG = parameters.x * phaseScale;
    float gD = parameters.y * phaseScale;
    // Higher-order lobes approach isotropy, including Draine's angular factor.
    float alpha = parameters.z * phaseScale * phaseScale;
    float draine = CloudRelativeHG(mu, gD) * (1.0 + alpha * mu * mu)
        / (1.0 + alpha * (1.0 + 2.0*gD*gD) / 3.0);
    return lerp(CloudRelativeHG(mu, gHG), draine, parameters.w);
}

#endif
