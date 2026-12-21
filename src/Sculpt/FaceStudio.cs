using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;

namespace Forma;

// A single atlas keeps the existing depth order and barycentric skin picking. The
// empty strip above the tiles includes a white texel for meshes without a material.
internal sealed record FaceAtlas(int Width,int Height,byte[] Rgba,int Count)
{
    internal Vector2 White => new(1.5f/Width,1.5f/Height);

    internal static FaceAtlas? Build(List<BenchMesh> meshes, StudioMaterials materials, Func<bool> stale)
    {
        var mapped=meshes.Where(m=>m.Uvs.Length==m.Rest.Length*2 && m.Rest.Length>0)
            .Select(m=>(m.Slot,m.MaterialIndex)).Distinct()
            .Where(k=>materials.Get(k.Slot,k.MaterialIndex)!=null).Take(16).ToArray();
        if(mapped.Length==0)return null;
        int side=(int)Math.Ceiling(Math.Sqrt(mapped.Length));
        int size=side switch {1=>1024,2=>768,3=>512,_=>384};
        int width=side*size, height=((mapped.Length+side-1)/side)*size+4;
        var atlas=new FaceAtlas(width,height,new byte[width*height*4],mapped.Length);
        atlas.Rgba.AsSpan(0,width*16).Fill(255);
        for(int i=0;i<mapped.Length;i++)
        {
            var key=mapped[i];
            var surface=materials.Get(key.Slot,key.MaterialIndex)!;
            int x0=i%side*size,y0=i/side*size+4;
            static byte Encode(float c)=>(byte)Math.Clamp(c*255+.5f,0,255);
            for(int y=0;y<size;y++)
            {
                if((y&15)==0 && stale())return null;
                for(int x=0;x<size;x++)
                {
                    var uv=new Vector2((x+.5f)/size,(y+.5f)/size);
                    if(!surface.Sample(uv,out var color,out float alpha))continue;
                    int at=((y+y0)*width+x+x0)*4;
                    atlas.Rgba[at]=Encode(color.X);
                    atlas.Rgba[at+1]=Encode(color.Y);
                    atlas.Rgba[at+2]=Encode(color.Z);
                    atlas.Rgba[at+3]=Encode(alpha);
                }
            }
            foreach(var m in meshes.Where(m=>m.Slot==key.Slot && m.MaterialIndex==key.MaterialIndex && m.Uvs.Length==m.Rest.Length*2))
            {
                m.AtlasUvs=new Vector2[m.Rest.Length];
                static float Tile(float t)=>t is >=0 and <=1?t:t-MathF.Floor(t);
                for(int v=0;v<m.Rest.Length;v++)
                    m.AtlasUvs[v]=new((x0+.5f+Tile(m.Uvs[2*v])*(size-1))/width,
                        (y0+.5f+Tile(m.Uvs[2*v+1])*(size-1))/height);
            }
        }
        return atlas;
    }

    internal bool Visible(Vector2 uv)
        => Rgba[(Math.Clamp((int)(uv.Y*Height),0,Height-1)*Width+Math.Clamp((int)(uv.X*Width),0,Width-1))*4+3]>=80;
}

internal enum StudioExpression { Current, Smile, Blink, Surprise, Pout }
internal static class ExpressionPreview
{
    // Move only a studio copy. Offsets are millimetres in the current head frame.
    internal static Dictionary<string,LiveBone> Apply(Dictionary<string,LiveBone> live,StudioExpression expression,float strength)
    {
        if(expression==StudioExpression.Current || !float.IsFinite(strength) || strength<=0 ||
            !live.TryGetValue("j_kao",out var head))return live;
        var copy=new Dictionary<string,LiveBone>(live,StringComparer.Ordinal);
        foreach(var (name,b) in live)
        {
            if(!name.StartsWith("j_f_",StringComparison.Ordinal))continue;
            bool upper=name.StartsWith("j_f_mabup") || name.StartsWith("j_f_umab");
            bool lower=name.StartsWith("j_f_mabdn") || name.StartsWith("j_f_dmab");
            bool lip=name.Contains("lip"), corner=name.StartsWith("j_f_lip") || name.Contains("slip");
            float side=name.EndsWith("_l")?1:name.EndsWith("_r")?-1:0;
            Vector3 delta=expression switch
            {
                StudioExpression.Smile when corner=>new(side*1.6f,3.8f,-.5f),
                StudioExpression.Smile when name.Contains("hoho")=>new(0,1.6f,1),
                StudioExpression.Smile when lower=>new(0,.8f,0),
                StudioExpression.Blink when upper=>new(0,-6.5f,0),
                StudioExpression.Blink when lower=>new(0,2.4f,0),
                StudioExpression.Surprise when upper || name.Contains("mayu")=>new(0,2.3f,0),
                StudioExpression.Surprise when name.Contains("dlip") || name.Contains("dmlip") || name.Contains("ago")=>new(0,-3.3f,0),
                StudioExpression.Pout when lip=>new(-side*1.2f,corner?-1.5f:0,2.5f),
                _=>default
            };
            if(delta!=default)copy[name]=b with {Model=b.Model+Vector3.Transform(delta*.001f*Math.Min(1,strength),head.ModelRotation)};
        }
        return copy;
    }
}

