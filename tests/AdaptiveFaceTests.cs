using System.Numerics;
using Forma;
using Newtonsoft.Json.Linq;

internal static class AdaptiveFaceTests
{
    internal static void Run(Action<string,bool> check, string root)
    {
        var host = new TestEnvironment(Path.Combine(root,"adaptive"));
        using var e = new Sculptor(new Configuration(),host);
        if (!e.Start()) throw new InvalidOperationException(e.Note);
        var rig = e.Live.ToDictionary();
        var weights = new Dictionary<string,float>();
        void Add(string name, float x, float weight)
        {
            var p = new Vector3(x,1.58f,.1f);
            rig[name] = new(name,p,p,Quaternion.Identity);
            weights[name] = weight;
        }
        foreach (var side in new[] {"l","r"})
        {
            var x = side == "l" ? .02f : -.02f;
            Add("j_f_ulip_01_"+side,x,side == "l" ? .337f : .335f);
            Add("j_f_dlip_01_"+side,x,.345f);
            Add("j_f_mabup_01_"+side,x,.804f);
            Add("j_f_mabdn_01_"+side,x,.5f);
            weights["j_f_hoho_"+side] = .686f;
        }
        Add("j_f_dago",0,1);
        e.Live = rig;
        var values = new Dictionary<string,float>
        {
            ["eyehigh"]=.22f, ["lidup"]=.65f, ["upperlip"]=.56f, ["lowerlip"]=.48f,
            ["cheekhigh"]=.72f, ["cheekout"]=.25f, ["chinwide"]=.13f
        };
        foreach (var (key,value) in values) e.SetSlider(key,value);
        var original = e.Compose();
        var old = e.Document.Snapshot();
        e.FaceWeights = weights;
        check("adaptive: existing layer unchanged on mesh load", JToken.DeepEquals(original,e.Compose()) &&
            !old.Contains("FaceWeightsV1"));
        e.Locked.Add("j_f_mabdn_01_l");
        check("adaptive: protected secondary lid blocks upgrade", !e.AdaptCurrentFace());
        e.Locked.Clear();
        check("adaptive: explicit upgrade", e.AdaptCurrentFace());
        var result = e.Compose();
        TransformValue At(string name) => TransformValue.Read(result[name]);
        var upper = At("j_f_ulip_01_l");
        var lower = At("j_f_dlip_01_l");
        check("adaptive: combined volume and projection with opposite lip directions",
            upper.Move.Y > 0 && lower.Move.Y < 0 && upper.Move.Z > .0009f && lower.Move.Z > .00075f &&
            upper.Size.Y > 1.2f && lower.Size.Y > 1.15f && upper.Size == At("j_f_ulip_01_r").Size);
        check("adaptive: weighted eyelids replace unweighted pivots",
            At("j_f_mabup_01_l").Move.Y > .0015f && At("j_f_mabdn_01_l").Move.Y < 0 && result["j_f_eye_l"] == null);
        check("adaptive: cheek movement and chin width increase",
            At("j_f_hoho_l").Move.Y > .002f && At("j_f_hoho_l").Move.Z > .001f && At("j_f_dago").Size.X > 1.04f);
        var snapshot = e.Document.Snapshot();
        e.FaceWeights = null;
        check("adaptive: calibration survives serialization and mesh unload",
            JToken.DeepEquals(result,e.Compose(LayerDocument.Parse(snapshot))));
        e.Undo();
        check("adaptive: undo restores classic values", JToken.DeepEquals(original,e.Compose()));
        e.Redo();
        check("adaptive: redo restores exact calibration", JToken.DeepEquals(result,e.Compose()));
        e.ResetAll();
        e.FaceWeights = weights;
        e.Locked.Add("j_f_mabup_01_l");
        e.SetSlider("eyehigh",.5f);
        e.Locked.Clear();
        check("adaptive: preserved mask survives unlock", e.Compose()["j_f_mabup_01_l"] == null &&
            e.Compose()["j_f_mabup_01_r"] != null);
        e.ResetAll();
        check("adaptive: new assistant layer uses same transforms", e.ApplyAssistant(new("Test",values,[])) == null &&
            e.AssistantManaged(e.Layer) && JToken.DeepEquals(e.Compose(),result));
        e.ResetAll();
        e.FaceWeights = null;
        check("adaptive: no weights keeps classic response", e.ApplyAssistant(new("Test",values,[])) == null &&
            JToken.DeepEquals(e.Compose(),original));
        e.FaceWeights = weights;
        check("adaptive: explicit managed calibration", e.ApplyAssistant(new("Calibrate",new(),[],e.Layer.Id,AdaptFace:true)) == null &&
            e.AssistantManaged(e.Layer) && JToken.DeepEquals(e.Compose(),result));
        var invalid = LayerDocument.Parse(snapshot);
        invalid.Current.FaceWeightsV1!["j_f_dago"] = float.PositiveInfinity;
        bool rejected = false;
        try { invalid.Validate(); } catch (InvalidDataException) { rejected=true; }
        check("adaptive: reject invalid weights", rejected);
        e.ResetAll();
        e.SetSlider("waist", .3f);
        check("adaptive: body only layers do not store face data",e.Layer.FaceWeightsV1 == null);
        e.ResetAll();
        e.Symmetry = false;
        e.SetSlider("upperlip", -.65f, EditSide.Left);
        var left = e.EvaluateLayer(e.Layer);
        check("adaptive: negative left-only lip retracts without touching right",
            TransformValue.Read(left["j_f_ulip_01_l"]).Move.Z < 0 && left["j_f_ulip_01_r"] == null);
        e.ResetAll();
        e.Locked.Add("j_f_mabdn_01_r");
        check("adaptive: assistant cannot bypass mask via secondary target",
            e.ApplyAssistant(new("Masked",values,[])) != null && !e.HasChanges);
        e.Locked.Clear();
        e.SetSlider("upperlip",2);
        check("adaptive: high slider input respects natural scale limit",
            TransformValue.Read(e.Compose()["j_f_ulip_01_l"]).Size.Y <= ConstraintService.Range("j_f_ulip_01_l").Size);
        var model = AdaptiveFace.Snapshot(new Dictionary<string,float>
            { ["j_f_mabup_01_l"]=.001f, ["j_f_dago"]=float.NaN, ["j_kosi"]=1, ["j_f_hoho_l"]=.5f });
        check("adaptive: ignore tiny, invalid and unrelated influences", model is {Count:1} && model.ContainsKey("j_f_hoho_l"));
    }
}
