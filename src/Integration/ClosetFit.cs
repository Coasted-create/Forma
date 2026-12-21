using Newtonsoft.Json.Linq;

namespace Forma;

public sealed partial class Sculptor
{
    // Values are hundredths of an anatomical slider, never arbitrary bone names.
    // The overlay is composed last, without entering history, saved layers or C+ profiles.
    private static EditLayer? ReadOutfitFit(JToken? input)
    {
        if(input is not JObject {Count:>=1 and <=5} data)return null;
        var layer=new EditLayer{Name="Outfit fit"};
        foreach(var field in data.Properties())
        {
            if(field.Name is not ("chest" or "waist" or "hips" or "thighs" or "tail") ||
                field.Value.Type!=JTokenType.Integer || (long)field.Value is <-25 or >25)return null;
            if((int)field.Value!=0)layer.Sliders.Add(field.Name,(int)field.Value*.01f);
        }
        return layer.HasEdits?layer:null;
    }

    private JObject? OutfitOutput(SculptShape shape,EditLayer? fit)
    {
        var document=DocumentOf(shape);
        if(fit==null)return Compose(document);
        foreach(var key in fit.Sliders.Keys)
        {
            var control=Array.Find(Sliders,s=>s.Key==key);
            if(control==null || !Live.Keys.Any(control.Has))return null;
        }
        var changes=EvaluateLayer(fit);
        if(changes.Count==0 || changes.Properties().Any(p=>document.Masks.Contains(p.Name) || !Supported(p.Name) ||
            Active && Locked.Contains(p.Name)))return null;
        foreach(var locked in document.Layers.Where(l=>l.Locked))
            if(EvaluateLayer(locked).Properties().Any(p=>changes.ContainsKey(p.Name)))return null;
        var result=LayerComposer.Compose(_base,document.Layers.Append(fit),EvaluateLayer,Supported,Config.Natural);
        ShapeCodec.ValidateBones(result);
        return result;
    }

    private SculptShape SnapshotForFit()
    {
        // A preview without a linked shape starts from the editor, an already
        // worn preset, or the user's own Customize+ baseline, in that order.
        var doc=Active?Document:_wearing && !_suspendWear && WornShape() is { } worn
            ? DocumentOf(worn) : LayerDocument.Empty();
        return new SculptShape {Name=Loc.T("Temporary outfit fit"),Document=doc.Snapshot()};
    }
}
