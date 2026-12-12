# Volumetric Rendering Study

A computer graphics course project for real-time volumetric clouds in Unity 6000.6.0f1, URP, and HLSL.

## Current cloud showcase · 云海落日

Open **Assets/Scenes/SunsetSea.unity** and enter Play. The current default combines detailed cloud banks, the existing HG–Draine phase fit, a precomputed volume for indirect solar light, a sky-view LUT, cloud-filtered sun shafts and ridge shadows in the air. Use **1 / 2 / 3** for time of day, **F3** for terrain cloud shadows, **F4** for scattering models, **F5** for cloud morphology, **F6** for sky radiance, **F7** for the integration method, **F8** for sun shafts and **F9** for ridge shadows in air and clouds. Use **2** with **3D transport** for the sunset comparison. Integrated mode uses up to twice the base interval count. Without compute support the renderer falls back to scattering octaves and the authored sky.

[山体投影同机位对比](Docs/RidgeShadows/sunset.png) · [山影局部放大](Docs/RidgeShadows/detail.png) · [山体投影原理与验证](Docs/RidgeShadows/README.md)

[丁达尔效应同机位对比](Docs/SunShafts/sunset.png) · [低机位对比](Docs/SunShafts/lower.png) · [光柱原理与验证](Docs/SunShafts/README.md) · [云形对比](Docs/CloudDetail/overlook.png) · [采样局部放大](Docs/CloudDetail/sampling.png) · [云边与采样实验](Docs/CloudDetail/README.md) · [早期云形实验](Docs/CloudBanks/README.md) · [光照报告 PDF](Docs/CloudTransport/CloudTransport.pdf) · [光照原理、数据与复现](Docs/CloudTransport/Process.md)

## Milestones

| Week | Implementation |
| --- | --- |
| W6 | Ray–box intersection in object space, midpoint integration over the visible interval, Beer–Lambert transmittance, premultiplied composition |
| W9 | Perlin FBM base density, Worley edge erosion, height and coverage controls, animated local wind |
| W12 | Henyey–Greenstein directional scattering, a short secondary march for cloud self-shadowing, and opaque scene depth clipping |

## Running the demo

The current close-range showcase is **`Assets/Scenes/MistForest.unity`**. Enter Play mode to see the drifting forest mist, moss path, ancient trees, lanterns, and ruined gate. This is an original stylized forest inspired by the atmosphere of Breath of the Wild; the meshes and textures are generated within this project. The previous open valley remains available as `CloudValley.unity`.

[Forest screenshot](Docs/MistForest/01-forest-final.png) · [Mist on/off](Docs/MistForest/07-fog-comparison.png) · [Rewritten midterm report](Docs/MistForest/MidtermReport.md) · [PDF report](Docs/MistForest/实时体积云渲染中期报告.pdf)

Select **Forest volume - select material to tune fog** to adjust the `Forest mist` material. **Forest Height Fog** selects a continuous near-ground density field with exponential height falloff, Perlin pockets and Worley detail. The entrance has a fixed, thinner spatial envelope. **Receive Tree Shadows** samples the main-light shadow atlas along the view ray; **Sky Fill Strength** controls the upward ambient contribution. Unity's built-in global fog is disabled. Lantern point lights illuminate surfaces, but are not yet included in the volume scattering calculation.

Use **Cloud Study > Capture Mist Forest Comparisons** to render the saved forest in an isolated preview scene at 1280 × 720, with wind frozen. It writes the fog, tree-shadow, sky-fill and depth-clipping comparisons to `Docs/MistForest`. The diagnostic depth keyword is enabled only on a temporary material. **Cloud Study > Build Mist Forest** regenerates the procedural assets and forest scene; save scene edits first, and note that rebuilding replaces generated scene content. The baked scene itself does not require the editor generator to run.

The original minimal algorithm test is still available:

Open `Assets/Scenes/MainScene.unity` and enter Play mode. Select the `FogVolume` cube and edit its material in the Inspector. The shader expects a centered unit cube mesh and supports scaling through the cube transform. Both included URP quality assets enable Depth Texture. If using a different camera or URP asset, keep Depth Texture enabled.

