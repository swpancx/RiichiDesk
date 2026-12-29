using System;
using System.Linq;
using System.IO;
using System.Diagnostics;
using Microsoft.ML.OnnxRuntime;

namespace RiichiDesk.SL {
public interface IPolicy : IDisposable {
    float[][] Run(Features features);
}
public interface ITemporalPolicy : IPolicy {
    bool UsesRiverOrder { get; }
    float[][] Run(V2.Features features);
}
public sealed class OnnxPolicy : ITemporalPolicy {
    readonly InferenceSession session;
    readonly int channels;
    public bool UsesRiverOrder { get { return channels==V2.Features.Channels; } }
    static readonly string[] inputs={"X","G"}, outputs={"logits_discard","logits_action"};
    static bool Shape(NodeMetadata m,params int[] dims) {
        return m.IsTensor && m.ElementType==typeof(float) && m.Dimensions.Length==dims.Length+1
            && m.Dimensions[0]<0 && m.Dimensions.Skip(1).SequenceEqual(dims);
    }
    public OnnxPolicy(string path) : this(path,Path.GetFileName(path)=="SL-v2-E4.onnx") {}
    public OnnxPolicy(string path, bool temporal) {
        channels=temporal ? V2.Features.Channels : Features.Channels;
        using(var options=new SessionOptions()) {
            options.IntraOpNumThreads=1;
            options.InterOpNumThreads=1;
            options.ExecutionMode=ExecutionMode.ORT_SEQUENTIAL;
            options.GraphOptimizationLevel=temporal ? GraphOptimizationLevel.ORT_ENABLE_EXTENDED
                                                     : GraphOptimizationLevel.ORT_DISABLE_ALL;
            session=new InferenceSession(path,options);
        }
        try {
            var i=session.InputMetadata;var o=session.OutputMetadata;
            if(i.Count!=2 || o.Count!=2 || !Shape(i["X"],channels,34) || !Shape(i["G"],25)
                || !Shape(o[outputs[0]],37) || !Shape(o[outputs[1]],7))
                throw new InvalidDataException("SL model signature mismatch");
            RunArrays(new float[channels*34],new float[25]);
        }catch{session.Dispose();throw;}
    }
    public float[][] Run(Features f) {return RunArrays(f.X,f.G);}
    public float[][] Run(V2.Features f) {return RunArrays(f.X,f.G);}
    float[][] RunArrays(float[] features,float[] globals) {
        if(features.Length!=channels*34||globals.Length!=25)
            throw new InvalidDataException("SL encoder and model dimensions disagree");
        using(var x=OrtValue.CreateTensorValueFromMemory<float>(features,new long[]{1,channels,34}))
        using(var g=OrtValue.CreateTensorValueFromMemory<float>(globals,new long[]{1,25}))
        using(var options=new RunOptions())
        using(var result=session.Run(options,inputs,new[]{x,g},outputs)) {
            var logits=result.Select(t=>t.GetTensorDataAsSpan<float>().ToArray()).ToArray();
            if(logits.Length!=2||logits[0].Length!=37||logits[1].Length!=7 ||
                logits.Any(a=>a.Any(v=>float.IsInfinity(v)||float.IsNaN(v))))
                throw new InvalidDataException("Bad SL logits");
            return logits;
        }
    }
    public void Dispose(){session.Dispose();}
}
}
