# Volumetric Rendering Study

A computer graphics course project for real-time volumetric clouds in Unity 6000.6.0f1, URP, and HLSL.

The build starts in **SunsetSea**. The scene list also includes **StormFront**, **GroundSky**, **OceanSky**, **CloudLab** and **CloudWorld**.

## CloudWorld · 云境

Open [CloudWorld](Assets/Scenes/CloudWorld.unity) and press Play. In **编辑云团**, select or move a cloud with the left mouse button. Drag the sun at the intersection of the two rings to adjust the shared directional light. Press **B** for the live graph editor. Click a shape, phase or scattering block to preview it, or drag it to connect it manually. Use **+ 自写** to write your own functions. **F1** opens the in-game reference. **Ctrl + Enter** applies the graph to that cloud. Click **保存** before leaving Play mode.

In CloudWorld, **F4** selects the default for new strokes only. Press **B** on any existing cloud to choose an editable **A, B, C, D or F** preset. Presets switch phase and scattering together, preserving the shape and alternate blocks. [Per-cloud presets](Docs/CloudWorld/HybridPreset.png)

Press **Tab** to paint a new cloud. Choose **自由笔刷** for freehand strokes or one of the [five scene shapes](Docs/CloudWorld/SceneBrushes.png) for a deck, staggered cumulus, cloud streets, an anvil or the lab cloud. Click to place, drag to extend and press **B** to edit. Open **积木库 → 云体塑形** to choose from all eight shapes. Adjust the [live sliders](Docs/CloudWorld/SliderPanel.png) in **参数** or edit the same values in **代码**. Use **参数 → 设置** to turn numeric variables into sliders. The [line-by-line guide](Docs/CloudWorld/Walkthrough.png) is available under **?**.

Use the wheel for depth, middle-click to pick depth and hold the right button to look around. Both sun rings rotate about the selected cloud at a fixed radius of 88 m. **云环** loads the sunset ring. Press **H** to hide the controls and fly through with **W**.

[操作说明](Docs/CloudWorld/README.md) · [光源与体积箱](Docs/CloudWorld/OrbitEditor.png) · [实时蓝图](Docs/CloudWorld/Blueprint.png) · [自写云环](Docs/CloudWorld/CustomShape.png) · [用户手册](Docs/CloudWorld/Handbook.png) · [绘制云环与飞越预览](Docs/CloudWorld/CloudRing.mp4)

## Algorithm comparisons · 体积云实验室

Open **Assets/Scenes/CloudLab.unity**, enter Play and click the Game view. Use **1–7** for controlled comparisons, **Tab** to cycle through side-by-side, wipe, absolute difference and individual frames, and the scroll wheel to inspect cloud edges. The lab renders frozen pairs on demand. Use SunsetSea for the moving landscape.

Press **8** to compare any two of the [five scattering methods](Docs/CloudLab/Hybrid/README.md). The initial pair is B and D. To see the powder effect, choose **A** (single scattering) on the left and **C** (Beer-Powder) on the right. Select **固定光强** and **顺光** and compare the edges of sunlit cloud lobes. C adjusts direct sunlight using optical depth and view angle. The [original A–E runs](Docs/CloudLab/Scattering/README.md) used C for one-dimensional diffusion.

Play starts with enhanced lighting. Press **L** to switch to fixed intensity for controlled light-direction experiments. Press **M** to measure GPU time. In test 8, wait for timing to finish, then select **计算 MC 参考** to estimate indirect sunlight with 256 paths per pixel. Tests without a reference report only the difference between the left and right images. Export CSV files and PNGs from the measurement panel.

[实验说明与复现](Docs/CloudLab/README.md) · [GPU 计时与画质基线](Docs/CloudLab/Benchmark/README.md) · [并排对照](Docs/CloudLab/dashboard.png) · [采样差值](Docs/CloudLab/heat.png) · [深度标尺](Docs/CloudLab/depth.png)

## Cloud views · 云海与地面观云