- Set **Coverage** to 0 to hide the cloud. Increase it to admit more of the base noise field. Keep **Cloud Top** above **Cloud Base** to control the vertical envelope.
- Compare **Edge Erosion** at 0 and 0.45 with **Noise Speed** set to 0. Restore the speed and change **Local Wind Direction** to see the field move.
- Rotate **Directional Light** to compare front and back lighting. Compare **Light Steps** at 0 and 4 to isolate cloud self-shadowing. Set **Scattering Anisotropy** to 0 for an isotropic phase function.
- With the camera and cloud at their saved transforms, move **Sphere** along Z between 0, 3, and 6 to inspect opaque geometry in front of, inside, and behind the cloud. The cloud clips its ray interval at the opaque surface.

The light march samples the base cloud density, omitting Worley erosion on that secondary ray. The view march still samples the detailed density. Scene depth comes from opaque geometry. The W12 milestone does not include GPU timing or quality benchmarks.

## CloudValley weather map

Open `Assets/Scenes/CloudValley.unity` to see three cloud groups. The `ValleyClouds` material uses `ValleyWeatherMap.png` as linear data in the volume's local XZ plane. Red controls local coverage, green the normalized cloud top, and blue the normalized cloud base within the Cloud Base–Cloud Top range. Black coverage leaves the sky clear. The weather map fixes the cloud group layout while wind moves the 3D noise inside the groups.

Disable **Use Weather Map** to restore the procedural cloud layout, or set **Edge Erosion** to 0 to inspect the weather map silhouette without Worley detail.

[Original](Docs/CloudValleyWeather/01-original.png) · [Weather map](Docs/CloudValleyWeather/02-weather-map.png) · [Weather map with erosion](Docs/CloudValleyWeather/03-weather-map-erosion.png)

## CloudValley lighting

`ValleyClouds` blends a forward and a broader backward Henyey–Greenstein lobe. **Secondary Phase Weight** controls the blend. **Sky Fill Color** and **Sky Fill Strength** control the cool ambient contribution. The shader estimates sky occlusion with three density samples in the world-up direction and keeps the existing sun trace for direct lighting.

The camera, cloud geometry, and wind are fixed for each before/after pair. [Front light](Docs/CloudValleyLighting/01-front-comparison.png) · [Side light](Docs/CloudValleyLighting/02-side-comparison.png) · [Back light](Docs/CloudValleyLighting/03-back-comparison.png) · [Sky fill on/off](Docs/CloudValleyLighting/04-sky-fill-isolation.png)

The refined preset uses stronger direct-light attenuation and cooler sky fill. [Front close-up](Docs/CloudValleyLighting/Refined/01-front-refined.png) · [Side close-up](Docs/CloudValleyLighting/Refined/02-side-refined.png) · [Back close-up](Docs/CloudValleyLighting/Refined/03-back-refined.png) · [Sky fill on/off](Docs/CloudValleyLighting/Refined/04-back-sky-fill.png)

## Next milestone

W14 will compare GPU time and visual quality across view step lengths, light step counts, and render resolutions.

## First-person forest exploration and sampling budgets

Open MistForest, enter Play, then click Game view. WASD walks, Shift runs, Space jumps, the mouse looks around, R resets to the entrance, and Escape releases the cursor. The camera sits at eye height; there is no third-person avatar. The ground uses mesh collision, stones use approximate boxes and trunks use capsules.

F2 switches High (128 view / 6 sun / 3 sky), Balanced (48 / 3 / 1, default) and Fast (32 / 2 / 1). The on-screen frame-time display is a smoothed live value. Sample budgets are material properties; other cloud materials retain their original defaults.

**Cloud Study > Benchmark Forest Sampling** writes same-camera screenshots and timings to `Docs/MistForest/Performance`. In the recorded 1280 x 720 editor experiment, median synchronous render-plus-readback times were 132.905 ms (High), 66.955 ms (view budget only), 39.169 ms (Balanced), and 8.007 ms (fog off). This is not GPU-only time or gameplay FPS. Fast was not measured. Each preset used three warmups and eight measured samples, in sequential order. Dynamic camera motion and collision edge cases still need live validation.

The updated eight-page midterm report includes the optimization steps, measurements, image comparison and limitations.

## Sunset cloud sea

Open `Assets/Scenes/SunsetSea.unity` and enter Play. Click Game view for first-person movement. Keys 1, 2 and 3 switch before sunset, sunset and after sunset. WASD walks, Shift runs, Space jumps, R resets to the platform and Escape releases the cursor. F2 switches cloud sampling quality.

