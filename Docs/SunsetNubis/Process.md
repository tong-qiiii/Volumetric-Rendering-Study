# 云海落日：参考 Nubis 的云形改进

> 历史阶段记录：这版仍由五组孤立云团组成，整体布局未达到云海目标。当前已继续改为连续云层，最新实现、截图与验证见 [连续云海改进](../ContinuousCloudSea/Process.md)。下文参数描述的是本阶段历史版本。

本阶段先改进密度场，沿用原有双瓣 HG、天空补光和场景深度融合。这里是参考 Nubis 密度建模思路的课程实现，不是完整复现 Decima / Nubis，也没有引入 OpenVDB 或流体模拟。

## 改了什么

1. 原版使用多个球形体积的并集，加 Perlin 扰动，并缓存最终密度。新版用五组二维覆盖范围和各自的底部、顶部高度定义云的布局，再用三维 Perlin–Worley 填充。前景两组适当收窄，保留晴空间隙。
2. 高度分布控制云底渐入、云腹密度和云顶收束。五组顶部高度分别为 52、42、56、48、43 米；体积范围高度为 -60 至 60 米，顶端密度在边界前归零。
3. 生成 128³ RGBAHalf 周期噪声纹理。R 是 Perlin–Worley 基础形态，G/B/A 是不同频率的反转 Worley；使用相同的世界米制尺度采样，避免把三维细节拉成水平条带。
4. 较低频的细胞变化打散大轮廓，高频 Worley 用密度重映射侵蚀边缘，再调整云核的密度过渡。目标是保留连贯云团，同时增加轮廓起伏和内部凹凸。
5. 保存的是可重复采样的噪声，不是新版的整片最终密度。运行时仍逐步计算密度、太阳透射和天空透射；原有风偏移继续驱动噪声与云布局移动。当前没有模拟对流生长或天气演化。

## 对照方法

在同一次 Unity 编辑器运行中，依次拍摄原版密度缓存分支和新版密度分支。两者使用同一场景、同一相机、同一光照函数，并冻结风速。

| 项目 | 两版共同设置 |
| --- | --- |
| 场景 | Assets/Scenes/SunsetSea.unity |
| 相机 | (0, 39.2, -4)，俯角 8°，视野 62° |
| 分辨率 | 1280 × 720 |
| 视线 / 太阳 / 天空步数 | 192 / 8 / 3 |
| 密度倍率 | 0.095 |
| 太阳高度 | 日落前 20°、日落时 4°、日落后 -6° |
| 光照模型 | 沿用原有双瓣 HG 与天空补光 |

Before 和 After 下分别保存三个时刻、关闭深度裁剪、关闭云层的原始截图。关闭云层的图片用于检查场景背景一致性；关闭深度裁剪用于检查前景遮挡，而不是作为正常效果图。

## 本轮验证结果

- Unity 6000.6.0f1 实际渲染了三个日落阶段，着色器支持检查通过，未检出本轮 C# 或着色器编译错误。
- 两版关闭云层的截图 SHA-256 完全相同，背景、镜头和日落时刻一致。
- 观景台取样区域 `(200,590,800,65)`：正常深度裁剪时，与关闭云层的图相比没有像素变化；关闭深度裁剪后，有 32,041 个像素出现明显变化。
- 右侧山脊取样区域 `(1200,500,30,40)`：正常深度裁剪时，与关闭云层的图相比没有像素变化；关闭深度裁剪后，有 636 个像素出现明显变化。它验证的是这处山脊能挡住后方云层，不是对全部山体逐像素证明。
- 像素“明显变化”定义为 RGB 三通道绝对差之和大于 6。原始结果见 `pixel-validation.json`。
- 观察到云腹较连贯、内部细胞起伏更丰富；前景仍有较宽的大云面，现有补光也使阴影偏蓝紫。这些仍是后续调整项，不能将本轮截图称为完全写实的云。

对照图：

![日落前](01-before-comparison.png)
![日落时](02-sunset-comparison.png)
![日落后](03-after-comparison.png)

## 复现

打开 SunsetSea，执行 `Cloud Study > Apply and Capture Nubis-Inspired Cumulus`。脚本生成或加载噪声资产、启用新版云形，重新输出 Before / After。Play 模式仍使用原有第一人称控制，数字键 1 / 2 / 3 切换日落阶段。

实现入口：`Assets/Shaders/NubisCloudDensity.hlsl`、`Assets/Shaders/BakeNubisNoise.compute` 和 `Assets/SunsetSea/Editor/SunsetNubisStudy.cs`。材质开关 `_NubisShape` 选择新版；要恢复原版缓存路径，设 `_NubisShape=0`、`_UseBakedDensity=1`。

## 参考与后续

- [Guerrilla：Nubis — Authoring Real-Time Volumetric Cloudscapes with the Decima Engine](https://www.guerrilla-games.com/read/nubis-authoring-real-time-volumetric-cloudscapes-with-the-decima-engine)
- [SIGGRAPH 2017 Nubis slides](https://www.advances.realtimerendering.com/s2017/Nubis%20-%20Authoring%20Realtime%20Volumetric%20Cloudscapes%20with%20the%20Decima%20Engine%20-%20Final%20.pdf)

本阶段验证形态和遮挡，不据此宣称更高帧率或达到 AAA 游戏的完整云系统。下一阶段再比较新的 Mie 相位近似和云内多重散射；云底颜色、背光亮边的物理准确性也需要在那一阶段继续完善。
