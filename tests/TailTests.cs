using System.Numerics;
using Forma;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

internal static class TailTests
{
    internal static string Name(int i) => i < 6 ? "n_sippo_" + (char)('a'+i) : "iv_tail_"+i;

    internal static void Attach(Sculptor editor,int count=5,bool side=false)
    {
        var rig = editor.Live.Where(p=>!TailChain.Named(p.Key)).ToDictionary();
        for (int i=0;i<count;++i)
        {
            var p = side ? new Vector3(.06f*i,1.08f,-.15f) : new Vector3(0,1,-.15f-.1f*i);
            rig[Name(i)] = new(Name(i),p,p,Quaternion.Identity){ Parent=i==0 ? "j_kosi" : Name(i-1) };
        }
        editor.Live = rig;
        editor.ReadTail();
    }

    private static bool Close(float a,float b) => MathF.Abs(a-b)<.0001f;
    private static bool Close(Vector3 a,Vector3 b) => Vector3.Distance(a,b)<.0001f;
    private static TransformValue At(JObject data,int i) => TransformValue.Read(data[Name(i)]);
    private static Vector3 Child(JObject data,int i) => (bool?)data[Name(i)]?["PropagateScale"]==true ?
        (bool?)data[Name(i)]?["ChildScaleIndependent"]==true ? TransformValue.Vec(data[Name(i)]!["ChildScaling"],1) : At(data,i).Size : Vector3.One;

    // CPU simulation of the uniform child scale and propagated model rotation
    // supported by Customize+. Includes the weighted segment beyond the last pivot.
    private static (Vector3 End, Vector3[] Widths, float Length) Forward(JObject output,int n)
    {
        var rotation = Quaternion.Identity;
        var origin = Vector3.Zero;
        var inherited = Vector3.One;
        var sizes = new Vector3[n];
        float length=0;
        for(int i=0;i<n;++i)
        {
            var v = At(output,i);
            sizes[i] = inherited * v.Size;
            var here = rotation * SculptMath.ToQuaternion(v.Turn);
            if ((bool?)output[Name(i)]?["PropagateRotation"]==true) rotation=here;
            inherited *= Child(output,i);
            float step = .1f*(i==n-1 ? sizes[i].Z : inherited.Z);
            length += step;
            origin += Vector3.Transform(-Vector3.UnitZ*step,i==n-1 ? here : rotation);
        }
        return (origin,sizes,length);
    }

