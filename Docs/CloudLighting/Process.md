# 云海光照：HG–Draine 相位与分阶多重散射

本阶段只修改光照和共同的显示管线，保留连续云海的密度函数、天气布局、场景几何和相机。目标是改善朝向太阳时的散射分布，以及云体暗部的受光层次；本轮不是完整的物理云渲染器。

## 相位函数

采用 Jendersie 与 d’Eon（SIGGRAPH 2023）的 HG–Draine 混合拟合。一个很窄的 HG 前向峰与较宽的 Draine 分量混合，参数由平均水滴直径决定。本轮选取 10 微米，限制可调范围为论文大粒径拟合的 5–50 微米。

实现位于 `Assets/Shaders/CloudScattering.hlsl`，独立按论文公式编写。相位统一除以各向同性值 `1/(4π)`，与旧渲染器的相对相位单位一致。窄峰计算使用稳定分母，没有沿用旧 HG 的 `g<=0.8` 限制，以免把新拟合的前向峰压平。

## 多重散射近似

参考 Frostbite 2016 第 5.8 节的 scattering octaves 思路，累加一层单次散射和三层高阶近似：

- 有效散射系数逐阶乘 `a=0.45`，有效消光系数逐阶乘 `b=0.60`。
- 每阶分别积分朝向光源的透射和朝向相机的透射。
- 相位的方向性逐阶乘 `c=0.45`；同时减弱 Draine 角度项，使后续分量趋向各向同性。这是针对 HG–Draine 的本项目适配。
- 用解析步积分 `(1-exp(-sigma_t*ds))*sigma_s/sigma_t` 累积，保留每阶独立的视线透射。四阶不是对真实“恰好四次反弹”的精确求解。
- 约束 `a<=b`，单次散射反照率取 1，使每个有效介质的散射系数不超过消光系数。这个约束不等于对整个近似模型的全局能量守恒证明。
- 启用多重散射后停用旧 `_CloudBounce` 启发式补亮，避免重复加光。当前高阶项处理太阳光，天空仍沿用原来的上行透射补光，没有求解天空或地面反弹的完整多重散射场。

## 逐项对照

| 模式 | 相位 | 云内额外光照 |
| --- | --- | --- |
| Baseline | 原双瓣 HG | 原启发式 CloudBounce |
| PhaseOnly | HG–Draine | 保留原 CloudBounce，用于观察仅换相位的差异 |
| Multiple | HG–Draine | 用四阶近似替代原 CloudBounce |

相机 `(0,39.2,-4)`，俯角 8°，视野 62°；1280×720；视线/太阳/天空步数预算 192/8/3；密度倍率 0.095；风偏移冻结。云密度文件在验证前后 SHA-256 相同。

除三个日落阶段（太阳高度 20°、4°、-6°）外，还固定同一相机和日落光源颜色/强度，拍摄太阳方位 15°、-75°、-165°的正光、侧光、背光对照。实际条件见 `conditions.txt`。

![日落时逐项对照](07-ablation.png)

![同镜头日落对照](02-sunset-comparison.png)

![正光](04-front-comparison.png)

![侧光](05-side-comparison.png)

![背光](06-back-comparison.png)

## HDR 显示与截图修正

第一轮沿用 8 位渲染目标直接截图，云区约 25.62% 的像素至少一个通道达到 254/255 附近，难以保留新散射产生的亮部层次。原始截图与测量保存在 `PreTone/`。

最终三个模式全部使用相同的 ACES 映射、固定 0 EV 曝光，没有自动曝光。SunsetSea 增加独立的显示 Volume，其他场景不添加此 Volume。

截图改用半精度浮点 HDR 目标，先经过相同色调映射，再转换为 sRGB PNG。还修正了当前 URP 的 `SingleCameraRequest` 不自动更新 Volume 的问题，截图时创建并更新独立的 VolumeStack；每张图记录实际 ACES 状态、曝光和有限数检查结果，见各目录 `display-verification.txt`。

因此，最终 Baseline 使用旧光照算法，但显示变换与上一阶段原始图片不同，不能将两者逐字节相等作为本轮验收条件。`PreTone/Baseline-02-sunset.png` 与上一阶段原图完全相同，证明旧光照分支在引入共同显示变换前复现了原结果。

## 验证数据

在固定云区掩码（基线图与关云图的 RGB 绝对差之和大于 6，且 y=280..569）上，最终统计为：

| 指标 | Baseline | PhaseOnly | Multiple |
| --- | ---: | ---: | ---: |
| 云区平均线性化 PNG 亮度 | 0.1401 | 0.1510 | 0.2318 |
| 至少一个通道达到 254/255 附近的像素占比 | 0% | 0.047% | 0.284% |

这些是经过显示映射的图像指标，不是物理辐射能量、真实性得分或性能数据。背光时变化最明显；正光下差异相对较小，保留了对照图片而未调整各模式曝光来扩大差异。

- 三个模式关闭云层后的背景图 SHA-256 完全相同，侧光背景也一致。
- 观景台取样区域 `(200,590,800,65)`，正常裁剪与关云图差异像素为 0，禁用深度裁剪后为 52,000。
- 山脊取样区域 `(1250,380,20,40)`，正常裁剪与关云图差异像素为 0，禁用深度裁剪后为 800。这是局部遮挡验证。
- 对直径 5/10/20/50 微米、四种相位展宽状态做了 16 组数值积分：球面积分归一化及一阶矩通过，最大归一化误差约 `4.54e-12`。
- 分段解析积分与均匀介质闭式解的最大误差约 `7.24e-15`。这些为 CPU 双精度公式检查；另行完成 Unity 实际着色器编译、有限数输出及图像检查。

## 复现与限制

Unity 菜单：`Cloud Study > Apply and Capture Mie and Multiple Scattering`。默认材质启用 Multiple；`Cloud Lighting Model` 可切回旧版或仅 Mie。数字键 1/2/3 的日落切换继续保留。

数值验证：`python Docs/CloudLighting/verify_phase.py`。图片验证和拼图分别使用同目录下 `verify_images.ps1` 与 `compose_comparisons.ps1`。

本轮没有改动既有的 100 米太阳光追踪上限、8 步太阳采样或天空模型。分阶法不能完整描述复杂方向的多次散射；未实现体积光场预计算、Mie 查表参照、地面反射或大气 LUT，也没有通过路径追踪对照证明当前场景物理准确。画面中的部分蓝紫色仍来自原有天空补光与日落光源设置。性能留待后续测量。

## 原始参考

- [Jendersie & d’Eon, 2023：项目主页、论文和补充材料](https://research.nvidia.com/labs/rtr/approximate-mie/)
- [Hillaire, 2016：Physically Based Sky, Atmosphere and Cloud Rendering in Frostbite，第 5.8 节](https://media.contentapi.ea.com/content/dam/eacom/frostbite/files/s2016-pbs-frostbite-sky-clouds-new.pdf#page=41)
