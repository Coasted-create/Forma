using System.Numerics;
using Forma;
using Forma.Model;

internal static class RegionMaskTests
{
    internal static void Run(Action<string, bool> check)
    {
        const string left = "j_f_ulip_01_l", right = "j_f_uslip_r", lower = "j_f_dlip_01_l",
            upperLid = "j_f_mabup_01_l", lowerLid = "j_f_mabdn_01_l", iris = "j_f_eyepuru_l";
        var rig = new[] { left, right, lower, upperLid, lowerLid, iris, "j_kao" };
        var rest = rig.ToDictionary(x => x, _ => (Vector3.Zero, Quaternion.Identity));
        var pose = rig.ToDictionary(x => x, x => new LiveBone(x, default, Vector3.Zero, Quaternion.Identity));
        var settings = new ModeSettings();
        var picker = new SurfacePicker();
        void Quad(string name, float x1, float y1, float x2, float y2, float z, string part = "face")
        {
            if (!picker.Add(new DecodedMesh
            {
                Positions = [x1, y1, z, x2, y1, z, x2, y2, z, x1, y2, z],
                BoneNames = [name], Weights = [1, 1, 1, 1], BoneIndices = [0, 0, 0, 0],
                Indices = [0, 1, 2, 0, 2, 3]
            }, part)) throw new Exception("Invalid region fixture");
        }
        Quad(left, 0, 0, .023f, .008f, .08f);
        Quad(right, -.023f, 0, 0, .008f, .08f);
        Quad(lower, -.022f, -.01f, .022f, -.001f, .08f);
        Quad(iris, .01f, .02f, .04f, .05f, .07f);
        Quad(upperLid, .009f, .04f, .041f, .05f, .08f);
        Quad(lowerLid, .009f, .02f, .041f, .03f, .08f);
        var mask = new RegionMask();
        static Vector2? Project(Vector3 p) => new Vector2(p.X, p.Y) * 5000;
        bool View(string name, SurfaceHit? hit = null) => mask.Build(picker, HighlightRegion.For(name), hit,
            new SurfaceFilter(settings), rest, pose, new Dictionary<string, Vector3>(), -Vector3.UnitZ, Project);
        float At(float x, float y)
        {
            var sample = (new Vector2(x, y) * 5 - mask.Corner) / mask.Step;
            int i = (int)Math.Round(sample.X), j = (int)Math.Round(sample.Y);
            return (uint)i < mask.Width && (uint)j < mask.Height ? mask.Pixels[j * mask.Width + i] : 0;
        }
        var a = picker.Pick(new(new(-.018f, .004f, 1), -Vector3.UnitZ), rest, pose).Single();
        var b = picker.Pick(new(new(.021f, .007f, 1), -Vector3.UnitZ), rest, pose).Single();
        check("region: both upper lip meshes fill, lower lip stays clear", View(a.Primary, a)
            && At(-20, 4) > .7f && At(0, 4) > .7f && At(20, 4) > .7f && At(0, -4) == 0);
        var upper = mask.Pixels.ToArray();
        var corner = mask.Corner;
        var step = mask.Step;
        check("region: independent of contact, mesh, Smart strength and triangle",
            View(b.Primary, b) && mask.Pixels.SequenceEqual(upper) && mask.Corner == corner && mask.Step == step);
        check("region: lower lip never takes the upper row along", View(lower) && At(12, -6) > .7f && At(12, 4) == 0);
        check("region: lids occlude a separate iris mesh above and below the visible opening",
            View(iris) && At(25, 35) > .7f && At(25, 25) == 0 && At(25, 45) == 0);
        check("region: upper lid stays separate", View(upperLid) && At(25, 45) > .7f && At(25, 35) == 0 && At(25, 25) == 0);
        settings.Hidden.Add(left);
        check("region: hidden controls are excluded from cached membership", View(right) && At(-20, 4) > .7f && At(20, 4) == 0);
        settings.Hidden.Clear();
        pose[left] = pose[left] with { Model = new(.01f, 0, 0) };
        check("region: shape follows skinned motion after a filter change", View(right) && At(30, 4) > .7f && At(5, 4) == 0);
        Quad("j_kao", -.1f, -.1f, .1f, .1f, .13f, "hair");
        var hair = picker.Pick(new(new(.07f, .07f, 1), -Vector3.UnitZ), rest, pose).Single();
        check("region: rigid hair cannot become a head-sized highlight", !View(hair.Primary, hair) && mask.Pixels.IsEmpty);
        Quad("j_kao", .006f, .019f, .021f, .06f, .09f);
        check("region: the near side of the face cuts the hidden half out of the distant iris",
            View(iris) && At(16, 35) == 0 && At(28, 35) > .7f);
        Quad("j_kao", .019f, .019f, .045f, .06f, .09f);
        check("region: no substitute shape or point shines through the nearer cheek",
            !View(iris) && mask.Occluded && mask.Pixels.IsEmpty && !View(upperLid) && mask.Occluded);
        check("region: turning away from the obstruction restores normal highlighting",
            View(lower) && !mask.Occluded && At(0, -6) > .7f);
        mask.Clear();
        mask.Add(new(float.NaN, 0), Vector2.One, Vector2.Zero, Vector3.One);
        check("region: invalid projection clears the previous contour", !mask.Finish(HighlightRegion.For(upperLid)) && mask.Pixels.IsEmpty);
    }

    internal static bool Visible(RegionMask mask)
    {
        int filled = 0;
        var alpha = mask.Pixels;
        for (int i = 0; i < alpha.Length; i++)
        {
            if (!(alpha[i] >= 0 && alpha[i] <= 1)) return false;
            if (alpha[i] > .1f) filled++;
            if ((i < mask.Width || i >= alpha.Length - mask.Width || i % mask.Width == 0 ||
                i % mask.Width == mask.Width - 1) && alpha[i] != 0) return false;
        }
        return filled > 1;
    }
}