    internal static void Run(Action<string,bool> check,string root)
    {
        var host = new TestEnvironment(Path.Combine(root,"tail"));
        using var e = new Sculptor(new Configuration(),host);
        if (!e.Start()) throw new InvalidOperationException(e.Note);
        check("tail: a lone root cannot enable extended commands",e.Tail==null && e.AssistantLimits(Name(0)).TurnDeg==15);
        Attach(e);
        var chain=e.Tail!;
        check("tail: read connected rest axes or one stable snapshot",chain.Joints.Length==5 && chain.Root==Name(0) && e.BasePinned(Name(0)));
        var rest = e.Live.ToDictionary(b=>b.Key,b=>(b.Value.Model,b.Value.ModelRotation));
        var verified = TailChain.Read(e.Live,rest)!;
        check("tail: reference pose available",verified.Reference);
        var faulty=e.Live.ToDictionary();
        faulty["skirt"]=new("skirt",default,default,Quaternion.Identity){Parent=Name(1)};
        check("tail: no propagation into clothing",TailChain.Read(faulty,rest)==null);
        faulty.Remove("skirt");
        faulty[Name(0)]=faulty[Name(0)] with {Parent=Name(4)};
        check("tail: cycles disabled",TailChain.Read(faulty,rest)==null);
        faulty=e.Live.ToDictionary();
        faulty[Name(2)]=faulty[Name(2)] with { Model=faulty[Name(1)].Model };
        check("tail: zero-length joint disabled",TailChain.Read(faulty,new Dictionary<string,(Vector3,Quaternion)>())==null);
        Attach(e,10);
        check("tail: follow mod extensions and nonstandard names",e.Tail?.Joints.Length==10 && e.Tail.Contains("iv_tail_9") &&
            AnatomyGroups.GroupOf("iv_tail_9")=="tail" && e.AssistantLimits("iv_tail_9").TurnDeg==90);
        var spitz=TailShape.Presets.Single(p=>p.Key=="double").Shape;
        check("tail: two coils require capacity",Close(e.Tail!.Solve(spitz,90).AppliedCurl,660) && chain.Solve(spitz,90).Limited);
        Attach(e);
        var mesh = Enumerable.Range(0,4).ToDictionary(Name,_=>.8f);
        e.ObserveTailMesh(mesh);
        foreach (var item in TailShape.Presets.Where(p => p.Key!="double"))
        {
            var plan = chain.Solve(item.Shape,90,e.TailMeshEnd);
            check("tail: four-joint preset " + item.Key, !plan.Limited && Close(plan.AppliedCurl,item.Shape.CurlDeg) &&
                Close(plan.AppliedTip,item.Shape.TipDeg));
        }
        var shiba = TailShape.Presets.Single(p => p.Key == "shiba").Shape;
        var shibaFit = chain.Solve(shiba,90,e.TailMeshEnd);
        check("tail: fit curl through the last weighted segment",e.TailMeshEnd==Name(3) && shibaFit.Steps.Length==4 &&
            Close(shibaFit.AppliedCurl,310) && Close(shibaFit.AppliedTip,18) && !shibaFit.Limited &&
            chain.Capacity(90,e.TailMeshEnd)==360 && shibaFit.Steps.All(s=>Math.Abs(s.Degrees)<=90));
        e.SetTail(shiba);
        var pose = e.Compose();
        var snapshot = LayerDocument.Parse(e.Document.Snapshot());
        e.ObserveTailMesh(null);
        check("tail: saved mesh fit remains stable before model loads",snapshot.Current.TailEnd==Name(3) &&
            JToken.DeepEquals(e.Compose(snapshot),pose) && At(pose,4).Turn==Vector3.Zero);
        e.ObserveTailMesh(new Dictionary<string,float>{{Name(1),.6f},{Name(4),.18f}});
        check("tail: unweighted parents still forward motion to a weighted tip",e.TailMeshEnd==null);
        e.ObserveTailMesh(null);
        e.ResetAll();
        var origin=e.Document.Snapshot();
        var original=e.Compose();
        e.BeginGesture("Tail");
        e.SetTail(new(){LengthPct=75});
        e.SetTail(new(){LengthPct=60});
        e.EndGesture();
        var shortTail=e.Compose();
        var sim=Forward(shortTail,5);
        check("tail: shortening preserves actual lateral scale along the chain",Close(sim.Length,.3f) &&
            sim.Widths.All(v=>Close(v,new Vector3(1,1,.6f))) && At(shortTail,0).Move==Vector3.Zero &&
            JToken.DeepEquals(shortTail["j_kosi"],original["j_kosi"]));
        e.Undo();
        check("tail: gesture undo clears all generated output",origin==e.Document.Snapshot() && JToken.DeepEquals(original,e.Compose()));
        e.Redo();
        check("tail: redo restores length",JToken.DeepEquals(e.Compose(),shortTail));
        e.SetTail(new(){LengthPct=60,ThicknessPct=110,FluffPct=20});
        sim=Forward(e.Compose(),5);
        check("tail: independent width and volume envelope",Close(sim.Length,.3f) &&
            sim.Widths[0].X>1.1f && Close(sim.Widths[2].X,1.32f) && sim.Widths[2].X>sim.Widths[4].X);
        e.Layer.Strength=.25f;
        e.SetTail(new(){LengthPct=60,CurlDeg=200});
        var quarter=e.Compose();
        sim=Forward(quarter,5);
        check("tail: fractional strengths work below flag threshold",Close(sim.Length,.5f*MathF.Pow(.6f,.25f)) &&
            sim.Widths.All(w=>Close(w.X,1)) && (bool?)quarter[Name(0)]!["PropagateRotation"]==true &&
            Close(At(quarter,0).Turn.Y,10));
        e.Layer.Strength=1;
        e.SetTail(new(){CurlDeg=360});
        var ring=e.Compose();
        sim=Forward(ring,5);
        check("tail: equal straight reference segments can close a simulated loop",sim.End.Length()<.0001f && Close(sim.Length,.5f) &&
            Enumerable.Range(0,5).All(i=>Close(At(ring,i).Turn.Y,72)));
        e.SetTail(new(){CurlDeg=145,DirectionDeg=90});
        check("tail: sideways curl changes the bend plane",Math.Abs(Forward(e.Compose(),5).End.X)>.1f);
        e.SetTail(new(){CurlDeg=110,StartPct=60,RadiusPct=80,TipDeg=12});
        var tip=e.Compose();
        check("tail: later start keeps early joints straight",At(tip,0)==TransformValue.Identity &&
            Close(At(tip,2).Turn,Vector3.Zero) && At(tip,4).Turn.Y>At(tip,3).Turn.Y && Close(Forward(tip,5).Length,.46f));
        e.SetTail(new(){Spline=new(.2f,.45f,.68f,-.32f,1,0)});
        var spline=e.Compose();
        check("tail: Bezier tangent deltas bend in both directions",At(spline,0).Turn.Y>1 && At(spline,2).Turn.Y<0);
        var saved=e.Save("Bend");
        var imported=e.ImportCode(e.ExportCode("Curve"));
        check("tail: shape and share code restore editable controls",saved!=null && imported!=null &&
            e.DocumentOf(imported).Current.Tail==e.Layer.Tail && JToken.DeepEquals(e.Compose(e.DocumentOf(imported)),spline));
        var cp=ShapeCodec.ParseObject(ShapeCodec.Read(ShapeCodec.Template("Ring",ring)).Output);
        check("tail: template carries parent rotations",Forward(cp,5).End.Length()<.0001f);
        check("tail: template reimport uses extended limits",Forward(e.Compose(e.DocumentOf(new()
            {Name="Ring",Output=cp.ToString(Formatting.None)})),5).End.Length()<.0001f);
        e.SetTail(new(){LengthPct=55,ThicknessPct=132,FluffPct=20,CurlDeg=320});
        check("tail: inverse width compensation is not reported as an excessive user edit",
            !e.AnalyzeShape().NearLimits.Any(TailChain.Named));
        var target = Forward(e.Compose(),5);
        var feature = e.SaveFeature("Small coil","tail");
        var flat = e.ImportCode(ShapeCodec.Template("Baked",e.Compose()));
        e.ResetAll();
        bool MatchShape(JObject actual)
        {
            var result = Forward(actual,5);
            return Close(target.Length,result.Length) && Close(target.End,result.End) &&
                Enumerable.Range(0,5).All(i => Close(target.Widths[i],result.Widths[i]));
        }
        check("tail: uncompensate width before template reimport",flat!=null && MatchShape(e.Compose(e.DocumentOf(flat))));
        check("tail: saved feature preview matches and leaves document alone", feature!=null &&
            MatchShape(e.ComparisonOutput(feature)) && !e.HasChanges);
        check("tail: saved feature restores full bends and preserves width",feature!=null && e.MixFeature(feature,"tail",1) &&
            MatchShape(e.Compose()) && MatchShape(e.Compose(LayerDocument.Parse(e.Document.Snapshot()))));
        e.ResetAll();
        check("tail: partial feature blend independent of child flag threshold",feature!=null && e.MixFeature(feature,"tail",.25f) &&
            Close(Forward(e.Compose(),5).Length,.5f*MathF.Pow(.55f,.25f)) && Close(At(e.Compose(),1).Turn.Y,16) &&
            Close(Forward(e.Compose(),5).Widths[2].X,MathF.Pow(1.32f*1.2f,.25f)));
        e.ResetAll();
        e.Locked.Add(Name(4));
        check("tail: mask rejects propagated feature",feature != null && !e.MixFeature(feature,"tail",1) && !e.HasChanges);
        e.Locked.Clear();
        e.BeginBlend(feature);
        e.SetBlend(1);
        check("tail: blend tool reconstructs full saved width and bends",MatchShape(e.Compose()));
        e.EndBlend();
        e.ResetAll();
        e.SetTail(new(){Spline=new(.2f,.45f,.68f,-.32f,1,0)});
        e.Layer.Visible=false;
        check("tail: hidden layers do not forward transforms",JToken.DeepEquals(e.Compose(),original));
        e.Layer.Visible=true;
        e.Layer.Locked=true;
        check("tail: locked layer rejects shaping",!e.SetTail(new(){CurlDeg=123}));
        e.Layer.Locked=false;
        e.ResetAll();
        e.SetSlider("tail",-1);
        var classic=e.Compose();
        check("tail: legacy uniform size unchanged",Close(At(classic,2).Size,new Vector3(MathF.Exp(-.22f))) &&
            Child(classic,0)==Vector3.One && classic[Name(0)]!["PropagateRotation"]==null);
        e.ResetAll();
        e.Set(Name(0),new(.01f,0,0),default,Vector3.One);
        check("tail: attachment lock blocks manual translation",e.Get(Name(0)).Move==Vector3.Zero);
        e.Document.TailBaseLocked=false;
        e.Set(Name(0),new(.01f,0,0),default,Vector3.One);
        e.Document.TailBaseLocked=true;
        e.Document.TailTurnLimit=60;
        e.Set(Name(0),new(.025f,0,0),new(85,0,0),Vector3.One);
        var pinned=At(e.Compose(),0);
        check("tail: existing offset stays fixed when turning",Close(Vector3.Transform(pinned.Move,SculptMath.ToQuaternion(pinned.Turn)),new(.01f,0,0)) &&
            Close(pinned.Turn.X,60));
        check("tail: document persists limit and turn intent",JToken.DeepEquals(e.Compose(),e.Compose(LayerDocument.Parse(e.Document.Snapshot()))));
        e.Document.TailBaseLocked=false;
        check("tail: enabling movement does not shift attachment",At(e.Compose(),0)==pinned &&
            !LayerDocument.Parse(e.Document.Snapshot()).TailBaseLocked);
        e.ResetAll();
        e.Locked.Add(Name(3));
        e.BendTail(Name(2),new(0,.01f,0),new(),Quaternion.Identity);
        check("tail: child mask blocks inherited and whole changes",!e.SetTail(new(){LengthPct=90}) && !e.HasChanges);
        e.Locked.Clear();
        e.BendTail(Name(2),new(0,.01f,0),new(),Quaternion.Identity);
        check("tail: point drag rotates parent and moves no pivot directly",e.Get(Name(1)).Turn.Y>1 &&
            e.Get(Name(2)).Move==Vector3.Zero && (bool?)e.Compose()[Name(1)]!["PropagateRotation"]==true);
        e.ResetAll();
        BrushEngine.Stroke(e,new(){Brush=BrushTool.Inflate},new Dictionary<string,float>{{Name(3),1}},default,.04f);
        check("tail: local brush inflates across segment only",e.Get(Name(3)).Size.X>1 && Close(e.Get(Name(3)).Size.Z,1) && e.Layer.Hand.Count==1);
        e.ResetAll();
        BrushEngine.Stroke(e,new(){Brush=BrushTool.Pull},new Dictionary<string,float>{{Name(2),1}},new(0,.015f,0),.04f);
        check("tail: pull brush bends selected neighborhood",e.Get(Name(1)).Turn.Y>1);
        e.ResetAll();
        e.ApplyNumbers(e.Live[Name(2)],new(default,new(0,85,0),Vector3.One),[],0,false);
        check("tail: precision extended range",Close(At(e.Compose(),2).Turn.Y,85));
        e.ResetAll();
        var invalid=LayerDocument.Parse(e.Document.Snapshot());
        invalid.Current.Tail=new(){CurlDeg=float.NaN};
        try { invalid.Validate(); check("tail: reject nonfinite pose",false); }
        catch(InvalidDataException){ check("tail: reject nonfinite pose",true); }
        CheckChat(check,e,host);
        ExistingProfile(check,root);
        LegacyAttachment(check,root);
    }

