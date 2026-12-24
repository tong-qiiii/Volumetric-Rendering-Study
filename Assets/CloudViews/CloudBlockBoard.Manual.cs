using UnityEngine;
using UnityEngine.InputSystem;
using static CloudStudioStyle;

public sealed partial class CloudBlockBoard
{
    // The scene and the graph share one manual. Examples only go to the
    // clipboard. Looking something up must never replace a draft or its undo stack.
    sealed class ManualPage
    {
        public readonly string title,summary,example;
        public readonly string[] codeLines;
        public readonly int kind,lines;
        public readonly (string key,string meaning)[] rows;

        public ManualPage(string title,string summary,int kind,string example,
            params (string key,string meaning)[] rows)
        {
            this.title=title;
            this.summary=summary;
            this.kind=kind;
            this.example=example;
            this.rows=rows;
            codeLines=example.Split('\n');
            lines=codeLines.Length;
        }

        // The first codeLines keys are the actual source. Remaining rows are
        // tuning suggestions and must never be pasted into the editor.
        public ManualPage(string title,string summary,int kind,int codeLines,
            params (string key,string meaning)[] rows)
            :this(title,summary,kind,
                string.Join("\n",System.Array.ConvertAll(rows,row=>row.key),0,codeLines),rows){}
    }

    static readonly ManualPage[] ManualPages={
        new("快速上手","塑形决定哪里有云，相函数决定光偏向哪里，散射决定有多少光照进视线。",
            2,"float gain = slider(0.45, 0, 1, 0.01);\nreturn phase * beer(tau) + gain * fill;",
            ("生成世界    G","选「混合」从平原出发，V 切换生态，R 回起点。按住 Shift 加速飞行。Enter 应用，Esc 取消。"),
            ("创建或选择云","在「造云」选一种云形，单击放置。也可选中生成的云团，按 B 打开它的蓝图。"),
            ("换云形","在「积木库」选「云体塑形」。除了 3 种基础云形，还能切换 5 种场景云形与 8 种生态云形。"),
            ("换光照","预览上方的 A、B、C、D、F 同时换相函数与散射。左侧积木库可单独换一块。"),
            ("拖动滑块","点塑形块，切到右侧「参数」。试着调节落日云海的云顶起伏，用「按住对比」看原效果。"),
            ("自写代码","选「散射」和「+ 自写」，在「代码」里粘贴下方示例。「参数」中拖动 gain 调节补光。"),
            ("手动连线","把积木拖到画布上，从右侧端口连到同色输入。只接入最终输出的积木影响预览。"),
            ("应用与保存","Ctrl + Enter 应用到当前云，Esc 放弃草稿。退出运行前，回到场景点「保存」。")),
        new("云体塑形","对云里的每个位置算一个数，表示这里有多浓。下面的示例把体积箱底部四分之一挖空。",
            0,"if (h < 0.25) return 0;\nreturn mask;",
            ("mask    笔刷范围","0 到 1。靠近笔刷中心通常更大，靠近边缘更小。公式只能在笔刷内造云。"),
            ("noise    翻滚噪声","0 到 1。随时间变化。加上 noise − 0.5 会让有些位置变浓，有些位置变淡。"),
            ("h    高度比例","箱底为 0，中间为 0.5，箱顶为 1。把示例中的 0.25 改成 0.5 就只留上半部分。"),
            ("x、y、z    箱内坐标","依次沿箱宽、箱高、箱深变化，各轴从 −1 到 1。箱心是 (0, 0, 0)，y = 2*h − 1。"),
            ("return    输出密度","0 代表空，1 代表最浓。中间值产生薄云，超出范围会限制到 0 至 1。"),
            ("试试只写 return 1;","笔刷内密度取最大值。边缘仍会淡出，云团面板的消光倍率也会影响最后的浓淡。")),
        new("相函数","算出当前方向能分到多少光。返回的数会交给散射积木，名称为 phase。",
            1,"return hg(mu, g);",
            ("mu    朝哪边看","视线与太阳方向的夹角余弦。朝着太阳为 1，侧对太阳为 0，背对太阳为 −1。"),
            ("g    光偏向哪边","预览下方的滑块，范围 −0.95 到 0.95。示例中正值偏向太阳一侧，负值偏向相反方向。"),
            ("order    当前项号","散射块用到 order 时依次取 0、1、2、3。只有相函数用到它时，始终取 0。"),
            ("return    方向权重","1 表示与均匀散射一样强，2 表示该方向强一倍。返回值限制在 0 到 4096。"),
            ("试试只写 return 1;","所有方向的权重相同。云内遮挡和其他光照仍会产生明暗。"),
            ("滑块没有效果时","粘贴示例，确认散射块读取了 phase，再把 g 从 0 拉到 0.8，朝太阳看亮边。")),
        new("散射","算出这个位置向视线贡献多少光。示例将直射和间接光相加，把 0.5 改成 0 可关掉这项补光。",
            2,"float direct = phase * beer(tau);\nreturn direct + 0.5 * fill;",
            ("phase    方向权重","上游相函数返回的数。乘上它，亮度就会随观察方向变化。"),
            ("mu    观察角度","朝太阳为 1，侧对为 0，背对为 −1。可用它控制某种效果在哪个方向更明显。"),
            ("tau    向光光学厚度","向太阳看穿过的云越厚，它越大。取值 0 到 16。beer(tau) 给出直射光剩余比例。"),
            ("fill    间接光","从周围云体传播来的补光，取值 0 到 2。调大它的系数，背光处通常会变亮。"),
            ("order    当前项号","读取它会计算 0、1、2、3 四项并分别累积。省略它只计算第 0 项。"),
            ("confidence    置信度","取值 0 到 1。数值越大，预设 F 越依赖三维光场提供的间接光 fill。"),
            ("return    当前项贡献","取值 0 到 128。设为 0 会去掉该项光照，环境光与云体遮挡依然保留。")),
        new("自定义代码","先看最后的 return 找输出，再向上找每个名字的来源。内置函数由编辑器提供，点左栏分类可查。",
            0,"float crest(float t, float k) {\n    if (t <= 0) return 0;\n    return pow(t, k);\n}\nfloat d = mask + 0.8 * (noise - 0.5);\nreturn crest(d, 1.4);",
            ("float d = …;","给算出的数取名 d，供后文使用。mask 和 noise 是输入，由系统提供。"),
            ("crest(d, 1.4)","调用积木开头定义的函数。t 取密度 d，k 取 1.4，pow(t, k) 压低较淡处的密度。"),
            ("if / else","条件成立执行 if，否则走 else。示例里当 t 不大于 0 时就直接返回 0。"),
            ("return    把数交出去","花括号内的 return 把数交回调用处。最后一行的 return 把密度交给渲染器。"),
            ("+=   -=   *=   /=   %=","更新局部变量。例如 d *= 0.5 会把 d 减半。每句末尾加英文分号，// 后可写注释。"),
            ("代码限制","每个函数最多 6 个参数，不能循环或递归。每块限 4096 字符，展开后限 256 条指令。")),
        new("操作与排错","只有连到「云体输出」的积木参与渲染。如果预览没有变化，先检查连线，再看画布底部的反馈。",
            -1,"",
            ("地形与云","天气会改变各地的云型，地形保持不变。云量调云团数量和大小，云密度调浓淡。应用后可单独选云调消光。"),
            ("光源双环","金环和青环都以云心为圆心，半径固定 88 米。拖动一环，另一环跟着转，保持垂直。"),
            ("移动太阳","点任一圆环将太阳放到该处，沿弧拖动可微调。也能直接拖动太阳。"),
            ("调整云体","左键拖动云团，按住 Shift 可穿过光环选云。用面板调整体积箱、消光和灯光强度。"),
            ("预览视角","在预览区拖动以绕云旋转，滚轮缩放。点击「看翻滚」播放动画，点击「放大」展开预览。"),
            ("复用积木","从「其他云团」拖入已应用的积木，会得到独立副本。复制散射块后请重新连接输入。"),
            ("新云散射","F4 只改新云的默认方案。已有云可在蓝图单独切换。「基于 F」表示你改过 F 配方。"),
            ("复制示例","在手册点「复制示例」，关闭手册，点对应类型的代码区，按 Ctrl + A，再按 Ctrl + V。"),
            ("撤销与重做","代码区用 Ctrl + Z 和 Ctrl + Y 撤销与重做文本。回到场景可撤销整次应用。"),
            ("未知变量或函数","检查拼写、大小写和积木类型。塑形可以读取 h，相函数可以读取 g，散射可以读取 tau。"),
            ("结果不是有限数","检查零除、负数开方、非正数取对数和指数溢出。修正后预览会继续更新。")),
        new("噪声与几何","将局部坐标放大后再取噪声，细节会变小。示例把一座带噪声的云塔融进笔刷轮廓。",
            0,"float lump = fbm(3*x, 3*y, 3*z);\nfloat tower = 1 - length3(1.1*x, 0.6*y, 1.1*z);\nreturn smoothstep(0.3, 0.8, smoothmax(mask, tower, 0.2) + lump - 0.5);",
            ("noise3(x, y, z)","给定三维位置，返回 0 到 1 的平滑值噪声。同一点得到相同的值。"),
            ("fbm(x, y, z)","叠加四层频率不同的噪声，归一化到 0 到 1。适合同时生成大团块与细碎边缘。"),
            ("length3(x, y, z)","返回该点到原点的直线距离。把 y 设为 0 可测量到竖直中心轴的距离。"),
            ("smoothmin(a, b, k)","平滑取较小值。k 控制过渡宽度，k 不大于 0 时等于 min(a, b)。"),
            ("smoothmax(a, b, k)","平滑取较大值。可用来融合两个密度场。k 不大于 0 时等于 max(a, b)。")),
        new("过渡与映射","将原始数值转换为密度、权重或亮度。示例逐渐削弱云底的密度。",
            0,"float baseFade = smoothstep(0.12, 0.4, h);\nreturn saturate(mask + noise - 0.5) * lerp(0.1, 1, baseFade);",
            ("step(edge, x)","硬阈值。x 小于 edge 时返回 0，否则返回 1。"),
            ("smoothstep(a, b, x)","当 x 从 a 到 b 时，输出由 0 平滑过渡到 1。两个边界不能相同。"),
            ("lerp(a, b, t)","按 t 在线性区间内插值。t 为 0 取 a，为 1 取 b，超出 0 到 1 时会外推。"),
            ("clamp(x, lo, hi)","将 x 限制在下界 lo 与上界 hi 之间。请让 lo 不大于 hi。"),
            ("saturate(x)","将 x 限制在 0 到 1 之间，等价于 clamp(x, 0, 1)。"),
            ("remap(x, a, b, c, d)","把区间 [a, b] 线性映射到 [c, d]。a 和 b 不能相同，超出范围时会外推。")),
        new("光照函数","相函数的结果以各向同性为 1。示例是 B 和 F 的默认相函数，需配合读取 order 的散射块。",
            1,"float scale = pow(0.45, order);\nreturn mieScale(mu, 10, scale);",
            ("hg(mu, g)","Henyey–Greenstein 相函数。mu 为夹角余弦，g 控制散射偏向，建议取绝对值小于 1。"),
            ("dualhg(mu, g1, g2, w)","混合两个 HG 瓣。权重 w 为 0 只取 g1，为 1 只取 g2。"),
            ("draine(mu, g, alpha)","Draine 相函数。alpha 控制额外的角度修正，设为 0 时与同参数的 HG 一致。"),
            ("mie(mu, diameter)","用 HG 与 Draine 的混合近似水滴散射。水滴直径以微米为单位，限制在 5 到 50。"),
            ("mieScale(mu, d, scale)","d 是水滴直径。scale 调节方向性，范围 0 到 1。取 1 等同于 mie，取 0 为各向同性。"),
            ("beer(tau)","返回 exp(−tau)，即光学厚度为 tau 时的直射透射率。tau 为 0 时全部透过。"),
            ("powder(tau)","返回 2 × (1 − exp(−2 × tau))。它是粉末增益，通常与 beer(tau) 相乘。")),
        new("基础运算","函数参数都是单个数。示例用幂函数提高云体对比度，再用 max 为密度设置下限。",
            0,"float d = saturate(mask + noise - 0.5);\nreturn max(0.12 * mask, pow(d, 1.6));",
            ("abs(x)   sign(x)","abs 返回绝对值。sign 按负、零、正分别返回 −1、0、1。"),
            ("floor(x)   ceil(x)   frac(x)","依次为向下取整、向上取整和 x 减去 floor(x)。例如 frac(−0.2) 等于 0.8。"),
            ("min(a, b)   max(a, b)","分别返回两个值中的较小值和较大值。"),
            ("sqrt(x)   pow(x, p)","平方根要求 x 不小于 0。pow 计算 x 的 p 次幂，负底数应使用整数指数。"),
            ("exp(x)   exp2(x)","分别计算自然常数 e 和 2 的 x 次幂。指数过大可能溢出。"),
            ("log(x)   log2(x)","分别求自然对数和以 2 为底的对数，要求 x 大于 0。")),
        new("三角函数","角度一律使用弧度。PI 或 pi 表示圆周率。示例在云体的水平方向生成波浪状起伏。",
            0,"float wave = sin(2*PI*x) * cos(2*PI*z);\nreturn smoothstep(0.18, 0.58, mask + 0.22 * wave);",
            ("sin(t)   cos(t)","返回弧度 t 的正弦和余弦，范围为 −1 到 1，周期为 2 × PI。"),
            ("tan(t)","返回正切值。在 PI/2 的奇数倍附近会非常大。"),
            ("asin(x)   acos(x)","返回反正弦和反余弦，输入范围 −1 到 1。acos(mu) 可将夹角余弦还原为弧度。"),
            ("atan(x)","返回反正切，表示斜率 x 对应的角度，范围在 −PI/2 到 PI/2 之间。"),
            ("atan2(y, x)","返回从正 x 轴指向点 (x, y) 的有向角，范围 −PI 到 PI。注意先传 y。")),
        new("参数滑块","选中积木，在右侧「参数」里拖动滑块。切到「代码」，就能看到数值同步写回了哪一行。",
            2,"float gain = slider(0.45, 0, 1, 0.01);\nreturn phase * beer(tau) + gain * fill;",
            ("试一次暗部补光","复制下方示例到散射块。调低 gain 可减少间接光，调到 0 只保留直射项。"),
            ("给已有变量加滑块","例如已有 float gain = 0.45; 这一行。点「参数」里的「设置」，找到 gain，点「+ 滑块」。"),
            ("想调公式里的某个数","先给它起名。把 0.45 * fill 写成 gain * fill，再在前面单独声明 float gain = 0.45;"),
            ("slider(值, 下限, 上限, 步长)","依次写四个数字。示例的当前值是 0.45，最小为 0，最大为 1，每次微调 0.01。"),
            ("在哪里声明","写在积木最外层的 float 声明中。自定义函数放在前面，需要时把滑块值传给函数。"),
            ("范围和步长","下限要小于上限，当前值要在范围内。步长要大于 0，且不能超过上限减下限。"),
            ("移除滑块","在「设置」里移除滑块会保留当前数值。使用这个变量的算式可以继续工作。"),
            ("拖动后没变化","检查积木是否连到了输出、变量是否用在算式中。先试一试范围两端，再微调。")),
        new("场景塑形函数","选「高精度」调用原场景函数，选「简版公式」逐行修改几何。两个版本都能接入自己的相函数和散射。",
            0,"float cut = slider(0.2,0,0.8,0.01);\nfloat cloud = sceneFair(0.28,0.55,0.79);\nreturn cloud * smoothstep(cut,cut+0.08,h);",
            ("sceneDeck(a,b,c)","落日云海。依次调整云顶起伏、云顶高度和翻滚强度。"),
            ("sceneFair(a,b,c)","晴空积云群。依次调整风切变、云胞大小和翻滚强度。"),
            ("sceneMarine(a,b,c)","海上云街。依次调整云带间距、弯曲和厚度。间距至少为 0.01。"),
            ("sceneStorm(a,b,c)","风暴砧云。依次调整砧顶宽度、砧顶偏移和云柱宽度。两处宽度至少为 0.01。"),
            ("sceneLab(a,b,c)","实验云团。依次调整边缘侵蚀、云底深度和主云瓣半径。"),
            ("cloudDetail(a,b,c)","返回多尺度噪声。依次调整空间扭曲、云瓣起伏和细节侵蚀，1 为默认强度。"),
            ("参数与返回值","三个参数可用数字、已声明的常量或滑块。先用 float 单独接收 0 到 1 的结果。"),
            ("继续写代码","每块可调用一次。结果可重复使用，能搭配 h、x、y、z 和 mask 或 noise 其中之一。")),
        new("生态塑形函数","在「生态云形」里选高精度预设。每朵云保留独立的形状和光照。以下参数按传入顺序说明。",
            0,"float floorH = slider(0.26,0.12,0.55,0.01);\nfloat cloud = ecoCumulus(floorH,0.26,1.02);\nreturn cloud;",
            ("ecoCirrus(a,b,c)","羽状卷云。依次调整卷曲、丝缕浓度、风丝扰动。局部 X 指向下风。"),
            ("ecoCumulus(a,b,c)","单朵淡积云。调整云底高度、风切变、轮廓起伏。与晴空积云群共用云瓣和侵蚀计算。"),
            ("ecoBank(a,b,c)","层积云。调整云胞数量、云隙大小、云带厚度。云带沿局部 Z 延伸。"),
            ("ecoLens(a,b,c)","荚状云。调整叠层间距、边沿柔度、轮廓起伏。"),
            ("ecoPlume(a,b,c)","旗云。调整旗尾倾角、收窄程度、风丝扰动。"),
            ("ecoRelief(a,b,c)","返回随体积箱缩放的噪声。调整扭曲、云瓣起伏、边缘侵蚀。可与 mask 组合。"),
            ("编辑方法","每块只调用一次场景或生态函数。先把结果存入变量，再用 return 输出 0 到 1 的密度。"))
    };

