using System;
using System.Linq;
using System.IO;
using System.Diagnostics;
using Microsoft.ML.OnnxRuntime;

namespace RiichiDesk.SL {
public interface IPolicy : IDisposable {
    float[][] Run(Features features);
}
public sealed class OnnxPolicy : IPolicy {
    readonly InferenceSession session;
    static readonly string[] inputs={"X","G"}, outputs={"logits_discard","logits_action"};
    static bool Shape(NodeMetadata m,params int[] dims) {
        return m.IsTensor && m.ElementType==typeof(float) && m.Dimensions.Length==dims.Length+1
            && m.Dimensions[0]<0 && m.Dimensions.Skip(1).SequenceEqual(dims);
    }
    public OnnxPolicy(string path) {
        using(var options=new SessionOptions()) {
            options.IntraOpNumThreads=1;
            options.InterOpNumThreads=1;
            options.ExecutionMode=ExecutionMode.ORT_SEQUENTIAL;
            options.GraphOptimizationLevel=GraphOptimizationLevel.ORT_DISABLE_ALL;
            session=new InferenceSession(path,options);
        }
        try {
            var i=session.InputMetadata;var o=session.OutputMetadata;
            if(i.Count!=2 || o.Count!=2 || !Shape(i["X"],38,34) || !Shape(i["G"],25)
                || !Shape(o[outputs[0]],37) || !Shape(o[outputs[1]],7))
                throw new InvalidDataException("SL model signature mismatch");
            Run(new Features());
        }catch{session.Dispose();throw;}
    }
    public float[][] Run(Features f) {
        using(var x=OrtValue.CreateTensorValueFromMemory<float>(f.X,new long[]{1,38,34}))
        using(var g=OrtValue.CreateTensorValueFromMemory<float>(f.G,new long[]{1,25}))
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