    private static void LegacyAttachment(Action<string,bool> check,string root)
    {
        static Vector3 Position(JObject data)
        {
            var value=At(data,0);
            return Vector3.Transform(value.Move,SculptMath.ToQuaternion(value.Turn));
        }
        var host=new TestEnvironment(Path.Combine(root,"tail-offset"));
        var basis=new JObject();
        new TransformValue(new(.003f,.001f,-.004f),new(2,3,-4),Vector3.One).Write(basis,Name(0));
        host.Ipc.Json=new JObject {["Bones"]=basis}.ToString(Formatting.None);
        using var e=new Sculptor(new Configuration(),host);
        if (!e.Start()) throw new InvalidOperationException(e.Note);
        Attach(e);
        var shiba=TailShape.Presets.Single(p=>p.Key=="shiba").Shape;
        var legacy=e.Layer;
        new TransformValue(new(0,.02f,-.02f),new(0,12,-12),Vector3.One).Write(legacy.Hand,Name(0));
        var old=e.Document.Snapshot();
        foreach (float strength in new[]{1,.4f})
        {
            var doc=LayerDocument.Parse(old);
            doc.Current.Strength=strength;
            var original=Position(e.Compose(doc));
            doc.Add(new(){Name="New curl",Tail=shiba});
            check("tail attachment: preserve prior layer rotation and offset "+strength,
                Vector3.Distance(original,Position(e.Compose(doc)))<.000001f);
            doc.Move(doc.Current.Id,-1);
            check("tail attachment: preserve prior frame after reordering "+strength,
                Vector3.Distance(original,Position(e.Compose(doc)))<.000001f);
            doc.Layers[1].Visible=false;
            check("tail attachment: hidden legacy layer contributes no offset "+strength,
                Vector3.Distance(Position(basis),Position(e.Compose(doc)))<.000001f);
            var same=LayerDocument.Parse(old);
            same.Current.Strength=strength;
            same.Current.Tail=shiba;
            check("tail attachment: preserve prior frame in same layer "+strength,
                Vector3.Distance(original,Position(e.Compose(same)))<.000001f);
        }
        var snapshot=e.Document.Snapshot();
        var plan=new JObject();
        var issue=e.ValidateAssistant(new("Shiba",new(),new(),Tail:new("shiba",BaseLocked:true)),plan);
        check("tail attachment: older offset plus Shiba passes locked candidate "+issue,
            issue==null && (float?)plan["tailFit"]?["distributedCurlDeg"]==310 && (float?)plan["plannedTailAttachmentShiftMm"]==0 &&
            e.Document.Snapshot()==snapshot &&
            host.Ipc.Sent.Count==0 && e.Document.TailBaseLocked);
        // A minimum legacy size and an X-aligned chain leave little room for
        // another length reduction. The unshortened preset should still bend.
        var rig=e.Live.ToDictionary();
        for(int i=0;i<5;++i)
        {
            var key=Name(i);
            rig[key]=rig[key] with { ModelRotation=Quaternion.CreateFromAxisAngle(Vector3.UnitY,MathF.PI/2) };
            new TransformValue(new(0,.02f,i==0?-.02f:.02f),new(i<2?0:15,12,-12),new(.8f,1.1f,1.1f)).Write(legacy.Hand,key);
        }
        e.Live=rig;
        e.ReadTail();
        legacy.Sliders["tail"]=-1;
        var shortTail=e.Compose();
        snapshot=e.Document.Snapshot();
        string? Check(TailRequest tail)=>e.ValidateAssistant(new("Curl",new(),new(),Tail:tail),new());
        var limited=Check(new("shiba",BaseLocked:true));
        check("tail attachment: multiple reductions still obey scale limits "+limited,
            limited?.Contains("scale[0]")==true && limited.Contains("tail.lengthPct") && e.Document.Snapshot()==snapshot);
        var compatible=new TailRequest("shiba",LengthPct:100,RadiusPct:100,StartPct:0,TipDeg:0,BaseLocked:true);
        issue=Check(compatible);
        check("tail attachment: keep existing length and bend a short tail "+issue,issue==null && e.Document.Snapshot()==snapshot);
        issue=e.ApplyAssistant(new("Curl",new(),new(),Tail:compatible));
        check("tail attachment: apply and undo keep old layer and physical origin "+issue,
            issue==null && Vector3.Distance(Position(shortTail),Position(e.Compose()))<.000001f);
        if(issue==null)e.Undo();
        check("tail attachment: original short tail restored",e.Document.Snapshot()==snapshot && JToken.DeepEquals(shortTail,e.Compose()));
    }