    // NewCustom and the walkthrough deliberately share the same examples.
    static string DIYExample(int kind)=>Walkthroughs[kind].example;
    static readonly ManualPage[] Walkthroughs={
        new("自写塑形  ·  云环","在「参数」里把 radius 从 0.52 调到 0.32，看云环缩小。再把 roughness 调到 0，观察光滑的轮廓。",
            0,9,
            ("float ring(float r) {","定义名为 ring 的函数。r 是到圆环中心线的距离。"),
            ("    return 1 - smoothstep(0.08,0.28,r);","从距离 0.08 到 0.28，返回值从 1 平滑降到 0。\n调大 0.28，环的外缘会变厚。"),
            ("}","右花括号结束函数。上面的 return 把结果交回\n调用 ring 的地方，也就是第 7 行。"),
            ("float radius = slider(0.52,0.1,0.7,0.01);","声明半径滑块。当前值 0.52，范围 0.1 到 0.7，\n每次微调 0.01。"),
            ("float roughness = slider(1.5,0,3,0.05);","声明噪声强度滑块。调大它，翻滚的起伏更明显。"),
            ("float arc = length3(x,y,0) - radius;","在 x、y 平面求到圆心的距离，再减掉半径。\narc 为 0 的点正好围成一圈。"),
            ("float d = ring(length3(arc,z,0));","把平面内的偏差 arc 和前后距离 z 合起来算距离 r。\n调用 ring，得到光滑云环的密度 d。"),
            ("float n = d + roughness*(noise-0.5);","用翻滚噪声扰动 d，结果叫 n。noise 高于 0.5 时，\n增加 roughness 会让这里更浓。"),
            ("return d * smoothstep(0.1,0.6,n);","把 n 平滑映射到 0 至 1，再乘 d 限制轮廓。\n这一次 return 输出最终密度，值越小，云越淡。")),
        new("自写相函数  ·  双瓣 HG","用 mixWeight 调节两种方向权重的占比。先让散射积木读取 phase，再绕云观察。",
            1,4,
            ("float mixWeight = slider(0.2,0,1,0.01);","声明混合权重滑块。范围 0 到 1，每次微调 0.01。\n它决定第二瓣 back 占多少。"),
            ("float front = hg(mu, g);","hg 是内置的方向分布函数。mu 标记当前视角。\n把 g 调成正数，朝太阳看时这一项通常更亮。"),
            ("float back = hg(mu, -0.3);","再算一项，用固定的负数 −0.3 让它偏向另一边。\n背对太阳看时，back 的值较大。"),
            ("return lerp(front, back, mixWeight);","当 mixWeight 为 0.2，取 80% 的 front 和 20% 的 back。\n把结果传给散射块的 phase，1 表示均匀散射的强度。"),
            ("试试只看前一项","把 mixWeight 调到 0，就只看 front。将 g 从 0\n调到 0.8，朝太阳看，观察亮边的变化。"),
            ("试试只看后一项","把 mixWeight 调到 1，就只看 back。此时调 g 没有效果，\n因为第 3 行写的是固定值 −0.3。"),
            ("为什么改名后会报错","front 和 back 都是自己起的名字。若把第 2 行的 front\n改成 a，第 4 行引用它的地方也要改成 a。")),
        new("自写散射  ·  暗部补光","光到达此处前穿过的云越厚，tau 越大。示例只给被遮挡较多的位置补光，用 bounce 控制补光量。",
            2,4,
            ("float bounce = slider(0.45,0,1,0.01);","声明补光滑块。当前值 0.45，表示使用 45% 的间接光。"),
            ("float direct = phase * beer(tau);","phase 表示此方向能分到多少光，beer(tau) 是直射光\n剩余的比例。两者相乘，把结果起名为 direct。"),
            ("if (tau < 0.2) return direct;","如果 tau 小于 0.2，就只返回直射这一项。\n满足条件后立即结束，此时不会执行下一行。"),
            ("return direct + bounce * fill;","其余位置在直射基础上加一部分间接光 fill。\n返回的是此处光照贡献，实际像素还受遮挡和环境光影响。"),
            ("想让更多地方得到补光","把第 3 行的 0.2 改成 0。tau 不会小于 0，\n于是每个位置都会执行第 4 行。"),
            ("想比较补光强弱","把 bounce 依次调到 0 和 1。\n0 会去掉这项补光，1 会加上完整的 fill。"),
            ("代入数字算一次","假设 tau = 1、phase = 1、fill = 0.4，bounce 取 0.45。\n第 4 行会返回约 0.37 + 0.45 × 0.4 = 0.55。"))
    };

