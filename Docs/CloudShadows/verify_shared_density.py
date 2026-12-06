"""Guard that sharing the density function did not change its existing formula."""
from pathlib import Path
import hashlib
import json

folder = Path(__file__).resolve().parent
root = folder.parents[1]
before = (folder / "Reference/NubisBefore.hlsl.txt").read_text(encoding="utf-8-sig")
expected = before.replace("CLOUD_STUDY_NUBIS_DENSITY_INCLUDED", "CLOUD_STUDY_NUBIS_WORLD_DENSITY_INCLUDED")
expected = expected.replace("float NubisCloudDensity(float3 positionOS, float3 windOffset)",
    "float NubisCloudDensityWS(float3 positionWS, float3 windOffset, float densityScale, float coverage)")
expected = expected.replace("TransformObjectToWorld(positionOS)", "positionWS")
expected = expected.replace("_Density * _Coverage", "densityScale * coverage")
shared = (root / "Assets/Shaders/NubisCloudDensityWorld.hlsl").read_text(encoding="utf-8-sig")
assert expected.strip() == shared.strip(), "Original cloud formula changed beyond parameter extraction"
receiver = (root / "Assets/Shaders/CloudShadowForward.hlsl").read_text(encoding="utf-8-sig")
volume = (root / "Assets/Shaders/NubisCloudDensity.hlsl").read_text(encoding="utf-8-sig")
assert "NubisCloudDensityWS(" in receiver and "NubisCloudDensityWS(" in volume
result = {"originalFormulaPreserved": True, "sharedFunctionUsedByBoth": True,
    "sharedSourceSHA256": hashlib.sha256(shared.encode()).hexdigest()}
(folder / "density-validation.json").write_text(json.dumps(result, indent=2), encoding="utf-8")
print(json.dumps(result, indent=2))