    private static void ExistingProfile(Action<string,bool> check,string root)
    {
        var host = new TestEnvironment(Path.Combine(root,"tail-existing"));
        var before = new JObject();
        var rootValue = new TransformValue(new(.015f,.002f,-.004f),new(10,-6,5),new(.84f));
        rootValue.Write(before,Name(0));
        before[Name(0)]!["PropagateScale"] = true;
        var data = new JObject {["Bones"]=before}.ToString(Formatting.None);
        host.Ipc.Json=data;
        using var e = new Sculptor(new Configuration(),host);
        if (!e.Start()) throw new InvalidOperationException(e.Note);
        Attach(e);
        e.ThickenTail(Name(0),.13f);
        var local = e.Compose();
        check("tail profile: radial brush isolates the original propagated scale",
            At(local,0).Size.X>.84f && Close(Child(local,0),rootValue.Size) &&
            Close(Forward(local,5).Widths[1],rootValue.Size) && (bool?)local[Name(0)]!["PropagateRotation"]!=true);
        e.ResetAll();
        e.SetTail(new(){LengthPct=70,ThicknessPct=108,CurlDeg=230});
        var combined = e.Compose();
        var actual = At(combined,0);
        check("tail profile: baseline rotation and position are preserved at the attachment",
            Close(Vector3.Transform(actual.Move,SculptMath.ToQuaternion(actual.Turn)),
                Vector3.Transform(rootValue.Move,SculptMath.ToQuaternion(rootValue.Turn))));
        check("tail profile: spacing multiplies the saved child scale",
            Close(Child(combined,0),rootValue.Size*.7f) && Close(Forward(combined,5).Widths[1].Y,1.08f*.84f));
        e.ResetAll();
        check("tail profile: start over restores the untouched profile",
            host.Ipc.Json==data && JToken.DeepEquals(ShapeCodec.Baseline(data),e.Compose()));
    }

