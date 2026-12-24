using System;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;

// Both camera requests run in a single Update, with AB and BA on alternate
// frames. The GPU recorder reports completed frames with several frames of
// latency, so we discard *returned* warmup pairs, not just submitted ones.
public sealed class CloudLabGpuTimer : IDisposable
{
    public const int Warmup = 12, Count = 60;
    public readonly double[] A = new double[Count], B = new double[Count];
    // Separate markers for a forced density + transport solve. Only valid
    // timings paired with the corresponding camera order are retained.
    public readonly double[] BuildA=new double[Count], BuildB=new double[Count];
    readonly bool[] measureBuild=new bool[2];
    public string BuildLabel
    {
        get
        {
            if(!Complete || (!measureBuild[0] && !measureBuild[1]))return null;
            string Ms(int side,double[] values)=>measureBuild[side]?Summary(values).median.ToString("F2"):"—";
            return $"光场重建   {Ms(0,BuildA)} / {Ms(1,BuildB)} ms";
        }
    }
    public readonly bool[] BFirst = new bool[Count];
    public int Collected => Mathf.Clamp(received-Warmup,0,Count);
    public int Warmed => Mathf.Min(received,Warmup);
    public bool Complete => Collected == Count;
    public bool Running { get; private set; }
    public string Failure { get; private set; }

    readonly CustomSampler[] markers = new CustomSampler[8];
    readonly Recorder[] recorders = new Recorder[8];
    CommandBuffer cmd;
    int sent, received, last = -1;
    bool hadGpu, hadProfiler;
    public void Start()
    {
        if (!SystemInfo.supportsGpuRecorder)
        {
            Failure = "设备不支持 GPU 计时";
            return;
        }
#if ENABLE_PROFILER
        hadProfiler = Profiler.enabled;
        hadGpu = Profiler.GetAreaEnabled(ProfilerArea.GPU);
        Running = true;
        Profiler.SetAreaEnabled(ProfilerArea.GPU,true);
        if (!hadProfiler) Profiler.enabled = true;
        cmd = new CommandBuffer();
        for(int i=0;i<8;i++)
        {
            markers[i] = CustomSampler.Create((i<4?"CloudLab.":"CloudLab.Build.")+(i%4<2 ? "AB." : "BA.")+(i%2==0 ? "A" : "B"),true);
            var rec = recorders[i] = markers[i].GetRecorder();
            if(!rec.isValid) { Fail("GPU 计时器不可用"); return; }
            rec.enabled = true;
        }
#else
        Failure = "请使用编辑器或 Development Build";
#endif
    }

    // Mark only the HDR camera request. Field binding, UI, reference,
    // display transform, ReadPixels and statistical analysis are outside.
    public void Begin(bool right)
    {
        cmd.Clear();
        cmd.BeginSample(markers[2*(sent%2)+(right ? 1 : 0)]);
        Graphics.ExecuteCommandBuffer(cmd);
    }
    public void End(bool right)
    {
        cmd.Clear();
        cmd.EndSample(markers[2*(sent%2)+(right ? 1 : 0)]);
        Graphics.ExecuteCommandBuffer(cmd);
    }

    public void Rebuild(bool right,CloudLightVolume field,Renderer clouds,Light sun)
    {
        int side=right ? 1 : 0;
        measureBuild[side]=true;
        var marker=markers[4+2*(sent%2)+side];
        cmd.Clear();
        cmd.BeginSample(marker);
        Graphics.ExecuteCommandBuffer(cmd);
        try { field.Bind(clouds,sun,benchmarkRebuild:true); }
        finally
        {
            cmd.Clear();
            cmd.EndSample(marker);
            Graphics.ExecuteCommandBuffer(cmd);
        }
    }

    void Collect()
    {
        // A recorder may repeat its last value while the GPU catches up.
        // Accept only a new order with exactly one block per side.
        bool ab = recorders[0].gpuSampleBlockCount==1 && recorders[1].gpuSampleBlockCount==1;
        bool ba = recorders[2].gpuSampleBlockCount==1 && recorders[3].gpuSampleBlockCount==1;
        if(ab==ba) return;
        int slot = ab ? 0 : 2;
        if(slot==last) return;
        long a = recorders[slot].gpuElapsedNanoseconds;
        long b = recorders[slot+1].gpuElapsedNanoseconds;
        if(a<=0 || b<=0) return;
        for(int i=0;i<2;i++)
        {
            if(!measureBuild[i])continue;
            var r=recorders[4+slot+i];
            if(r.gpuSampleBlockCount!=1 || r.gpuElapsedNanoseconds<=0)return;
            if(received>=Warmup)(i==0 ? BuildA : BuildB)[Collected]=r.gpuElapsedNanoseconds/1e6;
        }
        last = slot;
        if(received>=Warmup)
        {
            A[Collected] = a/1e6;
            B[Collected] = b/1e6;
            BFirst[Collected] = ba;
        }
        received++;
    }

    public void Tick(CloudLab lab) => Tick(right=>lab.RenderSide(right,right ? lab.RawB : lab.RawA,this));

    public void Tick(Action<bool> renderSide)
    {
        if(!Running) return;
        if(sent>0) Collect();
        if(Complete) { Dispose(); return; }
        if(sent>200 || (sent>50 && received==0)) { Fail("未取得足够的有效 GPU 样本"); return; }
        bool reverse = sent%2!=0;
        renderSide(reverse);
        renderSide(!reverse);
        sent++;
    }

    public static (double median,double p95) Summary(double[] samples)
    {
        var sorted = (double[])samples.Clone();
        Array.Sort(sorted);
        int n = sorted.Length;
        return ((sorted[(n-1)/2]+sorted[n/2])*.5,sorted[(int)Math.Ceiling(n*.95)-1]);
    }

    public void Fail(string reason)
    {
        Failure = reason;
        Dispose();
    }

    public void Dispose()
    {
        if(!Running) return;
        Running = false;
        foreach(var r in recorders)
            if(r!=null && r.isValid) r.enabled=false;
        cmd?.Release();
        if(!hadProfiler) Profiler.enabled=false;
        Profiler.SetAreaEnabled(ProfilerArea.GPU,hadGpu);
    }
}
