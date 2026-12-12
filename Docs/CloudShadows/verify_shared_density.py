"""Guard that sharing the density function did not change its existing formula."""
from pathlib import Path
import hashlib
import json
import re

folder = Path(__file__).resolve().parent
root = folder.parents[1]
before = (folder / "Reference/NubisBefore.hlsl.txt").read_text(encoding="utf-8-sig")
expected = before.replace("CLOUD_STUDY_NUBIS_DENSITY_INCLUDED", "CLOUD_STUDY_NUBIS_WORLD_DENSITY_INCLUDED")
expected = expected.replace("float NubisCloudDensity(float3 positionOS, float3 windOffset)",
    "float NubisCloudDensityWS(float3 positionWS, float3 windOffset, float densityScale, float coverage)")
expected = expected.replace("TransformObjectToWorld(positionOS)", "positionWS")
expected = expected.replace("_Density * _Coverage", "densityScale * coverage")
shared = (root / "Assets/Shaders/NubisCloudDensityWorld.hlsl").read_text(encoding="utf-8-sig")
# At sculpt=0 the two opt-in detail blocks are skipped and lerp selects its first term.
legacy = shared[:shared.index("float RoundCloudCell(")] + "#endif"
assert "density = LegacyCloudDensityWS(positionWS, windOffset, densityScale, coverage, sculpt);" in shared
assert "CloudBank(positionWS - sin(windOffset) * 8.0, sculpt)" in shared
baseline = legacy.replace("LegacyCloudDensityWS(", "NubisCloudDensityWS(").replace("float coverage, float sculpt)", "float coverage)")
baseline, blocks = re.subn(r"    if \(sculpt > 0\.001\)\n    \{.*?\n    \}\n", "", baseline, flags=re.S)
baseline = baseline.replace("lerp(smoothstep(0.0,0.25,body),body,sculpt)", "smoothstep(0.0, 0.25, body)")
def code(text):
    return [s.strip() for s in text.splitlines() if s.strip() and not s.strip().startswith("//")]
assert blocks == 2 and code(expected) == code(baseline), "Original sculpt=0 cloud formula changed"
receiver = (root / "Assets/Shaders/CloudShadowForward.hlsl").read_text(encoding="utf-8-sig")
volume = (root / "Assets/Shaders/NubisCloudDensity.hlsl").read_text(encoding="utf-8-sig")
assert "NubisCloudDensityWS(" in receiver and "NubisCloudDensityWS(" in volume
transport = (root / "Assets/SunsetSea/Resources/CloudTransport.compute").read_text(encoding="utf-8-sig")
assert "NubisCloudDensityWS(world,0,_Scale,_Amount,_Detail)" in transport
assert "_CloudShadowSculpt)" in receiver and "_CloudSculpt)" in volume
result = {"originalFormulaPreserved": True, "sharedFunctionUsedByBoth": True,
    "transportUsesSharedDensity": True,
    "sharedSourceSHA256": hashlib.sha256(shared.encode()).hexdigest()}
(folder / "density-validation.json").write_text(json.dumps(result, indent=2), encoding="utf-8")
print(json.dumps(result, indent=2))
