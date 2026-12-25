using System.Numerics;
using Forma;

internal static class CharacterFramingTests
{
    internal static void Run(Action<string, bool> check)
    {
        var viewport = new Vector2(-1750, 94);
        var size = new Vector2(1920, 1080);
        var rig = new Dictionary<string, LiveBone>(StringComparer.Ordinal);
        void Add(string name, float x, float y)
            => rig[name] = new(name, new(x, y, 0), new(x, y, 0), Quaternion.Identity);
        void Pair(string stem, float half, float y)
        {
            Add(stem + "_l", half, y);
            Add(stem + "_r", -half, y);
        }
        Pair("j_f_eyepuru", 28, 0);
        Pair("j_f_mab", 27, -1);
        Pair("j_f_hana", 8, 33);
        Add("j_f_uhana", 0, 12);
        Add("j_f_dago", 0, 75);
        Pair("j_f_mmayu", 29, -17);
        Pair("j_f_hoho", 39, 29);
        Pair("j_f_dlip_01", 11, 51);
        var anchor = new Vector2(960, 400);
        float zoom = 1, roll = 0;
        Vector2? Project(LiveBone b) => viewport + anchor +
            Vector2.Transform(new Vector2(b.World.X, b.World.Y), Matrix3x2.CreateRotation(roll)) * zoom;
        CharacterCrop? Frame(bool body = false) => CharacterCrop.Frame(body, 307, viewport, size, rig, Project);
        bool Contains(CharacterCrop crop, string name)
        {
            var uv = (Project(rig[name])!.Value - viewport) / size;
            return uv.X > crop.Uv0.X && uv.X < crop.Uv1.X && uv.Y > crop.Uv0.Y && uv.Y < crop.Uv1.Y;
        }
        check("framing: modern paired nose and iris rig without legacy centre controls",
            Frame() is { } modern && modern.ViewportId == 307 && modern.ViewportSize == size &&
            rig.Keys.All(n => Contains(modern, n)) && (modern.Uv1.X - modern.Uv0.X) * size.X is > 100 and < 150);
        var baseline = Frame();
        CharacterCrop? Detail(string name) => CharacterCrop.Frame(false, 307, viewport, size, rig, Project, name);
        zoom = 3;
        var face = Frame()!.Value;
        foreach (var (feature, anchorName) in new (string, string)[]
        {
            ("eyes", "j_f_eyepuru_l"), ("lefteye", "j_f_eyepuru_l"), ("righteye", "j_f_eyepuru_r"),
            ("nose", "j_f_hana_l"), ("brows", "j_f_mmayu_r"), ("lips", "j_f_dlip_01_l"), ("chin", "j_f_dago")
        })
            check($"detail: {feature} follows its landmark inside the approved face crop", Detail(feature) is { } part &&
                part.Uv0.X >= face.Uv0.X && part.Uv0.Y >= face.Uv0.Y && part.Uv1.X <= face.Uv1.X &&
                part.Uv1.Y <= face.Uv1.Y && part != face && Contains(part, anchorName));
        check("detail: left and right eye crops are distinct and scoped to the rig's side",
            !Contains(Detail("lefteye")!.Value, "j_f_eyepuru_r") && !Contains(Detail("righteye")!.Value, "j_f_eyepuru_l"));
        check("detail: unknown feature and body subrectangles rejected", Detail("custom") == null &&
            CharacterCrop.Frame(true, 307, viewport, size, rig, Project, "eyes") == null);
        roll = .95f;
        check("detail: a rolled pair retains both eyes", Detail("eyes") is { } pair &&
            Contains(pair, "j_f_eyepuru_l") && Contains(pair, "j_f_eyepuru_r"));
        roll = 0;
        zoom = 1;
        var profileRig = new Dictionary<string, LiveBone>();
        foreach (var (name, x) in new[] { ("j_f_eye_l", .032f), ("j_f_eye_r", -.032f) })
            profileRig[name] = new(name, new(x, 0, 0), new(x, 0, 0), Quaternion.Identity);
        Vector2? Side(Vector3 p) => viewport + new Vector2(p.Z, -p.Y) * 2200 + anchor;
        check("portrait: a profile uses the vertical 3D eye ruler and main viewport offset",
            CharacterCrop.MeasureFace(viewport, size, profileRig, Side) is { } ruler &&
            Math.Abs((ruler.Bottom - ruler.Top) * size.Y - 140.8f) < .001f &&
            Math.Abs((ruler.Bottom + ruler.Top) * .5f * size.Y - anchor.Y) < .001f);
        check("portrait: no motion for missing or nonfinite landmarks",
            CharacterCrop.MeasureFace(viewport, size, rig, Side) == null &&
            CharacterCrop.MeasureFace(viewport, size, profileRig, _ => new(float.NaN, 1)) == null);
        Add("custom_spike", 50000, -80000);
        Add("j_f_hana", -5000, 50);
        check("framing: unknown mod spike and unused legacy bone cannot enlarge a modern frame", Frame() == baseline);
        roll = 1.15f;
        zoom = 3.75f;
        check("framing: rolled close-up stays tight and includes brows and chin",
            Frame() is { } rotated && Contains(rotated, "j_f_mmayu_l") && Contains(rotated, "j_f_dago"));
        roll = 0;
        zoom = 6.6f;
        check("framing: near-screen-sized crop refused", Frame() == null);
        zoom = .12f;
        check("framing: distant face refused", Frame() == null);
        zoom = 1;
        anchor = new(7, 300);
        check("framing: partial face refused", Frame() == null && Detail("nose") == null);
        anchor = new(960, 400);
        Add("j_f_dago", 0, 410);
        check("framing: detached chin cannot expand a portrait", Frame() == null);
        Add("j_f_dago", 0, 75);
        Pair("j_f_eyepuru", .1f, 0);
        Pair("j_f_hoho", 2, 31);
        Add("j_f_hana_l", 41, 28);
        Add("j_f_hana_r", 41, 28);
        check("framing: profile uses eye-to-chin scale", Frame() is { } profile &&
            Contains(profile, "j_f_dago") && Contains(profile, "j_f_hana_l"));
        rig.Remove("j_f_eyepuru_l"); rig.Remove("j_f_eyepuru_r");
        rig.Remove("j_f_hana_l"); rig.Remove("j_f_hana_r");
        rig.Remove("j_f_hana");
        check("framing: modern socket and bridge fallback", Frame() != null && Detail("nose") == null);
        rig.Remove("j_f_uhana");
        check("framing: missing nose or unprojectable face is refused",
            Frame() == null && CharacterCrop.Frame(false, 307, viewport, size, rig, _ => null) == null);
        Add("j_f_hana", 0, 32);
        Pair("j_f_eye", 27, 0);
        rig.Remove("j_f_dago");
        check("framing: lip reference available when lower jaw is absent", Frame() != null && Detail("chin") == null);
        check("framing: invalid screen and nonfinite anchors rejected",
            CharacterCrop.Frame(false, 0, viewport, size, rig, Project) == null &&
            CharacterCrop.Frame(false, 307, viewport, Vector2.Zero, rig, Project) == null &&
            CharacterCrop.Frame(false, 307, viewport, size, rig, b => b.Name == "j_f_hana" ? new Vector2(float.NaN) : Project(b)) == null);
        anchor = new(940, 136);
        Add("j_kao", 0, 12);
        Add("j_kubi", 0, 69);
        Add("j_sebo_c", 0, 118);
        Add("j_kosi", 0, 321);
        Pair("j_ude_a", 85, 125);
        Pair("j_ude_b", 108, 258);
        Pair("j_te", 126, 353);
        Pair("j_asi_a", 55, 341);
        Pair("j_asi_b", 59, 570);
        Pair("j_asi_d", 68, 785);
        check("framing: only explicit body framing includes both hands and feet",
            Frame() is { } portrait && !Contains(portrait, "j_kosi") && Frame(true) is { } body &&
            Contains(body, "j_te_r") && Contains(body, "j_asi_d_l") && Contains(body, "j_kao"));
        var faceOnly = Frame();
        var plainBody = Frame(true);
        check("framing: clothing allowance beyond hands remains modest",
            plainBody is { } clothed && anchor.X - 126 - clothed.Uv0.X * size.X is > 35 and < 55);
        Pair("j_mimi", 52, -78);
        Add("n_sippo_a", -46, 331);
        Add("n_sippo_b", -105, 392);
        Add("n_sippo_c", -194, 476);
        Add("n_sippo_d", -275, 506);
        Add("n_sippo_e", -365, 470);
        check("framing: profile includes both ears, clothing and fur beyond the last tail joint",
            Frame(true) is { } tailed && Contains(tailed, "j_mimi_l") && Contains(tailed, "j_mimi_r") &&
            Contains(tailed, "n_sippo_e") && anchor.X - 365 - tailed.Uv0.X * size.X is > 60 and < 110 &&
            anchor.Y - 78 - tailed.Uv0.Y * size.Y is > 20 and < 55 && Contains(tailed, "j_te_l"));
        check("framing: optional body details never expand the portrait", Frame() == faceOnly);
        for (int i=0; i<5; ++i)
            rig[TailTests.Name(i)] = rig[TailTests.Name(i)] with { Parent=i==0 ? "j_kosi" : TailTests.Name(i-1) };
        Add("iv_tail_6",-450,446);
        rig["iv_tail_6"] = rig["iv_tail_6"] with { Parent="n_sippo_e" };
        check("framing: body follows a connected custom tip without changing face bounds",
            Frame(true) is { } longer && Contains(longer,"iv_tail_6") && Frame()==faceOnly);
        rig.Remove("iv_tail_6");
        Add("n_sippo_e", -190, 433);
        check("framing: curled tail includes outer bend", Frame(true) is { } curl && Contains(curl, "n_sippo_d"));
        Add("n_sippo_e", -1260, 433);
        var clippedTip = Frame(true);
        check("framing: offscreen optional tip preserves visible tail and core",
            clippedTip is { } clip && Contains(clip, "n_sippo_d") && Contains(clip, "j_asi_d_l"));
        Add("n_sippo_e", -828, 433);
        check("framing: detached optional tip cannot grow the crop", Frame(true) == clippedTip);
        Add("n_sippo_e", -365, 470);
        rig.Remove("n_sippo_c");
        check("framing: interrupted chain never jumps to distant tip", Frame(true) is { } gap && !Contains(gap, "n_sippo_e"));
        Add("n_sippo_c", -194, 476);
        size = new(900, 1080);
        anchor = new(510, 136);
        check("framing: optional details respect the 40 percent limit and retain the body",
            Frame(true) is { } capped && Contains(capped, "j_te_l") && Contains(capped, "j_asi_d_r") &&
            (capped.Uv1.X - capped.Uv0.X) * (capped.Uv1.Y - capped.Uv0.Y) <= .400001f);
        size = new(1920, 1080);
        anchor = new(940, 136);
        check("framing: unavailable optional landmarks cannot block a valid capture",
            CharacterCrop.Frame(true, 307, viewport, size, rig, b =>
                b.Name.StartsWith("n_sippo_") || b.Name.StartsWith("j_mimi_") ? null : Project(b)) == plainBody);
        Add("j_te_l", 570, 350);
        check("framing: detached hand inside viewport cannot expand a body frame", Frame(true) == null);
        Add("j_te_l", 3000, 350);
        check("framing: offscreen hand prevents body shot but leaves portrait available", Frame(true) == null && Frame() != null);
        rig.Remove("j_te_l");
        check("framing: incomplete limbs never fall back to a wider crop", Frame(true) == null);
    }
}
