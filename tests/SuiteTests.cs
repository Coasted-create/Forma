using Forma;
using Forma.Model;
using System.Numerics;

internal static partial class SuiteTests
{
    private static void Packages(Action<string,bool> check,string root)
    {
        using var e=new Sculptor(new Configuration(),new TestEnvironment(Path.Combine(root,"profiles")));
        e.Start();
        e.SetSlider("nosewide",.18f);
        var shape=e.Save("Daylight")!;
        var picture=$"shape-{Guid.NewGuid():N}.jpg";
        shape.Picture=picture;
        check("profiles: multiple collections without duplicates",e.InCollection(shape,"Modern",true) &&
            e.InCollection(shape,"Looks",true) && e.InCollection(shape,"modern",true) && shape.Collections.Count==2);
        e.SetSlider("hips",.23f);
        e.Save("Daylight",shape);
        string code=CharacterPackage.Write(shape,true);
        var json=SculptMath.Unpack(code[CharacterPackage.Prefix.Length..]);
        check("profiles: no filenames or shape IDs",!json.Contains(picture) && !json.Contains(shape.Id.ToString()));
        var before=e.Document.Snapshot();
        var copy=e.ImportCode(code);
        check("profiles: import creates an independent profile with its revision history",copy!=null &&
            copy.Id!=shape.Id && copy.Revision==2 && copy.Versions.Count==1 && copy.Collections.Count==2 &&
            copy.Versions[0].Picture=="" && copy.Output==shape.Output && e.Document.Snapshot()==before);
        var current=CharacterPackage.Read(CharacterPackage.Write(shape,false));
        check("profiles: current-only option",current.Versions.Count==0);
        int count=e.Library.Shapes.Count;
        var bad=CharacterPackage.Prefix+SculptMath.Pack(json.Replace("\"Revision\":1","\"Revision\":2"));
        check("profiles: reject reordered history without changing library",e.ImportCode(bad)==null && e.Library.Shapes.Count==count);
    }

    private static void Designs(Action<string,bool> check,string root)
    {
        using var e=new Sculptor(new Configuration(),new TestEnvironment(Path.Combine(root,"designs")));
        e.Start();
        var plan=DesignGenerator.Plan("cute with a narrower nose, fuller lips and wider hips","eyes");
        check("design: English directions override style and exclude eyes",plan["nosewide"]<0 && plan["lips"]>0 && plan["hips"]>0 &&
            plan.Keys.All(k=>Sculptor.ZoneOf(k)!="eyes"));
        var keep=DesignGenerator.Plan("cute with fuller cheeks but keep my eyes and lips, narrower nose","");
        check("design: protected sequence survives a style and following instructions",
            keep["nosewide"]<0 && keep["cheeks"]>0 && keep.Keys.All(k=>Sculptor.ZoneOf(k) is not ("eyes" or "lips")));
        check("design: avoid and face-only scope prevent indirect changes",
            DesignGenerator.Plan("cute, athletic face only, no changes to my nose","eyes and lips").Keys.All(k=>
                Sculptor.Sliders.First(s=>s.Key==k).Group!="Body" && Sculptor.ZoneOf(k) is not ("nose" or "eyes" or "lips")));
        var directions=DesignGenerator.Plan("make the nose slightly narrower and my upper lip a little fuller","");
        check("design: modifiers can follow a feature",directions["nosewide"]==-.14f && directions["upperlip"]==.14f);
        var deutsch=DesignGenerator.Plan("elegant, schmalere Nase und längere Beine","Lippen");
        check("design: German directions",deutsch["nosewide"]<0 && deutsch["leglength"]>0 && !deutsch.ContainsKey("lips"));
        var before=e.Document.Snapshot();
        check("design: unsupported words make no edits",e.CreateDesigns("zzyzz","",80)!=null && before==e.Document.Snapshot());
        e.Locked.Add("j_f_hana");
        var result=e.CreateDesigns("soft athletic, fuller lips","",65);
        var variants=e.Document.Layers.Where(x=>x.VariantGroup!=null).ToArray();
        check("design: three mutually exclusive, masked, local options "+result,result==null && variants.Length==3 &&
            variants.Count(x=>x.Visible)==1 && variants.All(x=>!x.Sliders.ContainsKey("nosewide") && !e.AssistantManaged(x)));
        var shapes=variants.Where(e.ChooseVariation).Select(_=>e.Compose().ToString()).Distinct().ToArray();
        check("design: three distinct complete previews",shapes.Length==3 && e.Layer.Sliders.ContainsKey("thighs"));
    }

