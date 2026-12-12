# 云海落日 · 云形与光照实验

[四页报告](CloudTransport.pdf) · [观景台对照](comparison.png) · [高机位对照](overlook.png) · [三时段](stages.png) · [实测数据](image-validation.json)

![同一高机位的云海落日](overlook.png)

## 进入场景

用 Unity 6000.6.0f1 打开 `Assets/Scenes/SunsetSea.unity`，使用 PC 的 URP 渲染器，进入 Play。单击 Game 窗口后使用 WASD 和鼠标，Esc 释放指针。天空表和三维光场在运行时创建，编辑模式下静态预览可能只有旧的天空和分阶散射。

| 输入 | 观察方法 |
|---|---|
| 1 / 2 / 3 | 日落前、日落、日落后。日落后太阳直射归零，适合检查异常亮边 |
| F3 | 开关投射到不透明表面的云影。遮挡云体的场景深度裁剪一直开启 |
| F4 | 默认 4 三维光场，依次切到 5 单次散射、0 双瓣 HG、1 HG–Draine、2 分阶散射、3 Beer–Powder，再回到 4 |
| F5 | 切换新旧云形。云影和光场也读取同一参数 |
| F6 | 比较原来的天空渐变和加入散射查找表的天空 |
| F2 | 已有的采样质量切换。下面的固定截图没有切换质量档 |

## 从密度到最终像素