    static readonly ManualPage[] PresetNotes={
        new("塑形预设","「云体塑形」包含 3 种基础、5 种场景和 8 种生态云形。可在「参数」中拖动滑块，悬停查看用途。",
            0,"",
            ("蓬松积云","roughness 调翻滚噪声的强度。调高 edge 会让较淡的边缘消失。"),
            ("平坦云底","调高 baseY 会抬高云底。增大 fade 会让底部过渡变柔。roughness 调噪声强度。"),
            ("薄雾云带","增大 taper 会让云带更薄。mist 控制雾的浓淡。"),
            ("落日云海","lift 调云顶起伏，topY 调云顶整体高度。roughness 只在表层增强翻滚。"),
            ("晴空积云群","shear 调云顶倾斜，负值会反转方向。cellSize 调小云尺寸，roughness 调噪声强度。"),
            ("海上云街","调小 spacing 会让云带靠近。bend 调弯曲幅度，crestY 调云带高处的隆起。"),
            ("风暴砧云","spread 调砧顶宽度。drift 让上层左右偏移。pillar 调中央云柱的横向宽度。"),
            ("实验云团","erosion 调边缘侵蚀，设为 0 可看清九球原形。floorCut 调底部裁切，crown 调主球半径。")),
        new("相函数预设","五种光照方案都用 HG-Draine 近似水滴散射。也可以从积木库单独换入双瓣 HG，保留散射积木。",
            1,"float droplet = slider(10,5,50,1);\nfloat falloff = slider(0.45,0.05,1,0.01);\nreturn mieScale(mu,droplet,pow(falloff,order));",
            ("HG 相函数","预览下方的 g 控制方向偏好。调大到 0.8，朝太阳看云边的变化。"),
            ("双瓣 HG","backG 调第二瓣的方向。mixWeight 为 0 时只取第一瓣，为 1 时只取第二瓣。"),
            ("HG-Draine    droplet","用微米表示水滴直径。试着从 10 调到 30，观察云边亮区的范围。"),
            ("B、F    falloff","高阶项的方向性逐项乘以它。数值越小，高阶项的角分布越接近均匀。"),
            ("pow(falloff, order)","当 falloff 为 0.45 时，第 0 项为 1，后面三项约为 0.45、0.20、0.09。"),
            ("各向同性","所有方向权重都是 1。该块没有可调参数，云内部的遮挡仍会产生明暗。")),
        new("散射预设","B 和 F 都计算四项。下方示例用 B 的两条滑块调节高阶项。试着调低 octaveGain，观察云内暗部。",
            2,"float extinctionScale = slider(0.6,0.25,1,0.01);\nfloat octaveGain = slider(0.45,0.05,1,0.01);\nfloat e = pow(extinctionScale,order);\nfloat s = pow(octaveGain,order);\nreturn (s/e) * phase * beer(tau*e);",
            ("A、D    directGain","调节直接光强度，设为 0 会移除这项贡献。环境光仍会照亮云。"),
            ("B    extinctionScale","按项缩放向光的光学厚度。视线消光仍由渲染器按 0.6 的 order 次幂缩放。"),
            ("B、F    octaveGain","高阶项的散射强度逐项乘以它。调大时，越往后的项保留的光照越多。"),
            ("C    powderMix","控制粉末效果的混合比例。设为 0 时去掉粉末增益。"),
            ("D    bounce","给直接光补充间接光 fill。把 bounce 从 1 降到 0.25，补光减到四分之一。"),
            ("F    shadowMix","提高它会让阴影区更依赖三维间接光，减弱高阶近似的占比。"),
            ("F    sunCut","值越大，朝太阳看时三维间接光的权重越低，高阶近似的权重越高。"))
    };

