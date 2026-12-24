using System;
using System.Collections.Generic;
using System.Globalization;

// Scalar expressions for CloudWorld. Compile once, then sample many times to
// bake a LUT. The instruction set has no calls into user code or backward jumps.
public sealed class CloudFormula
{
    const int Inputs=6, MaxCode=4096, MaxOps=256, MaxNesting=48;
    enum Op
    {
        Constant, Input, Assign, Neg, Not, Bool, Add, Sub, Mul, Div, Mod, Pow,
        Lt, Gt, Le, Ge, Eq, Ne, And, Or, IfFalse, Jump,
        Abs, Sign, Sqrt, Exp, Exp2, Log, Log2, Sin, Cos, Tan, Asin, Acos, Atan,
        Floor, Ceil, Frac, Saturate, Min, Max, Step, Atan2, Clamp, Lerp, Smoothstep, HG, Mie, MieScale,
        Noise3, Fbm, Length3, SmoothMin, SmoothMax, Remap, Draine, DualHG, Beer, Powder
    }
    struct Instruction
    {
        public Op op;
        public int at, arg;
        public float number;
    }
    readonly string source;
    readonly Instruction[] program;
    readonly int locals,readMask;

    // A field is evaluated at the actual ray sample, not on the 24^3 grid.
    // The remainder of the block still goes through the ordinary expression
    // compiler. Reuse whichever of the two scalar LUT axes is free.
    public readonly struct Field
    {
        public readonly int kind;
        public readonly float a,b,c;
        public readonly bool second,direct,noise;
        internal Field(int kind,float a,float b,float c,bool second,bool direct,bool noise)
        {
            this.kind=kind;this.a=a;this.b=b;this.c=c;
            this.second=second;this.direct=direct;this.noise=noise;
        }
    }
    public readonly Field field;
    CloudFormula(string source,List<Instruction> code,int locals,int fieldOp,Field native)
    {
        this.source=source;
        this.locals=locals;
        program=code.ToArray();
        for(int i=0;i<program.Length;i++)
            if(i!=fieldOp && program[i].op==Op.Input && program[i].arg<Inputs)readMask|=1<<program[i].arg;
        if(fieldOp<0)return;
        if(Reads(0) && Reads(1))
            throw new FormatException("场景函数已占用一个输入，mask 和 noise 只能再选一个。");
        bool direct=fieldOp+3==program.Length && program[fieldOp+2].op==Op.Input
            && program[fieldOp+2].arg==program[fieldOp+1].arg;
        for(int i=0;direct && i<fieldOp;i++)
            if(program[i].op!=Op.Assign && program[i].op!=Op.Constant)direct=false;
        field=new(native.kind,native.a,native.b,native.c,Reads(0),direct,Reads(1));
        int axis=field.second?1:0;
        program[fieldOp].arg=axis;
        readMask|=1<<axis;
    }

    // Ignore unused function definitions and parameter slots.
    public bool Reads(int index)=>index>=0 && index<Inputs && (readMask&(1<<index))!=0;

    public static CloudFormula Compile(string code,params string[] inputs)=>Parse(code,inputs,null);

    // The editor uses exactly the same grammar as the renderer. A candidate
    // is a literal initializer, never text in a comment or a nested scope.
    public static List<CloudSlider> Sliders(string code,int kind)
    {
        string[] inputs=kind switch{
            0=>new[]{"mask","noise","h","x","y","z"},
            1=>new[]{"mu","g","order"},
            2=>new[]{"phase","tau","mu","fill","order","confidence"},
            _=>throw new FormatException("未知的积木类型。")};
        var sliders=new List<CloudSlider>();
        Parse(code,inputs,sliders);
        return sliders;
    }

    static CloudFormula Parse(string code,string[] inputs,List<CloudSlider> sliders)
    {
        if(string.IsNullOrWhiteSpace(code))throw new FormatException("请填写公式。");
        if(code.Length>MaxCode)throw new FormatException($"公式最多允许 {MaxCode} 个字符。");
        if(inputs==null || inputs.Length>Inputs)throw new FormatException($"公式最多支持 {Inputs} 个输入。");
        return new Parser(code,inputs,sliders).Build();
    }

    static string Location(string text,int at)
    {
        int line=1,column=1;
        for(int i=0;i<at;i++)
            if(text[i]=='\n'){line++;column=1;}else column++;
        return $"第 {line} 行第 {column} 列";
    }
    static bool Finite(float x)=>!float.IsNaN(x) && !float.IsInfinity(x);
    static float Sat(float x)=>Math.Max(0f,Math.Min(1f,x));
    static float Mix(float a,float b,float u)=>a+(b-a)*u;