    private static void Anatomy(Action<string,bool> check,string root)
    {
        var host=new TestEnvironment(Path.Combine(root,"anatomy"));
        using var e=new Sculptor(new Configuration(),host);
        e.Start();
        const string left="j_f_eye_l",right="j_f_eye_r";
        var bone=e.Live[left];
        e.Set(right,new(-.004f,0,0),default,new(1.21f));
        e.SculptMove(bone,new(.008f,0,0),true);
        check("symmetry: stop both eyes at the closer limit",Math.Abs(e.Get(left).Move.X-.0005f)<.00001f &&
            Math.Abs(e.Get(right).Move.X+.0045f)<.00001f);
        e.Locked.Add(right);
        check("symmetry: skip masked pairs",e.BalancePairs()==0);
        e.Locked.Clear();
        var before=e.Document.Snapshot();
        check("symmetry: balanced sizes and offsets",e.BalancePairs()==1 &&
            Math.Abs(e.Get(left).Size.X-1.1f)<.00001f && Math.Abs(e.Get(left).Move.X-.0025f)<.00001f &&
            Math.Abs(e.Get(right).Move.X+.0025f)<.00001f);
        e.Undo();
        check("symmetry: balancing is one undo",before==e.Document.Snapshot());
        var pose=new[]{"j_asi_a_l","ya_daitai_phys_l","iv_daitai_phys_l","j_asi_b_l","iv_daitai_phys_r"}
            .ToDictionary(n=>n,n=>new LiveBone(n,default,default,Quaternion.Identity));
        var weights=new Dictionary<string,float>();
        var main=pose["ya_daitai_phys_l"];
        MuscleChains.Join(main,pose,weights,new HashSet<string>(),.7f);
        check("muscles: falloff along same side",weights["iv_daitai_phys_l"]>weights["j_asi_b_l"] &&
            !weights.ContainsKey("iv_daitai_phys_r"));
        weights.Clear();
        MuscleChains.Join(main,pose,weights,new HashSet<string>{"iv_daitai_phys_l"},.7f);
        check("muscles: no extension across a masked link",!weights.ContainsKey("iv_daitai_phys_l") && !weights.ContainsKey("j_asi_b_l"));
    }

    private static void Profiles(Action<string,bool> check)
    {
        const int w=160,h=240;
        var pixels=new byte[w*h*4];
        Vector2[] Detect(bool body,bool side) => ProfileMarks.Detect(w,h,4*w,pixels,body,side,[],default);
        check("profile: no landmarks on a solid image",Detect(true,false).Length==0 && Detect(false,true).Length==0);
        void Row(int y,int a,int b)
        {
            for(int x=a;x<=b;x++)pixels.AsSpan((y*w+x)*4,4).Fill(210);
        }
        for(int y=15;y<224;y++)
        {
            int half=y switch {<45=>13,<70=>35,<100=>18,<128=>27,_=>12};
            if(y>=128) { Row(y,57,76);Row(y,84,103); }
            else Row(y,80-half,80+half);
        }
        var front=Detect(true,false);
        var side=Detect(true,true);
        check("profile: head to toe calibration and independent depth",front.Length==12 && side.Length==8 &&
            front[3].X-front[2].X==70 && front[5].X-front[4].X==36);
        Array.Clear(pixels);
        for(int y=30;y<=210;y++)Row(y,27,105+Math.Max(0,21-Math.Abs(y-130)*2));
        var face=Detect(false,true);
        check("profile: learned silhouette locates a nose",face.Length==8 && face[3].X==126 && face[3].Y==130);
        Array.Clear(pixels);
        for(int y=30;y<=210;y++)Row(y,54-Math.Max(0,21-Math.Abs(y-130)*2),132);
        var mirror=Detect(false,true);
        check("profile: flipped silhouette yields the same spans",ReferenceFit.Similarity(ReferenceFit.FaceSide,face,mirror).Score>.999f);
        foreach (bool body in new[]{true,false})
        {
            var a=ReferenceFit.Guides(body,false);var b=ReferenceFit.Guides(body,true);
            check("profile: disjoint guide keys and complete instructions "+body,
                !a.Skip(1).Select(g=>g.Key).Intersect(b.Select(g=>g.Key)).Any() &&
                Enumerable.Range(0,8).All(i=>SculptWindow.ProfilePrompt(body,i)!=Loc.T("Complete")));
        }
    }