public sealed partial class SculptWindow
{
    private bool _faceTextures=true;
    private IDalamudTextureWrap? _faceTexture;
    private FaceAtlas? _uploadedFace;
    private StudioExpression _expression;
    private float _expressionStrength=.7f;
    private string _benchRegion="eyes";
    private void DropFaceAtlas()
    {
        _benchView.Atlas=null;
        _faceTexture?.Dispose();
        _faceTexture=null;
        _uploadedFace=null;
    }
    private void RefreshFaceAtlas(Workbench bench)
    {
        if(!ReferenceEquals(bench.Atlas,_uploadedFace))
        {
            DropFaceAtlas();
            if(bench.Atlas is { } pixels)
            {
                _uploadedFace=pixels;
                try { _faceTexture=_plugin.Textures.CreateFromRaw(RawImageSpecification.Rgba32(pixels.Width,pixels.Height),pixels.Rgba,"Forma.FaceAtlas"); }
                catch(Exception ex){_plugin.Log.Warning(ex,"Face studio will use clay.");}
            }
        }
        _benchView.Atlas=_faceTextures && _faceTexture!=null?_uploadedFace:null;
    }

    private void DrawFaceTools(Dictionary<string,LiveBone> bones,float s)
    {
        ImGui.Checkbox(Loc.T("Textures")+"##face",ref _faceTextures);
        ImGui.SameLine();
        if(ImGui.Button(Loc.T("Face controls")))ImGui.OpenPopup("##faceControls");
        if(_faceTextures && _bench is { Ready:true } && _faceTexture==null)
        {
            ImGui.SameLine();
            ImGui.TextColored(Theme.Faint,Loc.T("Clay"));
        }
        ImGui.SetNextWindowSizeConstraints(new(295*s,180*s),new(500*s,560*s));
        if(!ImGui.BeginPopup("##faceControls"))return;
        try
        {
            ImGui.TextColored(Theme.Accent,Loc.T("Test expression"));
            Wrapped(Theme.Muted,Loc.T("Studio only. This does not play an emote."));
            ImGui.SetNextItemWidth(154*s);
            if(ImGui.BeginCombo("##expression",Loc.Name(_expression)))
            {
                foreach(var option in Enum.GetValues<StudioExpression>())
                    if(ImGui.Selectable(Loc.Name(option),option==_expression))_expression=option;
                ImGui.EndCombo();
            }
            ImGui.SetNextItemWidth(154*s);
            ImGui.SliderFloat(Loc.T("Intensity"),ref _expressionStrength,0,1,"%.2f",ImGuiSliderFlags.AlwaysClamp);
            ImGui.Separator();
            if(ImGui.RadioButton(Loc.T("Eyes"),_benchRegion=="eyes"))_benchRegion="eyes";
            ImGui.SameLine();
            if(ImGui.RadioButton(Loc.T("Lips"),_benchRegion=="lips"))_benchRegion="lips";
            ImGui.SameLine();
            if(ImGui.RadioButton(Loc.T("Nose"),_benchRegion=="nose"))_benchRegion="nose";
            ImGui.BeginDisabled(!Sculptor.Editable);
            try { SliderRows(bones,Sculptor.Sliders.Where(x=>Sculptor.ZoneOf(x.Key)==_benchRegion && bones.Keys.Any(x.Has)),s); }
            finally { ImGui.EndDisabled(); }
        }
        finally { ImGui.EndPopup(); }
    }
}