    // Value noise is deterministic across bakes. Integer lattice coordinates
    // wrap in 32 bits, including for negative inputs. All math is thread-local.
    static float Hash(uint h)
    {
        unchecked
        {
            h^=h>>16;h*=0x7feb352du;
            h^=h>>15;h*=0x846ca68bu;
            h^=h>>16;
            return (h>>8)*(1f/16777215f);
        }
    }
    static uint Lattice(ref float x)
    {
        float cell=(float)Math.Floor(x);
        float t=x-cell;
        x=t*t*(3-2*t);
        return unchecked((uint)(long)cell);
    }
    static float Noise3(float x,float y,float z)
    {
        const uint dx=0x9e3779b1u,dy=0x85ebca77u,dz=0xc2b2ae3du;
        unchecked
        {
            uint i=Lattice(ref x)*dx+Lattice(ref y)*dy+Lattice(ref z)*dz+0x51ed270bu;
            float a=Mix(Hash(i),Hash(i+dx),x);
            float b=Mix(Hash(i+dy),Hash(i+dy+dx),x);
            float c=Mix(Hash(i+dz),Hash(i+dz+dx),x);
            float d=Mix(Hash(i+dz+dy),Hash(i+dz+dy+dx),x);
            return Mix(Mix(a,b,y),Mix(c,d,y),z);
        }
    }
    static float Noise(float x,float y,float z,bool layered)
    {
        // Reduce huge inputs before octave doubling can overflow.
        const float period=4294967296f;
        if(Math.Abs(x)>=period)x%=period;
        if(Math.Abs(y)>=period)y%=period;
        if(Math.Abs(z)>=period)z%=period;
        float value=Noise3(x,y,z);
        if(!layered)return value;
        for(int i=0;i<3;i++)
        {
            x=x*2+17.31f;y=y*2-9.73f;z=z*2+4.67f;
            value=value*2+Noise3(x,y,z);
        }
        return value/15;
    }

    // Relative to isotropic scattering, matching CloudScattering.hlsl.
    static float HG(float mu,float g)
    {
        float d=Math.Max(1e-8f,(1-g)*(1-g)+2*g*(1-mu));
        return (1-g)*(1+g)/(d*(float)Math.Sqrt(d));
    }
    static float Mie(float mu,float diameter,float scale=1)
    {
        double d=Math.Max(5f,Math.Min(50f,diameter));
        // Match CloudRelativeMie. Higher orders attenuate both lobes and
        // Draine's angular factor while keeping the original mixture weight.
        scale=Sat(scale);
        float g=(float)Math.Exp(-.0990567/(d-1.67154))*scale;
        float gd=(float)Math.Exp(-2.20679/(d+3.91029)-.428934)*scale;
        float alpha=(float)Math.Exp(3.62489-8.29288/(d+5.52825))*scale*scale;
        float w=(float)Math.Exp(-.599085/(d-.641583)-.665888);
        float draine=HG(mu,gd)*(1+alpha*mu*mu)/(1+alpha*(1+2*gd*gd)/3);
        return (1-w)*HG(mu,g)+w*draine;
    }

