# 云海与山脊的大气透视

2026-12-06。本阶段在连续云海、HG–Draine 相位与分阶多重散射之后，补上物体到相机之间空气的影响。远处云与山脊逐渐融入天空，近处保留原有明暗。保存后的 `Assets/Scenes/SunsetSea.unity` 已启用完整模式；迷雾森林与山谷材质仍默认关闭。

## 实拍对照

均为 Unity GPU 渲染，左为上一阶段，右为本阶段。相机、云密度、太阳参数和显示变换相同。

![日落前](01-before-sunset-comparison.png)
![日落时](02-sunset-comparison.png)
![日落后](03-after-sunset-comparison.png)

日落时远端云层原来与前景一样清晰，边界容易显得粘在天空上。加入空气透射后，远端对比度减弱，颜色向晚霞靠近。山脊也使用同一组空气参数，减少黑色剪影与远云之间的脱节。日落后仍保持零直射太阳光，没有通过增加曝光来制造亮边。

![关闭、仅云、云与山脊一起处理](04-ablation.png)

中间图仅处理云，说明只修改云材质会留下黑色远山；右图同步处理不透明场景。山脊轮廓仍由场景深度裁剪，空气透视不会让云穿过山体。

## 算法与实现

1. 保留原有逐步积分的云内光照。每一步用 `w = T_before * (1 - T_step)` 表示这一步对可见云不透明度的贡献，计算 `sum(w * distance) / sum(w)` 作为可见云的代表距离。空区域和被前方云遮住的后方区域不会按相同权重影响距离。
2. 空气密度随高度按 `exp(-max(worldY, 0) / H)` 衰减。沿视线解析积分，得到空气光学路程；另外处理水平视线、地面以下与跨越地面的情况，避免接近水平方向的数值不稳定。
3. 用 Beer–Lambert 关系计算 RGB 空气透射 `T_air = exp(-sigma_RGB * opticalLength)`。距离越长，物体自身颜色保留得越少。
4. 空气的补入颜色取自当前场景天空的地平线色、天顶色与宽太阳辉光，省略太阳圆盘。云与山脊、日落前中后三个阶段共用这些输入。
5. 云使用预乘透明度合成：`L_new = T_air * L_cloud + opacity * (1 - T_air) * L_sky`，不修改云的不透明度。乘上 opacity，避免没有云的透明像素额外发出雾光。
6. 在不透明物体渲染之后、透明云之前，从深度恢复山体的位置和距离，用同一公式处理不透明颜色。跳过深度为远平面的天空像素。该 URP RenderGraph pass 仅对带 `SunsetAerialPerspective` 标记的相机执行。

相关实现：`Assets/Shaders/AerialPerspective.hlsl`、`Assets/Shaders/AerialPerspectiveComposite.shader`、`Assets/Shaders/VolumetricFog.shader`、`Assets/SunsetSea/SunsetAerialFeature.cs`、`Assets/SunsetSea/SunsetSeaLighting.cs`。PC renderer 注册新 feature，同时由当前 URP 版本重新序列化；SSAO 的效果参数保持原值，旧资源字段迁移到当前管线的资源系统。

## 控制条件

| 项目 | 数值 |
| --- | --- |
| 相机 | (0, 39.2, -4)，俯角 8°，FOV 62°，远平面 650 m |
| 输出 | 1280 × 720；HDR float 中间目标；共同 ACES / 固定 0 EV |
| 积分预算 | 192 视线 / 8 太阳 / 3 天空样本 |
| 云内光照 | HG–Draine，10 微米；单次散射 + 3 项高阶近似 |
| 空气基准消光 | 0.0025 / m；RGB 倍率 (0.75, 1, 1.3) |
| 近处无雾距离 / 高度尺度 | 20 m / 200 m |
| 太阳高度 | 20° / 4° / -6°；最后一组直射强度为 0 |
| 动态条件 | 对照时噪声运动冻结；运行时保留原有云运动 |
| 实测环境 | Unity 6000.6.0f1；系统报告 NVIDIA GeForce RTX 4070 Laptop GPU |

空气参数是针对本场景尺度选择的艺术参数，不代表实测气象条件。完整机器记录在 [conditions.txt](conditions.txt)。

## 验证

| 检查 | 结果 |
| --- | --- |
| 上一阶段连续性 | Before 日落帧与上一阶段 Multiple 日落帧 PNG 字节哈希完全相同 |
| 云形 | 密度源码 SHA256 在各次捕获前后不变，记录于 conditions.txt |
| 显示 | 每组 HDR 捕获检查通过；曝光与色调映射相同，无提前截断 |
| 关闭空气密度 | 五张诊断帧均恢复 Before，RGB 总差大于 6 的像素为 0 |
| 天空 / 近处平台 | 指定天空区域和 20 m 内平台区域的变化像素均为 0 |
| 仅云模式 | 关闭云后与 Before 的无云帧一致，确认未修改背景 |
| 山脊与平台遮挡 | 正常深度时指定不透明区域与无云帧一致；禁用深度裁剪后云覆盖这些区域，分别有 800 / 52000 个像素变化 |
| 高度积分 | 120 种距离、高度、方向组合，与 12000 段独立数值积分对照，最大误差约 1.02e-6 m |
| 透明合成 | 预乘透明度合成与分层空气解析表达式一致，最大双精度误差约 1.12e-16 |
| 编译 | C# 独立编译通过；Unity 捕获检查两种 shader 均无编译错误 |

固定图像带统计中，远云的平均 RGB 变化为 0.1190，近云为 0.0277；远云相邻像素梯度从 0.01172 降至 0.00943，近云从 0.00204 降至 0.00190。这里只用于说明当前画面远处变化更强，不是物理误差、感知质量评分或性能测量。

原始图与诊断：`Before/`、`CloudOnly/`、`After/`、`ZeroDensity/`。复现：Unity 菜单 **Cloud Study > Apply and Capture Aerial Perspective**；然后运行 `python Docs/CloudAerial/verify_aerial.py`、`pwsh -File Docs/CloudAerial/verify_images.ps1` 和 `pwsh -File Docs/CloudAerial/compose_comparisons.ps1`。历史光照实验单独关闭空气效果，避免将两个阶段混在一起。

## 来源与局限

参考 [Frostbite 2016，第 5.9.1 节](https://media.contentapi.ea.com/content/dam/eacom/frostbite/files/s2016-pbs-frostbite-sky-clouds-new.pdf#page=43) 的云代表距离与大气合成思路；本项目将距离权重适配为每步的可见不透明度贡献。另参考 [Hillaire 2020](https://sebh.github.io/publications/egsr2020.pdf) 对统一天空与空气透视的讨论。

本轮采用解析高度雾和已有天空颜色作为空气源项，**没有实现完整行星大气、Rayleigh/Mie 光谱输运或多重散射 LUT**。云的厚度被压缩为一个代表距离，不能精确表达同一像素多层相隔很远的云。空气尚未接收云投影，也没有求解太阳穿过整片大气后的光谱变化。本轮优先改善空间融合，未声称提高帧率；PC 模式新增一次不透明场景合成，尚未做独立 GPU 计时。
