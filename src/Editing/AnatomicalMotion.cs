using System.Numerics;

namespace Forma;

internal static class MuscleChains
{
    // One hop between adjacent segments. No recursive spread through shoulders or hips.
    private static readonly string[][] Segments =
    [
        ["j_sako","n_hkata","j_ude_a","iv_nitoukin"],
        ["iv_nitoukin","j_ude_a","n_hhiji","j_ude_b"],
        ["j_ude_b","n_hhiji","n_hte"],
        ["iv_shiri","ya_shiri_phys","iv_daitai_phys","j_asi_a"],
        ["j_asi_a","ya_daitai_phys","iv_daitai_phys","j_asi_b"],
        ["j_asi_b","j_asi_c","j_asi_d"],
        ["j_mune","iv_c_mune","j_sako"]
    ];

    internal static void Join(LiveBone primary, IReadOnlyDictionary<string,LiveBone> pose,
        Dictionary<string,float> weights, IReadOnlySet<string> locked,float spread)
    {
        if (spread <= 0 || !float.IsFinite(spread) || locked.Contains(primary.Name) ||
            !(primary.Name.EndsWith("_l",StringComparison.Ordinal) || primary.Name.EndsWith("_r",StringComparison.Ordinal))) return;
        var stem=primary.Name[..^2];
        var suffix=primary.Name[^2..];
        foreach(var segment in Segments)
        {
            int from=Array.IndexOf(segment,stem);
            if(from<0)continue;
            for(int i=0;i<segment.Length;i++)
            {
                if(i==from)continue;
                string name=segment[i]+suffix;
                if(!pose.ContainsKey(name) || locked.Contains(name)) continue;
                // Do not jump a masked intermediate muscle.
                bool blocked=false;
                for(int j=Math.Min(i,from)+1;j<Math.Max(i,from);j++)
                    if(locked.Contains(segment[j]+suffix)){blocked=true;break;}
                if(blocked)continue;
                float w=spread*BrushEngine.Falloff(Math.Abs(i-from),segment.Length,0,1);
                if(w>.01f)weights[name]=Math.Max(weights.GetValueOrDefault(name),w);
            }
        }
    }

    // Intersect a requested displacement with the sphere allowed around a joint.
    // The limit applies only to new edits. An old out-of-range value can always move inward.
    internal static float Travel(Vector3 start,Vector3 delta,float radius)
    {
        float a=delta.LengthSquared();
        if(!(a>0) || !float.IsFinite(a) || !float.IsFinite(radius) || radius<=0)return 0;
        float limit=Math.Max(start.LengthSquared(),radius*radius);
        if((start+delta).LengthSquared()<=limit)return 1;
        float b=Vector3.Dot(start,delta);
        return Math.Clamp((MathF.Sqrt(Math.Max(0,b*b+a*(limit-start.LengthSquared())))-b)/a,0,1);
    }
}

public sealed partial class Sculptor
{
    internal void SculptMove(LiveBone bone,Vector3 delta,bool protect)
    {
        if(!CanChange(bone.Name))return;
        if(!protect || !Config.Natural){MoveModel(bone,delta);return;}
        float Bound(LiveBone b,Vector3 local)
        {
            var limit=ConstraintService.Range(b.Name).Move;
            float radius=AnatomyGroups.GroupOf(b.Name) switch
            {
                "eyes" or "lips"=>.0045f, "nose" or "brows"=>.005f,
                "hands" or "feet"=>.012f, "arms" or "legs"=>.021f, _=>limit
            };
            if(b.Parent!=null && _restPose.TryGetValue(b.Name,out var here) &&
                _restPose.TryGetValue(b.Parent,out var parent))
            {
                float length=Vector3.Distance(here.Position,parent.Position);
                if(length>.005f)radius=Math.Min(radius,Math.Max(.002f,length*.22f));
            }
            return MuscleChains.Travel(Get(b.Name).Move,local,radius);
        }
        float travel=Bound(bone,SeenToLocal(bone,delta));
        if(Mirrors(bone.Name) && SculptBones.MirrorOf(bone.Name) is { } twin &&
            CanChange(twin) && Live.TryGetValue(twin,out var other))
            travel=Math.Min(travel,Bound(other,SculptMath.TwinMove(delta,bone.ModelRotation,Stand(bone),Stand(other))));
        if(travel>0)MoveModel(bone,delta*travel);
    }

    // Geometric mean of scales, shortest arc for rotations, offsets in a common mirrored frame.
    // Unlike copying one side over the other, neither half is privileged.
    internal int BalancePairs()
    {
        if(!Editable)return 0;
        int count=0;
        foreach(var left in Live.Values)
        {
            var a=left.Name;
            if(SideOfName(a)!=EditSide.Left || SculptBones.MirrorOf(a) is not { } b ||
                !Live.TryGetValue(b,out var right) || SculptBones.MirrorOf(b)!=a ||
                Config.AsymmetricRegions.Contains(AnatomyGroups.GroupOf(a)) ||
                !CanChange(a) || !CanChange(b) || (_hand[a]==null && _hand[b]==null))continue;
            var l=Get(a);var r=Get(b);
            Quaternion la=Stand(left), rb=Stand(right);
            var mean=(l.Move+SculptMath.TwinMove(r.Move,Quaternion.Identity,rb,la))*.5f;
            var q=Quaternion.Slerp(ToQuaternion(l.Turn),SculptMath.MirrorTurn(ToQuaternion(r.Turn),rb,la),.5f);
            var size=Vector3.SquareRoot(l.Size*r.Size);
            if(count++==0)Checkpoint("Balance pairs");
            Set(a,mean,ToEuler(q),size);
            Set(b,SculptMath.TwinMove(mean,Quaternion.Identity,la,rb),ToEuler(SculptMath.MirrorTurn(q,la,rb)),size);
        }
        if(count==0)SetNote("No editable pairs on this layer.");
        else SetNote("Balanced {0} mirrored pairs.",count);
        return count;
    }
}