**[降雨与闪电](Docs/CloudViews/README.md#降雨和闪电)** · Rain and lightning are available only in StormFront. It starts with rain beneath the storm and random lightning. Press **G** for rain, **J** for random lightning, **K** for a single strike, **N** for weather audio or **P** to pause. Thunder is delayed by the distance to the nearest point of the bolt divided by 343 m/s. Research comparisons and GPU measurements automatically exclude weather.

Open [StormFront](Assets/Scenes/StormFront.unity) for a ground-level view of a cumulonimbus over a wind farm. Adjust **翻滚速度** (0–3×) to change the speed of the updraft and outflow. Press **P** to freeze the scene and switch between B, D and F to compare shading under the anvil. [12-second animation](Docs/CloudViews/StormRoll.mp4) · [Preview](Docs/CloudViews/stormD.png) · [Controls](Docs/CloudViews/README.md#风暴降临)

Start with [SunsetSea](Assets/Scenes/SunsetSea.unity) and choose **B** for warmer light, **D** for spatial transport, or **F** for a compact hybrid. In presentation mode F includes a style slider. Research mode fixes the slider at 0.50. **F5** cycles wind-shaped, detailed and basic clouds. [Sunset preview](Docs/CloudViews/sunsetHybrid.png) · [Hybrid controls](Docs/CloudViews/sunsetStyle.png)

All four landscapes and CloudLab 08 use the [same scattering and integration code](Assets/Shaders/CloudRaymarch.hlsl). In a landscape, press **T** for a frozen research view or to return to presentation. Pick A, B, C, D or F, click **对照** to cycle the comparison method and press **M** to measure a fixed 1280 × 720 camera pair. Research mode also estimates sampling error against a denser render of the current method. Use CloudLab 08 for a separate Monte Carlo reference.

Open [OceanSky](Assets/Scenes/OceanSky.unity) and press Play for [daylight cumulus over the sea](Docs/CloudViews/marineClean.png). **H** shows the controls, **P** freezes or resumes clouds and waves together, and **1 / 2 / 3** switch between daylight, sunset and twilight.

Open [SunsetSea](Assets/Scenes/SunsetSea.unity) for the continuous deck at sunset or [GroundSky](Assets/Scenes/GroundSky.unity) for separate cumulus clouds above a walkable meadow. In Play, use the left panel to adjust scattering, lighting and cloud shape. Click outside it to look around. **Esc** releases the cursor, **H** toggles the panel and **L** switches intensity modes.

[中文操作说明与计时示例](Docs/CloudViews/README.md) · [海上科研对比](Docs/CloudViews/OceanSkyMetrics.png) · [草地科研对比](Docs/CloudViews/GroundSkyMetrics.png) · [云海科研对比](Docs/CloudViews/SunsetSeaMetrics.png)

### SunsetSea · 云海落日

Open **Assets/Scenes/SunsetSea.unity** and enter Play. Use **翻滚速度** (0–3×) to adjust cloud motion and **P** to pause or resume. [12-second animation](Docs/CloudViews/SunsetRoll.mp4) · [云海翻滚说明](Docs/CloudViews/README.md#落日云海翻滚)

The current default combines detailed cloud banks, the existing HG–Draine phase fit, a precomputed volume for indirect solar light, a sky-view LUT, cloud-filtered sun shafts and ridge shadows in the air. Use **1 / 2 / 3** for time of day, **F3** for terrain cloud shadows, **F4** to cycle through A → B → C → D → F, **F5** for cloud morphology, **F6** for sky radiance, **F7** for the integration method, **F8** for sun shafts and **F9** for ridge shadows in air and clouds. Use **2** with **3D transport** for the sunset comparison. Integrated mode uses up to twice the base interval count. Without compute support the renderer falls back to scattering octaves and the authored sky.

[山体投影同机位对比](Docs/RidgeShadows/sunset.png) · [山影局部放大](Docs/RidgeShadows/detail.png) · [山体投影原理与验证](Docs/RidgeShadows/README.md)

[丁达尔效应同机位对比](Docs/SunShafts/sunset.png) · [低机位对比](Docs/SunShafts/lower.png) · [光柱原理与验证](Docs/SunShafts/README.md) · [云形对比](Docs/CloudDetail/overlook.png) · [采样局部放大](Docs/CloudDetail/sampling.png) · [云边与采样实验](Docs/CloudDetail/README.md) · [早期云形实验](Docs/CloudBanks/README.md) · [光照报告 PDF](Docs/CloudTransport/CloudTransport.pdf) · [光照原理、数据与复现](Docs/CloudTransport/Process.md)

## Milestones

| Week | Implementation |
| --- | --- |
| W6 | Ray–box intersection in object space, midpoint integration over the visible interval, Beer–Lambert transmittance, premultiplied composition |
| W9 | Perlin FBM base density, Worley edge erosion, height and coverage controls, animated local wind |
| W12 | Henyey–Greenstein directional scattering, a short secondary march for cloud self-shadowing, and opaque scene depth clipping |

## Archived experiments

The original cube test (MainScene), weather map study (CloudValley) and forest fog demo (MistForest) have been retired. The four landscapes still use the first-person controller in `Assets/MistForest/ForestExplorer.cs`. The editor command **Cloud Study > Build Mist Forest** can regenerate the forest for the midterm experiments.

[Forest screenshots](Docs/MistForest/07-fog-comparison.png) · [Midterm report](Docs/MistForest/MidtermReport.md) · [PDF report](Docs/MistForest/实时体积云渲染中期报告.pdf) · [Weather map](Docs/CloudValleyWeather/02-weather-map.png) · [Valley lighting](Docs/CloudValleyLighting/Refined/03-back-refined.png)

## Sunset cloud sea

Open `Assets/Scenes/SunsetSea.unity` and enter Play. Click Game view for first-person movement. Keys 1, 2 and 3 switch before sunset, sunset and after sunset. WASD walks, Shift runs, Space jumps, R resets to the platform and Escape releases the cursor. F2 switches cloud sampling quality.

The scene uses an original procedural observation deck, mountain silhouettes, volumetric cloud sea and an artistic gradient sky with a sun disk. Cloud Study > Capture Sunset Sea renders three fixed-camera frames and depth-clipping diagnostics. The recorded Play-mode input check passed walking, jumping, eye-height camera positioning and key-3 stage switching. The platform collision checks passed grounding, lateral motion and front parapet blocking. Mouse feel and exhaustive edge-case traversal remain unmeasured.

[Three stages](Docs/SunsetSea/06-three-stages.png) · [Ridge occlusion](Docs/SunsetSea/07-ridge-comparison.png) · [Implementation and validation](Docs/SunsetSea/Process.md)

## Current cloud-sea lighting study

`SunsetSea.unity` now uses a connected cloud deck, a 10-micrometre HG–Draine droplet-phase fit (Jendersie & d'Eon, 2023), and four scattering octaves inspired by Frostbite / Wrenninge. The higher-order terms replace the legacy bounce heuristic. The archived forest and valley experiments used the legacy lighting default.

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