    bool manualOpen;
    int manualIndex,manualTopic;
    float manualCopiedUntil;

    // The board always provides at least 1280 x 720 logical pixels. Keep the
    // dialog centred at other aspect ratios and use one geometry for hit tests.
    Rect ManualRect(float x,float y,float w,float h)=>
        new(x+(width-1280)*.5f,y+(height-720)*.5f,w,h);
    Rect ManualTab(int i)=>i<6?ManualRect(94,138+38*i,188,34):
        ManualRect(94,394+33*(i-6),188,31);
    Rect ManualClose=>ManualRect(1072,52,104,36);
    Rect ManualCopy=>ManualRect(1046,575,108,34);
    Rect ManualPrev=>ManualRect(970,640,100,34);
    Rect ManualNext=>ManualRect(1082,640,100,34);
    Rect ManualTopicTab(int i)=>ManualRect(654+i*131,52,126,36);
    static readonly string[] ManualTopics={"变量与返回值","自写逐行解读","预设变量"};
    bool HasTopics=>manualIndex>=1 && manualIndex<=3;
    ManualPage CurrentPage=>!HasTopics || manualTopic==0?ManualPages[manualIndex]:
        manualTopic==1?Walkthroughs[manualIndex-1]:PresetNotes[manualIndex-1];

