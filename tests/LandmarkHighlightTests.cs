using System.Numerics;
using Forma;

internal static class LandmarkHighlightTests
{
    internal static void Run(Action<string, bool> check)
    {
        var pose = new Dictionary<string, LiveBone>();
        var skin = new Dictionary<string, Vector3>();
        var options = new ModeSettings();
        var filter = new SurfaceFilter(options);
        var mask = new RegionMask();
        void Anchor(string name, float x, float y)
        {
            var model = new Vector3(x, y, 0) * .001f;
            skin[name] = model;
            pose[name] = new(name, default, model + new Vector3(.1f, 0, 0), Quaternion.Identity);
        }
        static Vector2? Project(Vector3 p) => new Vector2(p.X, p.Y) * 1000;
        bool Shape(string name, Func<Vector3, Vector2?>? project = null)
        {
            mask.Clear();
            return LandmarkHighlight.Add(mask, HighlightRegion.For(name), pose, skin, project ?? Project, filter);
        }
        float At(float x, float y)
        {
            var sample = (new Vector2(x, y) - mask.Corner) / mask.Step;
            int i = (int)Math.Round(sample.X), j = (int)Math.Round(sample.Y);
            return (uint)i < mask.Width && (uint)j < mask.Height ? mask.Pixels[j * mask.Width + i] : 0;
        }
        const string upper = "j_f_mabup_01_l", outer = "j_f_mabup_02out_l", inner = "j_f_mabup_03in_l";
        Anchor(upper, 30, 2);
        Anchor(outer, 40, 7);
        Anchor(inner, 20, 7);
        Anchor("j_f_mabdn_01_l", 30, 16);
        Anchor("j_f_mabup_01_r", -30, 2);
        Anchor("j_f_eyepuru_l", 30, 10);
        Anchor("j_f_eyepuru_r", -30, 10);
        check("landmarks: posed upper lid follows its arch without covering the other side or lower lid",
            Shape(upper) && mask.Count > 0 && mask.Min.X is > 16 and < 20 && mask.Max.X is > 40 and < 44 &&
            mask.Min.Y < 1 && mask.Max.Y < 10);
        var min = mask.Min;
        var max = mask.Max;
        check("landmarks: the filled eyelid curves through its middle anchor, leaving the eye clear",
            mask.Finish(HighlightRegion.For(upper)) && At(30, 2) > .4f && At(30, 7) < .05f);
        check("landmarks: projected shape follows 90 degree head roll",
            Shape(upper, p => new Vector2(-p.Y, p.X) * 1000) && Vector2.Distance(mask.Min, new(-max.Y, min.X)) < .01f &&
            Vector2.Distance(mask.Max, new(-min.Y, max.X)) < .01f);
        check("landmarks: one iris control does not generate an invented outline",
            !Shape("j_f_eyepuru_l") && mask.Count == 0);
        options.Hidden.UnionWith([inner, outer]);
        check("landmarks: hidden controls cannot complete a ribbon", !Shape(upper) && mask.Count == 0);
        options.Hidden.Clear();
        check("landmarks: reject collapsed or invalid projection", !Shape(upper, _ => Vector2.Zero) &&
            !Shape(upper, _ => new Vector2(float.NaN)) && !Shape(upper, _ => null) && mask.Count == 0);

        Anchor("j_f_ulip_01_l", 4, 43);
        Anchor("j_f_ulip_01_r", -4, 43);
        Anchor("j_f_umlip_02_l", 14, 45);
        Anchor("j_f_umlip_02_r", -14, 45);
        Anchor("j_f_dlip_01_l", 6, 51);
        Anchor("j_f_dlip_01_r", -6, 51);
        check("landmarks: upper and lower lip controls form separate ribbons",
            Shape("j_f_ulip_01_l") && mask.Max.Y < 49 && Shape("j_f_dlip_01_l") && mask.Min.Y > 49);
        const string bridge = "j_f_uhana", left = "j_f_hana_l", right = "j_f_hana_r";
        Anchor(bridge, 0, 10);
        Anchor(left, 10, 31);
        Anchor(right, -10, 31);
        check("landmarks: nose covers the bridge and both wings", Shape(bridge) &&
            mask.Min.X < -10 && mask.Max.X > 10 && mask.Min.Y < 10 && mask.Max.Y > 31);
        mask.Clear();
        check("landmarks: nose interior spans twelve percent of eye distance on each side",
            LandmarkHighlight.AddNoseTip(mask, skin, Project, filter) && mask.Min.X is > -7.3f and < -7.1f &&
            mask.Max.X is > 7.1f and < 7.3f && mask.Max.Y is > 32 and < 34);
        check("landmarks: a tapered nose fills the center of the unweighted tip",
            mask.Finish(HighlightRegion.For(bridge)) && At(0, 20) > .4f && At(0, 31) > .4f && At(6, 12) < .05f);
        mask.Clear();
        mask.Add(new(-10, 38), new(-8, 36), new(-14, 33), Vector3.One, Vector3.Zero);
        mask.Add(new(10, 38), new(8, 36), new(14, 33), Vector3.One, Vector3.Zero);
        check("landmarks: the unweighted tip extends to the lower edge of both weighted wings",
            LandmarkHighlight.AddNoseTip(mask, skin, Project, filter) && mask.Finish(HighlightRegion.For(bridge)) &&
            At(0, 36) > .4f && At(0, 42) == 0);
        mask.Clear();
        options.Hidden.Add(left);
        check("landmarks: nose interior respects hidden controls", !LandmarkHighlight.AddNoseTip(mask, skin, Project, filter));
        options.Hidden.Clear();
        check("landmarks: reject a collapsed or invisible nose", !LandmarkHighlight.AddNoseTip(mask, skin, _ => Vector2.Zero, filter) &&
            !LandmarkHighlight.AddNoseTip(mask, skin, _ => null, filter) && mask.Count == 0);
        skin.Remove(right);
        check("landmarks: never complete a partially measured nose from a pivot", !LandmarkHighlight.AddNoseTip(mask, skin, Project, filter) &&
            Shape(bridge) && mask.Max.X < 20);
        skin.Clear();
        check("landmarks: rig without skin anchors can use distinct posed controls",
            Shape(upper) && mask.Min.X > 110 && mask.Max.X < 145);
        check("landmarks: no head or body outline from facial controls", !Shape("j_kao") && mask.Count == 0);
    }
}