    public float Evaluate(float a=0,float b=0,float c=0,float d=0,float e=0,float f=0)
    {
        // Local slots precede the operand stack. Each instruction can push at
        // most one item. All scratch space belongs to this call, including on IL2CPP.
        Span<float> s=stackalloc float[Inputs+locals+program.Length];
        s[0]=a;s[1]=b;s[2]=c;s[3]=d;s[4]=e;s[5]=f;
        int top=Inputs+locals-1;
        for(int pc=0;pc<program.Length;pc++)
        {
            var ins=program[pc];
            switch(ins.op)
            {
                case Op.Constant:s[++top]=ins.number;continue;
                case Op.Input:s[++top]=s[ins.arg];break;
                case Op.Assign:s[ins.arg]=s[top--];continue;
                case Op.Jump:pc=ins.arg;continue;
                case Op.IfFalse:if(s[top--]==0)pc=ins.arg;continue;
                case Op.And:if(s[top]==0)pc=ins.arg;else top--;continue;
                case Op.Or:if(s[top]!=0){s[top]=1;pc=ins.arg;}else top--;continue;
                case Op.Bool:s[top]=s[top]!=0?1:0;break;
                case Op.Not:s[top]=s[top]==0?1:0;break;
                case Op.Neg:s[top]=-s[top];break;
                case Op.Abs:s[top]=Math.Abs(s[top]);break;
                case Op.Sign:s[top]=Math.Sign(s[top]);break;
                case Op.Sqrt:s[top]=(float)Math.Sqrt(s[top]);break;
                case Op.Exp:s[top]=(float)Math.Exp(s[top]);break;
                case Op.Exp2:s[top]=(float)Math.Pow(2,s[top]);break;
                case Op.Log:s[top]=(float)Math.Log(s[top]);break;
                case Op.Log2:s[top]=(float)Math.Log(s[top],2);break;
                case Op.Sin:s[top]=(float)Math.Sin(s[top]);break;
                case Op.Cos:s[top]=(float)Math.Cos(s[top]);break;
                case Op.Tan:s[top]=(float)Math.Tan(s[top]);break;
                case Op.Asin:s[top]=(float)Math.Asin(s[top]);break;
                case Op.Acos:s[top]=(float)Math.Acos(s[top]);break;
                case Op.Atan:s[top]=(float)Math.Atan(s[top]);break;
                case Op.Floor:s[top]=(float)Math.Floor(s[top]);break;
                case Op.Ceil:s[top]=(float)Math.Ceiling(s[top]);break;
                case Op.Frac:s[top]-=(float)Math.Floor(s[top]);break;
                case Op.Saturate:s[top]=Sat(s[top]);break;
                case Op.Beer:s[top]=(float)Math.Exp(-s[top]);break;
                case Op.Powder:s[top]=(float)(2*(1-Math.Exp(-2.0*s[top])));break;
                case Op.Remap:
                {
                    float dst1=s[top--],dst0=s[top--],src1=s[top--],src0=s[top--];
                    if(src0==src1)throw new ArithmeticException($"{Location(source,ins.at)}，remap 的输入边界不能相等。");
                    s[top]=Mix(dst0,dst1,(s[top]-src0)/(src1-src0));
                    break;
                }
                case Op.DualHG:
                {
                    float weight=s[top--],g2=s[top--],g1=s[top--],mu=s[top];
                    s[top]=Mix(HG(mu,g1),HG(mu,g2),weight);
                    break;
                }
                case Op.Noise3:
                case Op.Fbm:
                case Op.Length3:
                case Op.Draine:
                case Op.MieScale:
                case Op.SmoothMin:
                case Op.SmoothMax:
                case Op.Lerp:
                case Op.Clamp:
                case Op.Smoothstep:
                {
                    float z=s[top--],y=s[top--],x=s[top];
                    if(ins.op==Op.Noise3 || ins.op==Op.Fbm)s[top]=Noise(x,y,z,ins.op==Op.Fbm);
                    else if(ins.op==Op.Length3)s[top]=(float)Math.Sqrt((double)x*x+(double)y*y+(double)z*z);
                    else if(ins.op==Op.Draine)s[top]=HG(x,y)*(1+z*x*x)/(1+z*(1+2*y*y)/3);
                    else if(ins.op==Op.MieScale)s[top]=Mie(x,y,z);
                    else if(ins.op==Op.SmoothMin || ins.op==Op.SmoothMax)
                    {
                        float h=z>0?Math.Max(0,1-Math.Abs(x-y)/z):0;
                        float delta=.25f*z*h*h;
                        s[top]=ins.op==Op.SmoothMin?Math.Min(x,y)-delta:Math.Max(x,y)+delta;
                    }
                    else if(ins.op==Op.Lerp)s[top]=Mix(x,y,z);
                    else if(ins.op==Op.Clamp)s[top]=Math.Max(y,Math.Min(z,x));
                    else
                    {
                        if(y==x)throw new ArithmeticException($"{Location(source,ins.at)}，smoothstep 的两个边界不能相等。");
                        float t=Sat((z-x)/(y-x));
                        s[top]=t*t*(3-2*t);
                    }
                    break;
                }
                default:
                {
                    float y=s[top--],x=s[top];
                    s[top]=ins.op switch
                    {
                        Op.Add=>x+y, Op.Sub=>x-y, Op.Mul=>x*y, Op.Div=>x/y, Op.Mod=>x%y,
                        Op.Pow=>(float)Math.Pow(x,y), Op.Min=>Math.Min(x,y), Op.Max=>Math.Max(x,y),
                        Op.Lt=>x<y?1:0, Op.Gt=>x>y?1:0, Op.Le=>x<=y?1:0, Op.Ge=>x>=y?1:0,
                        Op.Eq=>x==y?1:0, Op.Ne=>x!=y?1:0, Op.Step=>y>=x?1:0,
                        Op.Atan2=>(float)Math.Atan2(x,y), Op.HG=>HG(x,y), Op.Mie=>Mie(x,y),
                        _=>throw new InvalidOperationException()
                    };
                    break;
                }
            }
            if(!Finite(s[top]))throw new ArithmeticException($"{Location(source,ins.at)}，结果不是有限数，请检查除数和函数取值范围。");
        }
        return s[top];
    }