1. **连续云体。** 参考 [Guerrilla 的 Nubis](https://www.guerrilla-games.com/read/nubis-authoring-real-time-volumetric-cloudscapes-with-the-decima-engine)。在已有世界空间密度上，以天气场调节大区域起伏，局部对流强度控制云顶高度。用 72 米、24 米两个尺度的扭曲噪声扰动云边，在下方保留相连的云层。详见 [密度函数](../../Assets/Shaders/NubisCloudDensityWorld.hlsl)。这是程序化密度加规则体素网格，未引入 OpenVDB。
2. **单次散射。** 沿相机视线逐段累积，分段贡献乘以前方透射率和本段被消光的比例。直射项使用原有的 [HG–Draine 拟合](../../Assets/Shaders/CloudScattering.hlsl)，以水滴直径调节散射角分布，默认 10 微米。参考 [Jendersie 与 d’Eon](https://research.nvidia.com/labs/rtr/approximate-mie/)。双瓣 HG 与拟合模型共用旧补光，仅用于相位对照。单次散射对照保留天空补光，关闭经验反弹光。
3. **云内传播。** [计算着色器](../../Assets/SunsetSea/Resources/CloudTransport.compute) 先对 256 × 48 × 224 个体素写入密度，再向太阳方向最多采样 64 次，得到到达该点的直射光比例。每轮从正二十面体的 12 个顶点方向各取最多 8 段，沿 64 米范围累计上一轮的光。每段贡献为前方透射率 × 本段消光比例 × 上一阶源项。将各方向平均并累计，连续三轮近似二至四次散射。R、G、B、A 分别存消光系数、累计间接入射量、最近一阶源项和直射透射率。视线积分以 G 通道作为间接入射项，再应用局部反照率，未叠加旧反弹光或分阶结果。
4. **缓存与局限。** [光场管理](../../Assets/SunsetSea/CloudLightVolume.cs) 在太阳方向、云容器、噪声纹理或相关密度和散射参数变化时重算。平移式风场用与密度相同的位移查询，改变相机不会重算。两张 RGBAHalf 三维纹理约占 42 MiB。无计算着色器或不支持随机写入时使用旧的分阶近似和天空。高阶采用各向同性近似，只传播太阳光。实时直射路径保留原有 100 米上限，光场中的太阳遮蔽计算到体积边界。有限网格和边界处平移仍有误差。旧分阶方法参考 [Frostbite](https://media.contentapi.ea.com/content/dam/eacom/frostbite/files/s2016-pbs-frostbite-sky-clouds-new.pdf#page=41)。
5. **天空与地形。** 参考 [Hillaire 的天空渲染方法](https://sebh.github.io/publications/egsr2020.pdf)。[天空查找表](../../Assets/SunsetSea/Resources/SunsetSkyView.compute) 对球形大气做单次散射积分，按相对太阳方位和仰角查询，混合原有天空调色。天空、云和远山使用一致的天空光颜色做显示与空气透视。云内天空补光仍用独立的向上遮蔽采样。保留解析的高度雾、艺术化太阳圆盘和暮光底色。未实现全套行星大气多重散射。
6. **视线分段。** [视线着色器](../../Assets/Shaders/VolumetricFog.shader) 在场景深度截断后的区间，将归一化边界 t 映射到 0.35t + 0.65t²。相邻边界的差给出实际积分步长，抖动幅度缩至原有的 45%。均匀采样与重新分段比较时，近处选区水平亮度二阶差的平均绝对值从 0.495 降至 0.417。该指标也受真实纹理影响，只作为细斜纹的辅助观察，不代表画质评分或性能提升。

## 控制变量和结果

执行 **Cloud Study > Capture Cloud Transport**，使用临时材质和预览场景导出 24 张图。镜头固定在 (0, 39.2, −4)，俯角 8°。仅末两张改用 (0, 55, 12)，俯角 10°。1280 × 720，ACES，曝光 0 EV，视线、直射、向上采样上限分别为 192、8、3。除明确标注的实验，冻结风相位，太阳高度 4°，方位 −165°。

| 序号 | 改动或检查 |
|---|---|
| 01、02 | 同一次运行中重渲染上一阶段的配置，再仅改变云形。01 与历史归档图全帧平均通道绝对差约 3.02/255，未当作逐像素复刻 |
| 03、04 | [相位对照](phase.png)，原有经验补光不变 |
| 05、06、07 | [逆光散射对照](scattering.png)，固定云形和旧天空，分别为单次、Beer–Powder、三维光场 |
| 07、19、16 | 先只换天空，再调整视线分段与抖动。01 对 16 是整体比较 |
| 08、12 | 改变风相位并验证缓存复用。切换时段再回到日落，12 与 16 一致 |
| 09、10、11、17、18 | 日落前后新旧配置。日落后 10 与单次散射对照 11 一致 |
| 13、14、15、16 | 禁用深度裁剪、隐藏云、密度归零、正常结果。14 与 15 一致。右侧山脊 x=1250–1269、y=380–419 共 800 个像素，正常超阈值 0，禁用深度后 800 |
| 20、21、22 | [侧光对照](side.png)，方位 −75°，该组三张均使用新的视线分段 |
| 23、24 | 高机位观察新旧云顶轮廓，避开近景栏杆 |

固定选区 x=338–1079、y=310–554，共 181,790 像素。8 位 RGB 通道绝对差之和大于 6 计为超阈值。与各自的单次散射相比，三维光场在逆光和侧光下分别有 57,920 和 116,379 个像素超阈值。两组采用不同视线分段方式，各自组内控制相同。Beer–Powder 根据光学厚度调节直射项，单通道最大差仅为 4 和 3，两组均无像素超过阈值。这个弱响应保留在结果中。

[GPU 回读](conditions.txt) 检查了有限值、非零间接光、风移复用与太阳方向失效。[Play 模式记录](play-check.txt) 来自隔离工程中的 Unity Input System 虚拟键盘。批处理启动期间编辑器搜索索引出现一次异常，云层按键序列仍执行完毕。此处没有测量帧率、真人操作手感或离线路径追踪误差。

在仓库根目录运行下列命令重新核验。图像检查依赖 NumPy、Pillow，拼图脚本使用 Windows PowerShell 和微软雅黑。

```powershell
python Docs/CloudLighting/verify_phase.py
python Docs/CloudShadows/verify_shared_density.py
python Docs/CloudTransport/verify.py
& ./Docs/CloudTransport/compare.ps1
```