The scene uses an original procedural observation deck, mountain silhouettes, volumetric cloud sea and an artistic gradient sky with a sun disk. Cloud Study > Capture Sunset Sea renders three fixed-camera frames and depth-clipping diagnostics. The recorded Play-mode input check passed walking, jumping, eye-height camera positioning and key-3 stage switching. The platform collision checks passed grounding, lateral motion and front parapet blocking. Mouse feel and exhaustive edge-case traversal remain unmeasured.

[Three stages](Docs/SunsetSea/06-three-stages.png) · [Ridge occlusion](Docs/SunsetSea/07-ridge-comparison.png) · [Implementation and validation](Docs/SunsetSea/Process.md)

## Current cloud-sea lighting study

`SunsetSea.unity` now uses a connected cloud deck, a 10-micrometre HG–Draine droplet-phase fit (Jendersie & d'Eon, 2023), and four scattering octaves inspired by Frostbite / Wrenninge. The higher-order terms replace the legacy bounce heuristic. The forest and valley retain the legacy lighting default.

Use **Cloud Study > Apply and Capture Mie and Multiple Scattering** to render the legacy, phase-only and multiple-scattering models with the same camera, density, sunlight, sampling budgets and common ACES / 0 EV display. The study includes three sunset stages and front/side/back lighting. Float HDR capture and explicit VolumeStack updates prevent clipping before tone mapping. The default cloud material uses the new model; **Cloud Lighting Model** allows comparison with the other two modes.

[Before / after](Docs/CloudLighting/02-sunset-comparison.png) · [Phase-only ablation](Docs/CloudLighting/07-ablation.png) · [Front light](Docs/CloudLighting/04-front-comparison.png) · [Side light](Docs/CloudLighting/05-side-comparison.png) · [Methods, sources and validation](Docs/CloudLighting/Process.md)

The octave model is an approximation, not a path-traced or precomputed multiple-scattering solution. Numerical normalization and image checks are recorded; GPU performance and physical-reference accuracy are not claimed.

## Cloud-sea aerial perspective

`SunsetSea.unity` now shares height-dependent aerial perspective between its volumetric clouds and opaque mountains. Visible-opacity-weighted cloud distance controls cloud-to-camera attenuation; the PC renderer applies the same air parameters to scene surfaces before transparent clouds. Near objects and clear sky pixels remain unchanged. Other scenes do not have the opt-in camera marker, and their cloud materials default to this effect being off.

Use **Cloud Study > Apply and Capture Aerial Perspective** for fixed-camera Before / CloudOnly / After studies, including three sunset stages and depth diagnostics. The earlier lighting study disables aerial perspective in its temporary comparison materials. The air model uses an analytic height-density integral and the authored sky as its color source; it is not a full planetary-atmosphere LUT implementation.

[Sunset comparison](Docs/CloudAerial/02-sunset-comparison.png) · [Cloud / terrain ablation](Docs/CloudAerial/04-ablation.png) · [Methods, sources and validation](Docs/CloudAerial/Process.md)

## Clouds casting shadows onto the scene

SunsetSea's rock, platform and timber materials now integrate cloud density toward the sun and attenuate only the main directional-light term. The receiver and visible volume share the world-space Nubis density function and wind phase. Existing sky illumination, emission, geometry shadows and aerial perspective are retained. Press **F3** during Play to toggle cloud shadows.

Use **Cloud Study > Apply and Capture Cloud Shadows** for controlled on/off pairs, a separately labelled front-lit diagnostic, hidden-cloud surface isolation, wind-phase movement and 256/512-sample visibility comparisons. Changes in the ordinary platform composition are subtle because much of the receiving terrain is hidden by clouds or back-facing. This is direct per-surface ray integration, not a cached production cloud-shadow map; no performance improvement is claimed.

The study also fixes the saved cloud material's aerial-perspective mode to 2; earlier aerial captures had the effect enabled, but the persisted material still had it off.

[Surface isolation](Docs/CloudShadows/05-surface-isolation.png) · [Visibility and motion](Docs/CloudShadows/06-shadow-visibility-and-motion.png) · [Implementation and validation](Docs/CloudShadows/Process.md)