    sealed class Parser
    {
        static readonly Dictionary<string,(Op op,int precedence)> binary=new()
        {
            ["||"]=(Op.Or,1), ["&&"]=(Op.And,2),
            ["=="]=(Op.Eq,3), ["!="]=(Op.Ne,3),
            ["<"]=(Op.Lt,4), [">"]=(Op.Gt,4), ["<="]=(Op.Le,4), [">="]=(Op.Ge,4),
            ["+"]=(Op.Add,5), ["-"]=(Op.Sub,5),
            ["*"]=(Op.Mul,6), ["/"]=(Op.Div,6), ["%"]=(Op.Mod,6), ["^"]=(Op.Pow,8)
        };
        static readonly Dictionary<string,(Op op,int count)> functions=new()
        {
            ["abs"]=(Op.Abs,1), ["sign"]=(Op.Sign,1), ["sqrt"]=(Op.Sqrt,1),
            ["exp"]=(Op.Exp,1), ["exp2"]=(Op.Exp2,1), ["log"]=(Op.Log,1), ["log2"]=(Op.Log2,1),
            ["sin"]=(Op.Sin,1), ["cos"]=(Op.Cos,1), ["tan"]=(Op.Tan,1),
            ["asin"]=(Op.Asin,1), ["acos"]=(Op.Acos,1), ["atan"]=(Op.Atan,1),
            ["floor"]=(Op.Floor,1), ["ceil"]=(Op.Ceil,1), ["frac"]=(Op.Frac,1),
            ["saturate"]=(Op.Saturate,1), ["min"]=(Op.Min,2), ["max"]=(Op.Max,2),
            ["pow"]=(Op.Pow,2), ["step"]=(Op.Step,2), ["atan2"]=(Op.Atan2,2),
            ["hg"]=(Op.HG,2), ["mie"]=(Op.Mie,2), ["mieScale"]=(Op.MieScale,3),
            ["clamp"]=(Op.Clamp,3), ["lerp"]=(Op.Lerp,3), ["smoothstep"]=(Op.Smoothstep,3),
            ["noise3"]=(Op.Noise3,3), ["fbm"]=(Op.Fbm,3), ["length3"]=(Op.Length3,3),
            ["smoothmin"]=(Op.SmoothMin,3), ["smoothmax"]=(Op.SmoothMax,3), ["remap"]=(Op.Remap,5),
            ["draine"]=(Op.Draine,3), ["dualhg"]=(Op.DualHG,4), ["beer"]=(Op.Beer,1), ["powder"]=(Op.Powder,1)
        };
        readonly string source;
        readonly List<CloudSlider> sliders;
        readonly List<(string text,int at)> tokens=new();
        readonly Dictionary<string,(int arity,int slots,List<Instruction> body)> helpers=new();
        readonly List<int> exits=new();
        Dictionary<string,int> names=new();
        List<Instruction> program=new();
        string currentHelper;
        readonly bool shape;
        readonly Dictionary<int,float> constants=new();
        int fieldOp=-1;
        Field native;
        int index,nesting,locals;
        string Text=>tokens[index].text;
        int At=>tokens[index].at;
        FormatException Error(int at,string message)=>new($"{Location(source,at)}，{message}");
        static bool NameStart(char ch)=>ch=='_' || char.IsLetter(ch);
        static bool Reserved(string name)=>name=="return" || name=="float" || name=="pi" || name=="PI" ||
            name=="if" || name=="else";