    private static void CheckChat(Action<string,bool> check,Sculptor e,TestEnvironment host)
    {
        var chat=new ChatPreview(e);
        long now=Environment.TickCount64;
        void Settle()=>e.Update(now+=100);
        JObject Controls()=>JObject.Parse(chat.Process("""{"op":"controls"}"""));
        JObject Edit(string? edit)
        {
            var state=Controls();
            var arg=new JObject {["op"]=edit==null?"undo":"preview",["session"]=state["session"],["revision"]=state["revision"]};
            if(edit!=null) arg["edit"]=JObject.Parse(edit);
            return JObject.Parse(chat.Process(arg.ToString(Formatting.None)));
        }
        Settle();
        var status=Controls();
        var bones=(JArray)status["bones"]!;
        check("tail MCP: read limits and joint margins", (int?)status["tail"]!["maxCurlDeg"]==450 &&
            (int?)status["tail"]!["bones"]![0]!["moveMmPerAxis"]==0 &&
            bones.All(b=>status["boneLimits"]![(string)b["limits"]!]!=null));
        var start=e.Document.Snapshot();
        e.ObserveTailMesh(Enumerable.Range(0,4).ToDictionary(Name,_=>.8f));
        var four = Controls()["tail"]!;
        check("tail MCP: effective reach and measured influences", (int?)four["maxCurlDeg"]==360 &&
            (int?)four["shapingJoints"]==4 && (float?)four["bones"]![4]!["maxMeshWeight"]==0 &&
            (float?)four["bones"]![3]!["maxMeshWeight"]==.8f);
        check("tail MCP: exclude unweighted tip from curl capacity",
            (bool?)Edit("""{"title":"Too far","tail":{"curlDeg":380}}""")["ok"]==false && e.Document.Snapshot()==start);
        e.ObserveTailMesh(null);
        foreach(var bad in new[]{
            """{"tail":{"unlock":true}}""","""{"tail":{"preset":"double"}}""","""{"tail":{"curlDeg":300,"startPct":80}}""",
            """{"tail":{"lengthPct":10}}""","""{"tail":{"spline":[1,2,3]}}""","""{"tail":{}}""",
            """{"bones":[{"name":"j_te_l","turnDeg":[16,0,0]}]}""","""{"bones":[{"name":"n_sippo_a","moveMm":[1,0,0]}]}""",
            """{"bones":[{"name":"n_sippo_b","turnDeg":[91,0,0]}]}"""})
        {
            var request=JObject.Parse(bad);
            request["title"]="Guard";
            var result=Edit(request.ToString());
            check("tail MCP: invalid request has no side effects "+bad, (bool?)result["ok"]==false && start==e.Document.Snapshot());
        }
        var preview=Edit("""{"title":"Test curl","tail":{"preset":"shiba","lengthPct":68}}""");
        check("tail MCP: temporary layer", (bool?)preview["ok"]==true && e.Layer.Tail?.LengthPct==68 &&
            e.AssistantManaged(e.Layer));
        Settle();
        check("tail MCP: unweighted bend plan and active pose", (float?)Controls()["tail"]!["activeFit"]?["distributedCurlDeg"]==310 &&
            (float?)Controls()["tail"]!["activeLayer"]?["lengthPct"]==68);
        check("tail MCP: IPC profile carries actual pose",host.Ipc.Sent.Count>0 && (bool?)ShapeCodec.Baseline(host.Ipc.Sent[^1])[Name(0)]?["PropagateRotation"]==true);
        var id=e.Layer.Id.ToString("N");
        var revision=e.Document.Snapshot();
        var patch=Edit($$"""{"title":"Refine","layerId":"{{id}}","tail":{"thicknessPct":125} }""");
        check("tail MCP: patch preserves omitted controls",(bool?)patch["ok"]==true && e.Layer.Tail is {LengthPct:68,ThicknessPct:125,CurlDeg:310});
        Settle();
        check("tail MCP: undo restores approved layer",(bool?)Edit(null)["ok"]==true && revision==e.Document.Snapshot());
        Settle();
        e.ResetAll();
        Settle();
        var ninety=Edit("""{"title":"Turn","bones":[{"name":"n_sippo_c","turnDeg":[0,90,0]}]}""");
        check("tail MCP: ninety-degree request accepted on chain only",(bool?)ninety["ok"]==true && Close(At(e.Compose(),2).Turn.Y,90));
        Settle();
        check("tail MCP: remaining turn margin",(float?)Controls()["tail"]!["bones"]![2]!["remainingPositiveDeg"]![1]==0);
        e.ResetAll();
        e.Document.TailTurnLimit=60;
        Settle();
        check("tail MCP: respects configured sixty-degree maximum",(bool?)Edit("""{"title":"Turn","bones":[{"name":"n_sippo_c","turnDeg":[0,61,0]}]}""")["ok"]==false);
    }
}
