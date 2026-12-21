using Newtonsoft.Json;
using System.Text;

namespace Forma;

/// <summary>Portable editor profile. Deliberately excludes actor identifiers, saved
/// screenshots, gallery preferences, IPC grants, profile paths and preview state.</summary>
internal static class CharacterPackage
{
    internal const string Prefix="FORMA3:";
    private sealed record VersionData(int Revision,DateTime Utc,string Document,string Output);
    private sealed record Profile(int Format,string Name,string Category,string Tags,string[] Collections,VersionData[] Versions);

    internal static bool ValidCollections(List<string>? collections)
        => collections!=null && collections.Count<=32 && collections.All(x=>x is {Length:>0 and <=40} &&
           x==x.Trim() && !x.Any(ch=>char.IsControl(ch) || ch=='#')) &&
           collections.Distinct(StringComparer.OrdinalIgnoreCase).Count()==collections.Count;

    internal static string Write(SculptShape shape,bool history)
    {
        if(shape.Feature!=null)throw new InvalidDataException();
        var versions=new List<VersionData>{new(shape.Revision,shape.SavedUtc,shape.Document,shape.Output)};
        if(history)versions.AddRange(shape.Versions.Select(x=>new VersionData(x.Revision,x.Utc,x.Document,x.Output)));
        var portable=new Profile(1,shape.Name,shape.Category,shape.Tags,shape.Collections.ToArray(),versions.ToArray());
        var json=JsonConvert.SerializeObject(portable,ShapeCodec.Settings);
        if(Encoding.UTF8.GetByteCount(json)>ShapeCodec.MaxChars)throw new InvalidDataException();
        var code=Prefix+SculptMath.Pack(json);
        _=Read(code);
        return code;
    }

    internal static SculptShape Read(string code)
    {
        if(code.Length>2*ShapeCodec.MaxChars || !code.StartsWith(Prefix,StringComparison.Ordinal))throw new InvalidDataException();
        var json=ShapeCodec.ParseObject(SculptMath.Unpack(code[Prefix.Length..]));
        var profile=json.ToObject<Profile>(JsonSerializer.Create(ShapeCodec.Settings));
        if(profile is not {Format:1,Name.Length:>0 and <=96,Category.Length:<=128,Tags.Length:<=256,Versions.Length:>0 and <=21} ||
            profile.Collections == null || !ValidCollections(profile.Collections.ToList()) ||
            profile.Category.Concat(profile.Tags).Any(char.IsControl))throw new InvalidDataException();
        int previous=1_000_001;
        var valid=new List<SavedRevision>();
        foreach(var snapshot in profile.Versions)
        {
            if(snapshot is not {Revision:>0,Document:not null,Output:not null} || snapshot.Revision>=previous)
                throw new InvalidDataException();
            previous=snapshot.Revision;
            var bones=ShapeCodec.ParseObject(snapshot.Output);
            ShapeCodec.ValidateBones(bones);
            var document=snapshot.Document.Length==0?"":LayerDocument.Parse(snapshot.Document).Snapshot();
            if(document.Length==0 && bones.Count==0)throw new InvalidDataException();
            valid.Add(new(snapshot.Revision,snapshot.Utc.ToUniversalTime(),document,bones.ToString(Formatting.None),""));
        }
        var latest=valid[0];
        return new SculptShape
        {
            Name=ShapeCodec.CleanName(profile.Name), Category=profile.Category, Tags=profile.Tags,
            Collections=profile.Collections.ToList(), Revision=latest.Revision,SavedUtc=latest.Utc,
            Document=latest.Document,Output=latest.Output,Versions=valid.Skip(1).ToList()
        };
    }
}

public sealed partial class Sculptor
{
    internal bool InCollection(SculptShape shape,string label,bool include)
    {
        if(!StorageReady || !Library.Shapes.Contains(shape))return false;
        label=label.Trim();
        var original=shape.Collections;
        var next=original.Where(x=>!StringComparer.OrdinalIgnoreCase.Equals(x,label)).ToList();
        if(include)next.Add(label);
        if(!CharacterPackage.ValidCollections(next))return false;
        shape.Collections=next;
        if(TryStore(Store.Save))return true;
        shape.Collections=original;
        return false;
    }
}