        public Parser(string source,string[] inputs,List<CloudSlider> sliders)
        {
            this.source=source;
            this.sliders=sliders;
            shape=inputs.Length==6 && inputs[0]=="mask" && inputs[1]=="noise";
            for(int i=0;i<inputs.Length;i++)
            {
                string name=inputs[i];
                if(string.IsNullOrEmpty(name) || !NameStart(name[0]) || Reserved(name) || names.ContainsKey(name))
                    throw new FormatException($"输入名无效或重复，{name}。");
                foreach(char ch in name)if(!NameStart(ch) && !char.IsDigit(ch))
                    throw new FormatException($"输入名无效，{name}。");
                names.Add(name,i);
            }
            Tokenize();
        }
        void Tokenize()
        {
            for(int i=0;i<source.Length;)
            {
                int at=i;
                char c=source[i++];
                char next=i<source.Length?source[i]:'\0';
                if(char.IsWhiteSpace(c))continue;
                if(c=='/' && next=='/')
                {
                    while(i<source.Length && source[i]!='\n')i++;
                    continue;
                }
                if(c=='/' && next=='*')
                {
                    int end=source.IndexOf("*/",i+1,StringComparison.Ordinal);
                    if(end<0)throw Error(at,"注释缺少 */。");
                    i=end+2;
                    continue;
                }
                if(NameStart(c))
                {
                    while(i<source.Length && (NameStart(source[i]) || char.IsDigit(source[i])))i++;
                }
                else if(char.IsDigit(c) || c=='.')
                {
                    while(i<source.Length && char.IsDigit(source[i]))i++;
                    if(c!='.' && i<source.Length && source[i]=='.')
                    {
                        i++;
                        while(i<source.Length && char.IsDigit(source[i]))i++;
                    }
                    if(i<source.Length && (source[i]=='e' || source[i]=='E'))
                    {
                        i++;
                        if(i<source.Length && (source[i]=='+' || source[i]=='-'))i++;
                        while(i<source.Length && char.IsDigit(source[i]))i++;
                    }
                    if(i<source.Length && (source[i]=='f' || source[i]=='F'))i++;
                }
                else if((next=='=' && "<>!=+-*/%".IndexOf(c)>=0) || ((c=='&' || c=='|') && next==c))i++;
                tokens.Add((source.Substring(at,i-at),at));
            }
            tokens.Add(("",source.Length));
        }
        bool Eat(string s)
        {
            if(Text!=s)return false;
            index++;
            return true;
        }
        void Require(string s)
        {
            if(!Eat(s))throw Error(At,$"缺少 {s}。");
        }
        int Emit(Op op,int at,int arg=0,float number=0)
        {
            if(program.Count>=MaxOps)throw Error(at,"公式运算过多，请缩短。");
            program.Add(new Instruction{op=op,at=at,arg=arg,number=number});
            return program.Count-1;
        }
        // Jump to the next instruction emitted after this patch. The loop
        // increments pc once more after executing the jump.
        void Patch(int slot)
        {
            var ins=program[slot];
            ins.arg=program.Count-1;
            program[slot]=ins;
        }
        public CloudFormula Build()
        {
            while(Text=="float" && index+2<tokens.Count && tokens[index+2].text=="(")Helper();
            Body(true);
            if(Text!="")throw Error(At,$"多余的 {Text}，请检查运算符和括号。");
            return new CloudFormula(source,program,locals,fieldOp,native);
        }
        string Identifier()
        {
            if(Text=="" || !NameStart(Text[0]) || Reserved(Text))throw Error(At,"请填写有效的名称。");
            return tokens[index++].text;
        }
        // Only previously completed functions are callable. Inlining their
        // bytecode keeps the same instruction limit and forward-only jumps.
        void Helper()
        {
            Require("float");
            int at=At;
            string name=Identifier();
            if(functions.ContainsKey(name) || helpers.ContainsKey(name))
                throw Error(at,$"函数 {name} 已存在。");
            var inputs=names;
            names=new(inputs);
            currentHelper=name;
            Require("(");
            if(!Eat(")"))
            {
                do
                {
                    if(locals>=Inputs)throw Error(At,$"自定义函数最多支持 {Inputs} 个参数。");
                    Require("float");
                    int pos=At;
                    string param=Identifier();
                    if(names.TryGetValue(param,out int id) && id>=Inputs)throw Error(pos,$"重复的参数 {param}。");
                    names[param]=Inputs+locals++;
                }while(Eat(","));
                Require(")");
            }
            int arity=locals;
            Require("{");
            Body(false);
            Require("}");
            helpers.Add(name,(arity,locals,program));
            names=inputs;
            program=new();
            locals=0;
            currentHelper=null;
        }
        void Inline(int at,int arity,int slots,List<Instruction> body)
        {
            // Consume arguments in reverse order. Each call gets private
            // slots, including slots for any helpers it calls in turn.
            for(int i=arity-1;i>=0;i--)Emit(Op.Assign,at,Inputs+locals+i);
            int start=program.Count;
            foreach(var ins in body)
            {
                int arg=ins.arg;
                switch(ins.op)
                {
                    case Op.Input:case Op.Assign:if(arg>=Inputs)arg+=locals;break;
                    case Op.Jump:case Op.IfFalse:case Op.And:case Op.Or:arg+=start;break;
                }
                Emit(ins.op,ins.at,arg,ins.number);
            }
            locals+=slots;
        }
        void Body(bool allowBare)
        {
            if(!Sequence(allowBare))throw Error(At,"每条执行路径都需要返回一个值。");
            foreach(int i in exits)Patch(i);
            exits.Clear();
        }
        bool Sequence(bool allowBare)
        {
            bool ended=false;
            while(Text!="" && Text!="}")
            {
                if(ended)throw Error(At,"返回值之后存在无法执行的语句。");
                ended=Statement(allowBare);
            }
            return ended;
        }
        bool Branch()
        {
            if(++nesting>MaxNesting)throw Error(At,"分支嵌套太深。");
            // A declaration in one branch must never expose an uninitialized
            // stack slot to any code outside that branch.
            var outer=names;
            names=new(outer);
            bool ended;
            if(Eat("{")){ended=Sequence(false);Require("}");}
            else ended=Statement(false);
            names=outer;
            nesting--;
            return ended;
        }
        bool Statement(bool allowBare)
        {
            int at=At;
            if(Text=="{")return Branch();
            if(Eat("if"))
            {
                Require("(");
                Expression();
                Require(")");
                int otherwise=Emit(Op.IfFalse,at);
                bool yes=Branch();
                if(!Eat("else")){Patch(otherwise);return false;}
                int done=yes?-1:Emit(Op.Jump,at);
                Patch(otherwise);
                bool no=Branch();
                if(!yes)Patch(done);
                return yes && no;
            }
            if(Text=="float" || (Text!="" && NameStart(Text[0]) && Assignment(tokens[index+1].text)))
            {
                Assign();
                return false;
            }
            if(!Eat("return") && !allowBare)throw Error(at,"需要 return、if 或局部变量赋值。");
            Expression();
            if(!Eat(";") && Text!="" && Text!="}")throw Error(At,"返回值后缺少 ; 或表达式中缺少运算符。");
            if(nesting>0)exits.Add(Emit(Op.Jump,at));
            return true;
        }
        static bool Assignment(string op)=>op=="=" || op=="+=" || op=="-=" || op=="*=" || op=="/=" || op=="%=";
        void Assign()
        {
            bool declaration=Eat("float");
            int at=At;
            string name=Identifier();
            if(Text=="(")throw Error(at,"请在积木开头定义自定义函数。");
            bool exists=names.TryGetValue(name,out int slot);
            // An older formula may already use x, y or z as local names.
            // New inputs stay readable until the declaration is complete.
            if(declaration && exists && slot>=Inputs)throw Error(at,$"变量 {name} 已存在。");
            if(!declaration && (!exists || slot<Inputs))throw Error(at,$"只能修改已声明的局部变量 {name}。");
            string op=Text;
            int pos=At;
            if(!Assignment(op) || (declaration && op!="="))throw Error(pos,"缺少 =。");
            index++;
            if(op!="=")Emit(Op.Input,at,slot);
            // Keep old user-defined functions named slider callable. A slider
            // otherwise compiles to one constant, with no per-sample UI work.
            bool top=declaration && currentHelper==null && nesting==0 && !helpers.ContainsKey("slider");
            int start=program.Count;
            int fieldId=shape && declaration && nesting==0 && currentHelper==null && Text!="" &&
                !helpers.ContainsKey(Text) && tokens[index+1].text=="(" ? FieldId(Text) : 0;
            if(fieldId>0)ReadField(fieldId);
            else if(top && Text=="slider" && tokens[index+1].text=="(")Slider(name);
            else if(top && SimpleLiteral())
            {
                var initial=Literal();
                sliders?.Add(new CloudSlider(source,name,initial));
                Emit(Op.Constant,initial.start,number:initial.value);
            }
            else Expression();
            Require(";");
            if(declaration)names[name]=slot=Inputs+locals++;
            else if(op!="=")Emit(binary[op.Substring(0,1)].op,pos);
            if(shape && currentHelper==null)
            {
                if(declaration && nesting==0 && program.Count==start+1 && program[start].op==Op.Constant)
                    constants[slot]=program[start].number;
                else constants.Remove(slot);
            }
            Emit(Op.Assign,at,slot);
        }
        // Four low bits in the atlas flags. Keep in sync with PaintedInterior.
        static int FieldId(string name)=>name switch{
            "sceneDeck"=>1,"sceneFair"=>2,"sceneMarine"=>3,"sceneStorm"=>4,
            "sceneLab"=>5,"cloudDetail"=>6,"ecoCirrus"=>7,"ecoCumulus"=>8,
            "ecoBank"=>9,"ecoLens"=>10,"ecoPlume"=>11,"ecoRelief"=>12,_=>0};
        float FieldArgument()
        {
            if(Text=="-" || Text=="+" || Numeric(Text))return Literal().value;
            if(names.TryGetValue(Text,out int slot) && constants.TryGetValue(slot,out float value))
            {index++;return value;}
            throw Error(At,"场景函数的参数请填写数字或前面声明的常量、滑块。");
        }
        void ReadField(int id)
        {
            if(fieldOp>=0)throw Error(At,"每个塑形积木只调用一次场景函数。请重复使用它的返回值。");
            int at=At;
            index+=2;
            float a=FieldArgument();Require(",");
            float b=FieldArgument();Require(",");
            float c=FieldArgument();Require(")");
            if(Text!=";")throw Error(At,"先将场景函数赋给独立变量，再用该变量参与运算。");
            if(Math.Abs(a)>4096 || Math.Abs(b)>4096 || Math.Abs(c)>4096)
                throw Error(at,"场景参数绝对值不能超过 4096。");
            if(((id==3 || id==4) && a<.01f) || (id==4 && c<.01f))
                throw Error(at,"云带间距、砧顶宽度和云柱宽度至少为 0.01。");
            native=new(id,a,b,c,false,false,false);
            fieldOp=Emit(Op.Input,at);
        }
        static bool Numeric(string token)=>token.Length>0 && (char.IsDigit(token[0]) || token[0]=='.');
        bool SimpleLiteral()
        {
            int i=index+(Text=="-" || Text=="+"?1:0);
            return Numeric(tokens[i].text) && tokens[i+1].text==";";
        }
        float Number(string token,int pos)
        {
            if(!float.TryParse(token.TrimEnd('f','F'),NumberStyles.Float,CultureInfo.InvariantCulture,out float n)
               || !Finite(n))throw Error(pos,$"数值 {token} 无效或过大。");
            return n;
        }
        CloudSlider.Literal Literal()
        {
            int start=At;
            bool negative=Eat("-");
            if(!negative)Eat("+");
            if(!Numeric(Text))throw Error(At,"滑块参数必须直接填写数字。");
            float n=Number(Text,At);
            var literal=new CloudSlider.Literal(start,At,At+Text.Length,negative?-n:n);
            index++;
            return literal;
        }
        void Slider(string name)
        {
            int at=At;
            index+=2; // slider (
            var value=Literal();
            Require(",");
            var min=Literal();
            Require(",");
            var max=Literal();
            Require(",");
            var step=Literal();
            int end=At+1;
            Require(")");
            if(Text!=";")throw Error(At,"请在 slider(...) 后写分号，再用变量名参与计算。");
            try{CloudSlider.Validate(value.value,min.value,max.value,step.value);}
            catch(FormatException e){throw Error(at,e.Message);}
            sliders?.Add(new CloudSlider(source,name,value,at,end,min,max,step));
            Emit(Op.Constant,at,number:value.value);
        }
        void Expression(int minimum=0)
        {
            if(++nesting>MaxNesting)throw Error(At,"表达式嵌套太深。");
            int at=At;
            if(Eat("-")){Expression(7);Emit(Op.Neg,at);}
            else if(Eat("!")){Expression(7);Emit(Op.Not,at);}
            else if(Eat("+"))Expression(7);
            else if(Eat("(")){Expression();Require(")");}
            else Atom();
            while(binary.TryGetValue(Text,out var op) && op.precedence>=minimum)
            {
                at=At;
                index++;
                if(op.op==Op.And || op.op==Op.Or)
                {
                    int skip=Emit(op.op,at);
                    Expression(op.precedence+1);
                    Emit(Op.Bool,at);
                    Patch(skip);
                }
                else
                {
                    Expression(op.precedence+(op.op==Op.Pow?0:1));
                    Emit(op.op,at);
                }
            }
            if(minimum==0 && Eat("?"))
            {
                int otherwise=Emit(Op.IfFalse,At);
                Expression();
                Require(":");
                int done=Emit(Op.Jump,At);
                Patch(otherwise);
                Expression();
                Patch(done);
            }
            nesting--;
        }
        void Atom()
        {
            string name=Text;
            int at=At;
            if(name=="")throw Error(at,"缺少表达式。");
            index++;
            if(Eat("("))
            {
                if(shape && FieldId(name)>0 && !helpers.ContainsKey(name))
                    throw Error(at,$"请在塑形积木最外层单独声明 float cloud = {name}(...); 再使用 cloud。");
                if(name=="slider" && !helpers.ContainsKey(name))
                    throw Error(at,"请在积木的最外层写 float 参数名 = slider(当前值,最小值,最大值,步长);");
                bool builtIn=functions.TryGetValue(name,out var fn);
                if(name==currentHelper)throw Error(at,"自定义函数不支持递归调用。");
                if(!helpers.TryGetValue(name,out var helper) && !builtIn)
                    throw Error(at,$"未知函数 {name}，自定义函数必须先定义再调用。");
                int count=builtIn?fn.count:helper.arity;
                for(int i=0;i<count;i++)
                {
                    if((i>0 && !Eat(",")) || Text==")")throw Error(at,$"{name} 需要 {count} 个参数。");
                    Expression();
                }
                if(Text=="," || (count==0 && Text!=")"))throw Error(at,$"{name} 需要 {count} 个参数。");
                Require(")");
                if(builtIn)Emit(fn.op,at);
                else Inline(at,count,helper.slots,helper.body);
            }
            else if(name=="pi" || name=="PI")Emit(Op.Constant,at,number:(float)Math.PI);
            else if(names.TryGetValue(name,out int slot))Emit(Op.Input,at,slot);
            else if(Numeric(name))Emit(Op.Constant,at,number:Number(name,at));
            else throw Error(at,$"未知变量或符号 {name}。");
        }
    }
}