    private static void Studios(Action<string,bool> check)
    {
        var live=new Dictionary<string,LiveBone>();
        void Add(string name, Vector3 v,string? parent=null) => live.Add(name,new(name,v,v,Quaternion.Identity){Parent=parent});
        Add("j_kao",Vector3.UnitY);
        foreach (var side in new[]{"_l","_r"})
        {
            float x=side=="_l"?.2f:-.2f;
            void Joint(string bone,float y,string? parent=null,float z=0)
                =>Add(bone+side,new(x,y,z),parent==null?null:parent+side);
            Joint("j_ude_a",.8f);Joint("j_ude_b",.5f,"j_ude_a");Joint("n_hte",.2f,"j_ude_b");
            Joint("j_asi_a",0);Joint("j_asi_b",-.45f,"j_asi_a");Joint("j_asi_c",-.85f,"j_asi_b");Joint("j_asi_d",-.95f,"j_asi_c",.1f);
            Joint("j_f_lip",1);Joint("j_f_mabup_01",1.1f);Joint("j_f_mabdn_01",1.09f);
        }
        var original=live.ToDictionary();
        foreach(var pose in new[]{ StudioPose.Crouch,StudioPose.Stride,StudioPose.Seated })
        {
            var posed=StudioRig.Pose(live,pose,out bool applied);
            check($"body: {pose} preserves limb lengths and foot direction",applied &&
                Math.Abs(Vector3.Distance(posed["j_asi_b_l"].Model,posed["j_asi_a_l"].Model)-.45f)<.00001f &&
                posed["j_asi_b_l"].Model.Z>.2f &&
                Vector3.Distance(posed["j_asi_d_r"].Model-posed["j_asi_c_r"].Model,new(0,-.1f,.1f))<.00001f);
        }
        var missing=live.Where(e=>e.Key!="j_asi_b_l").ToDictionary();
        check("body: missing knee discards entire pose",ReferenceEquals(missing,StudioRig.Pose(missing,StudioPose.Crouch,out var ok))&&!ok);
        foreach(var expression in Enum.GetValues<StudioExpression>().Skip(1))
        {
            var pose=ExpressionPreview.Apply(live,expression,1);
            check($"face: {expression} changes only the studio face",!pose.SequenceEqual(live) &&
                pose.All(p=>p.Key.StartsWith("j_f_")||p.Value==original[p.Key]) && original.SequenceEqual(live));
        }
        var scene=new StudioMaterials();
        var mesh=new BenchMesh{Slot=1,Rest=[Vector3.One,Vector3.Zero],Uvs=[.1f,.5f,.8f,.5f]};
        var image=new TexImage{Width=2,Height=1,Rgba=[240,30,40,255,90,120,20,0]};
        scene.Set(1,0,new(image,null,null,[],false,false,false));
        check("face: stale material work is cancellable",FaceAtlas.Build([mesh],scene,()=>true)==null);
        var atlas=FaceAtlas.Build([mesh],scene,()=>false)!;
        check("face: atlas alpha excludes invisible surfaces from picking",atlas.Visible(mesh.AtlasUvs[0]) &&
            !atlas.Visible(mesh.AtlasUvs[1]) && atlas.Visible(atlas.White));
        var hair=new StudioMaterial(null,null,new(){ Width=1, Height=1,Rgba=[127,127,255,127]},[],true,false,false);
        check("studio: hair retains partial transparency",hair.Sample(default,out _,out var opacity) && opacity is >.4f and <.6f);
    }

    internal static void Run(Action<string,bool> check,string root)
    {
        Studios(check);
        Profiles(check);
        Anatomy(check,root);
        Designs(check,root);
        Packages(check,root);
        var world=Provider.Player;
        LocalActor? Bind(ushort slot, nint address, string name, uint home)
            => world.BindPose(slot,address,"Example Player",42,name,home);
        var pose=Bind(201,512,"Example Player",42)!.Value;
        check("GPose: reserved self copy shares library only",pose.Key==world.Key && pose.InPose &&
            pose.IsLocal && pose!=world && pose.Address!=world.Address);
        check("GPose: cannot select another actor by target or stale identity",
            Bind(202,512,"Example Player",42)==null && Bind(201,256,"Example Player",42)==null &&
            Bind(201,512,"Other Player",42)==null && Bind(201,512,"Example Player",8)==null &&
            !new LocalActor(42,512,201).IsLocal);
        var host=new TestEnvironment(Path.Combine(root,"pose"));
        host.Ipc.Local=pose;
        using var e=new Sculptor(new Configuration {Frozen=true},host);
        long now=Environment.TickCount64;
        check("GPose: verified copy starts",e.Start());
        e.Checkpoint("Hips");
        e.SetSlider("hips",.2f);
        e.Update(now+=100);
        check("GPose: own copy accepts temporary preview and freeze",host.Ipc.Sent.Count==1 && host.Speed==0);
        host.Ipc.Local=world;
        e.Update(now+=100);
        check("GPose: exit stops writes, releases speed and preserves the draft",
            !e.Active && host.Speed==1 && host.Ipc.Temporary==null && e.Store.Draft!=null && host.Ipc.Sent.Count==1);
        check("GPose: explicit restore after exit",e.Start(true) && e.HasChanges);
        host.Ipc.Local=pose;
        e.Update(now+=100);
        check("GPose: entering while editing requires re-open",!e.Active && host.Ipc.Temporary==null);
    }
}