    void OpenSliderManual()
    {
        OpenManual();
        manualIndex=11;
    }

    void OpenManual(int kind=-1)
    {
        manualOpen=true;
        manualIndex=kind>=0 && kind<=2?kind+1:0;
        manualTopic=0;
        if(HasTopics && selected!=null && selected.kind==kind)
        {
            if(selected.code==DIYExample(kind) || selected.title.StartsWith("自写"))
                manualTopic=1;
            else if(kind==0 && (System.Array.IndexOf(CloudShapePresets.Names,selected.title)>=0 ||
                (templates!=null && System.Array.Exists(templates,b=>b.kind==0 && b.title==selected.title))))
                manualTopic=2;
        }
        manualCopiedUntil=0;
        typed.Clear();
        gesture=Gesture.None;
        source=null;
    }
    void ManualInput(Mouse m,Keyboard k)
    {
        typed.Clear();
        bool click=m!=null && m.leftButton.wasPressedThisFrame;
        if((k!=null && (k.escapeKey.wasPressedThisFrame || k.f1Key.wasPressedThisFrame)) ||
           (click && (ManualClose.Contains(pointer) || !ManualRect(80,36,1120,648).Contains(pointer))))
        {
            manualOpen=false;
            return;
        }
        int page=manualIndex;
        float wheel=m==null?0:m.scroll.ReadValue().y;
        if(wheel<0 || (click && ManualNext.Contains(pointer)) ||
           (k!=null && (k.rightArrowKey.wasPressedThisFrame || k.pageDownKey.wasPressedThisFrame)))page++;
        if(wheel>0 || (click && ManualPrev.Contains(pointer)) ||
           (k!=null && (k.leftArrowKey.wasPressedThisFrame || k.pageUpKey.wasPressedThisFrame)))page--;
        if(click)
        {
            for(int i=0;i<ManualPages.Length;i++)if(ManualTab(i).Contains(pointer))page=i;
            if(HasTopics)
                for(int i=0;i<ManualTopics.Length;i++)
                    if(ManualTopicTab(i).Contains(pointer))
                    {
                        manualTopic=i;
                        manualCopiedUntil=0;
                    }
            var sample=CurrentPage.example;
            if(sample.Length!=0 && ManualCopy.Contains(pointer))
            {
                GUIUtility.systemCopyBuffer=sample;
                manualCopiedUntil=Time.unscaledTime+2;
            }
        }
        if(page!=manualIndex)
        {
            manualTopic=0;
            manualCopiedUntil=0;
        }
        manualIndex=(page+ManualPages.Length)%ManualPages.Length;
    }
    // These two views share a gutter with the code examples. Keep source
    // lines separate from the margin so copying never picks up line numbers.
    void DrawReading(ManualPage page)
    {
        const float top=159, bottom=555;
        float step=(bottom-top)/page.rows.Length;
        Box(ManualRect(324,top,396,page.lines*step),Ink);
        Box(ManualRect(356,top,1,page.lines*step),Card);
        for(int i=0;i<page.rows.Length;i++)
        {
            float y=top+i*step;
            var row=page.rows[i];
            bool hover=ManualRect(324,y,850,step).Contains(pointer);
            if(hover)Box(ManualRect(324,y,850,step),Card);
            if(i<page.lines)
            {
                Label(ManualRect(324,y,32,step),(i+1).ToString(),12,hover?Focus:Secondary,false,TextAnchor.MiddleCenter);
                GUI.Label(ManualRect(364,y,352,step),row.key,formula);
            }
            else Label(ManualRect(332,y,360,step),row.key,14,Text,true);
            if(hover)Box(ManualRect(324,y,2,step),Focus);
            Box(ManualRect(736,y,438,1),Color.Lerp(Panel,Border,.58f));
            Label(ManualRect(736,y,438,step),row.meaning,14,Text);
        }
        Box(ManualRect(324,bottom,850,1),Border);
        Label(ManualRect(325,573,700,36),"复制后可直接粘贴到「"+Kinds[page.kind]+"」的代码区。",14,Secondary);
    }
    void DrawReference(ManualPage page)
    {
        bool sample=page.example.Length!=0;
        bool functions=manualIndex>=6 && manualIndex!=11;
        float descriptionX=functions?580:538;
        float codeTop=sample?612-Mathf.Max(108,48+20*page.lines):628;
        float step=(codeTop-173)/page.rows.Length;
        var rule=Color.Lerp(Panel,Border,.54f);
        for(int i=0;i<page.rows.Length;i++)
        {
            float y=159+step*i;
            var row=page.rows[i];
            var area=ManualRect(324,y,850,step);
            if(area.Contains(pointer))Box(area,Card);
            Box(ManualRect(324,y,850,1),rule);
            // Keep variable names and descriptions aligned across the page.
            int split=HasTopics && manualTopic==0 ? row.key.IndexOf("    ",System.StringComparison.Ordinal):-1;
            if(split>0)
            {
                Label(ManualRect(329,y,96,step),row.key.Substring(0,split),14,Text,true);
                Label(ManualRect(428,y,106,step),row.key.Substring(split+4),14,Secondary);
            }
            else if(functions)
                GUI.Label(ManualRect(329,y,240,step),row.key,formula);
            else Label(ManualRect(329,y,205,step),row.key,14,Text,true);
            Label(ManualRect(descriptionX,y,1174-descriptionX,step),row.meaning,14,Text);
        }
        if(!sample)return;
        Box(ManualRect(324,codeTop,850,612-codeTop),Ink);
        Label(ManualRect(339,codeTop+6,650,24),Kinds[page.kind]+"示例",13,Secondary,true);
        float start=codeTop+Mathf.Max(34,(612-codeTop-20*page.lines+23)*.5f);
        for(int i=0;i<page.lines;i++)
        {
            float y=start+20*i;
            Label(ManualRect(332,y,24,20),(i+1).ToString(),12,Secondary,false,TextAnchor.MiddleCenter);
            GUI.Label(ManualRect(364,y,672,20),page.codeLines[i],formula);
        }
    }
    void DrawManual()
    {
        var page=CurrentPage;
        Box(new Rect(0,0,width,height),new Color(0,0,0,.60f));
        Rect frame=ManualRect(80,36,1120,648);
        Box(frame,Border);
        Box(Inset(frame,1),Panel);
        Box(ManualRect(81,37,216,593),Ink);
        Box(ManualRect(297,37,1,593),Border);
        Box(ManualRect(81,103,1118,1),Border);
        Box(ManualRect(81,630,1118,1),Border);

        // The chapter and its topics live on the same line, leaving more
        // room for paired source and explanation rows on a 720p screen.
        Label(ManualRect(108,49,174,42),"云境使用手册",17,Text,true);
        Label(ManualRect(324,48,318,44),page.title,19,Text,true);
        if(HasTopics)
        {
            for(int i=0;i<ManualTopics.Length;i++)
            {
                Rect tab=ManualTopicTab(i);
                bool active=manualTopic==i;
                if(tab.Contains(pointer))Box(tab,Card);
                if(active)Box(new Rect(tab.x+8,tab.yMax-1,tab.width-16,2),Focus);
                Label(tab,ManualTopics[i],14,active?Focus:tab.Contains(pointer)?Text:Secondary,active,TextAnchor.MiddleCenter);
            }
        }
        Button(ManualClose,"关闭  Esc",Text);
        Label(ManualRect(108,110,180,24),"编辑指南",12,Secondary);
        Label(ManualRect(108,366,180,24),"函数与参数",12,Secondary);
        for(int i=0;i<ManualPages.Length;i++)
        {
            Rect tab=ManualTab(i);
            bool active=i==manualIndex;
            if(active || tab.Contains(pointer))Box(tab,active?Tile:Card);
            if(active)Box(new Rect(tab.x,tab.y,2,tab.height),Focus);
            Label(new Rect(tab.x+14,tab.y,tab.width-24,tab.height),ManualPages[i].title,14,active?Focus:Text,active);
        }
        Label(ManualRect(325,112,850,37),page.summary,15,Secondary);
        if(HasTopics && manualTopic==1)DrawReading(page);
        else DrawReference(page);
        if(page.example.Length!=0)
        {
            bool copied=Time.unscaledTime<manualCopiedUntil;
            Button(ManualCopy,copied?"已复制":"复制示例",copied?Focus:Text);
        }
        Label(ManualRect(108,637,640,40),"滚轮或方向键翻页，F1 或 Esc 关闭",13,Secondary);
        Label(ManualRect(841,637,108,40),$"第 {manualIndex+1} / {ManualPages.Length} 页",13,Secondary,false,TextAnchor.MiddleRight);
        Button(ManualPrev,"上一页",Text);
        Button(ManualNext,"下一页",Text);
    }
}