// Immutable offsets into one revision of a block. Editing the literal in the
// source keeps buttons, clipboard, previews, undo and save files in sync.
public sealed class CloudSlider
{
    public readonly string name;
    public readonly bool enabled;
    public readonly float value,min,max,step;
    public readonly int start,length;
    readonly string source;
    readonly Literal initial,lower,upper,increment;

    internal readonly struct Literal
    {
        public readonly int start,end;
        readonly int digits;
        public readonly float value;
        public Literal(int start,int digits,int end,float value)
        {
            this.start=start;this.digits=digits;this.end=end;this.value=value;
        }
        public string Replace(string text,float number)
        {
            if(number==value)return text;
            // A sign can be separated from a number by comments or spaces.
            string gap=digits>start?text.Substring(start+1,digits-start-1):"";
            string replacement=(number<0?"-":"")+gap+Format(Math.Abs(number));
            return text.Remove(start,end-start).Insert(start,replacement);
        }
    }
    internal CloudSlider(string source,string name,Literal initial)
    {
        this.source=source;this.name=name;this.initial=initial;
        start=initial.start;length=initial.end-start;value=initial.value;
        float extent=Math.Abs(value);
        float limit=extent<=1?1:Math.Min(float.MaxValue,extent*2);
        min=value<0?-limit:0;
        max=value<0 && extent>1?0:limit;
        step=extent<=1?.01f:limit/100;
    }
    internal CloudSlider(string source,string name,Literal initial,int start,int end,
        Literal lower,Literal upper,Literal increment):this(source,name,initial)
    {
        this.start=start;length=end-start;enabled=true;
        this.lower=lower;this.upper=upper;this.increment=increment;
        min=lower.value;max=upper.value;step=increment.value;
    }
    static string Format(float n)=>n.ToString("R",CultureInfo.InvariantCulture);
    internal static void Validate(float value,float min,float max,float step)
    {
        if(!float.IsFinite(value) || !float.IsFinite(min) || !float.IsFinite(max) || !float.IsFinite(step))
            throw new FormatException("滑块的值、范围和步长都必须是有限数。");
        if(min>=max || !float.IsFinite(max-min))
            throw new FormatException("滑块的最小值应小于最大值，范围不能过大。");
        if(value<min || value>max)throw new FormatException("当前值必须在滑块的最小值和最大值之间。");
        if(step>0 && step<=max-min)return;
        // In float, 0.7 - 0.1 is slightly less than 0.6. Check the displayed
        // decimal values before rejecting an exact full-range step.
        if(step>0)
        {
            static decimal Read(float n)=>decimal.Parse(Format(n),NumberStyles.Float,CultureInfo.InvariantCulture);
            try{if(Read(step)>0 && Read(step)<=Read(max)-Read(min))return;}
            catch(OverflowException){ /* Outside the decimal range. */ }
        }
        throw new FormatException("步长必须大于 0，且不能超过滑块范围。");
    }
    void Check(string code)
    {
        if(code!=source)throw new FormatException("代码已改变，请重新读取滑块。");
    }
    static string Checked(string result)
    {
        if(result.Length>4096)throw new FormatException("修改滑块后代码超过 4096 字符，请缩短。");
        return result;
    }
    float Snap(float target)
    {
        if(!float.IsFinite(target))throw new FormatException("滑块值必须为有限数。");
        if(target<=min)return min;
        if(target>=max)return max;
        // Always snap from the lower bound, not the previous thumb position.
        // Decimal arithmetic keeps ordinary values like -0.3 + 3 * 0.1 clean.
        double result;
        try
        {
            decimal origin=(decimal)min,tick=(decimal)step;
            decimal count=decimal.Round(((decimal)target-origin)/tick,0,MidpointRounding.AwayFromZero);
            result=(double)(origin+count*tick);
        }
        catch(ArithmeticException)
        {
            // Very large or tiny but finite floats can exceed decimal's range.
            double count=Math.Round(((double)target-min)/step,MidpointRounding.AwayFromZero);
            result=min+count*step;
        }
        if(max-target<Math.Abs(result-target))return max;
        return Math.Max(min,Math.Min(max,(float)result));
    }
    public string WithValue(string code,float newValue)
    {
        Check(code);
        return Checked(initial.Replace(code,Snap(newValue)));
    }
    public string Configure(string code,float min,float max,float step)
    {
        Check(code);
        Validate(value,min,max,step);
        if(enabled)
        {
            // Right to left so offsets of remaining arguments stay valid.
            code=increment.Replace(code,step);
            code=upper.Replace(code,max);
            return Checked(lower.Replace(code,min));
        }
        string literal=code.Substring(start,length);
        string rhs=$"slider({literal},{Format(min)},{Format(max)},{Format(step)})";
        return Checked(code.Remove(start,length).Insert(start,rhs));
    }
    public string Disable(string code)
    {
        Check(code);
        if(!enabled)return code;
        string literal=code.Substring(initial.start,initial.end-initial.start);
        return code.Remove(start,length).Insert(start,literal);
    }
}
