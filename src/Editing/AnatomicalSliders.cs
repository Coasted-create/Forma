// Adapted for Forma from Sculpt+ by Coasted-create and contributors (Apache-2.0).
using System.Numerics;
using Newtonsoft.Json.Linq;

namespace Forma;

public sealed partial class Sculptor
{
    // ---- sliders in plain words ----

    /// <summary>
    /// One slider: which bones it touches and what one full step does to them. Sizes are in the model's directions (wide,
    /// high, deep; as powers, 0.2 is about a fifth bigger); Outward pushes a part away from your middle line (metres).
    /// </summary>
    public sealed record Slider(string Key, string Group, string[] Families, string[] Bones, Vector3 Size, float Outward, Vector3 Move, float Forward = 0)
    {
        public bool Has(string bone)
            => OriginalTarget(bone) || AdaptiveFace.Extra(Key, bone);
        internal bool OriginalTarget(string bone)
            => Bones.Contains(bone) || Families.Length > 0 && SculptBones.Info(bone) is { } info && Families.Contains(info.Family);
    }

    private static string[] Both(params string[] stems)
        => stems.SelectMany(s => new[] { s + "_l", s + "_r" }).ToArray();

    private static readonly string[] None = Array.Empty<string>();

    public static readonly Slider[] Sliders =
    {
        new("lips", "Face", new[] { "Lips" }, None, new Vector3(0.22f), 0, Vector3.Zero),
        new("mouth", "Face", None, Both("j_f_uslip", "j_f_dslip", "j_f_lip"), Vector3.Zero, 0.0022f, Vector3.Zero),
        new("eyes", "Face", new[] { "Eyes" }, Both("j_f_eye"), new Vector3(0.14f), 0, Vector3.Zero),
        new("eyesapart", "Face", new[] { "Eyes" }, Both("j_f_eye"), Vector3.Zero, 0.0020f, Vector3.Zero),
        new("eyesup", "Face", new[] { "Eyes" }, Both("j_f_eye"), Vector3.Zero, 0, new Vector3(0, 0.0020f, 0)),
        new("brows", "Face", None, Both("j_f_mayu", "j_f_miken", "j_f_miken_01", "j_f_miken_02"), Vector3.Zero, 0, new Vector3(0, 0.0022f, 0)),
        new("nose", "Face", None, new[] { "j_f_hana", "j_f_hana_l", "j_f_hana_r", "j_f_uhana" }, new Vector3(0.20f), 0, Vector3.Zero),
        new("cheeks", "Face", new[] { "Cheeks" }, None, new Vector3(0.16f), 0, Vector3.Zero),
        new("jaw", "Face", new[] { "Jaw" }, new[] { "j_ago" }, new Vector3(0.20f, 0, 0), 0, Vector3.Zero),
        new("chin", "Face", None, new[] { "j_f_dago", "j_f_ago", "j_ago" }, new Vector3(0, 0.18f, 0), 0, Vector3.Zero),
        new("head", "Face", None, new[] { "j_kao" }, new Vector3(0.08f), 0, Vector3.Zero),
        new("ears", "Face", new[] { "Ears" }, None, new Vector3(0.22f), 0, Vector3.Zero),

        new("chest", "Body", None, Both("j_mune"), new Vector3(0.25f), 0, Vector3.Zero),
        new("waist", "Body", None, new[] { "j_sebo_a", "j_sebo_b" }, new Vector3(0.16f, 0, 0.16f), 0, Vector3.Zero),
        new("hips", "Body", None, new[] { "j_kosi", "iv_shiri_l", "iv_shiri_r" }, new Vector3(0.14f, 0, 0.14f), 0, Vector3.Zero),
        new("shoulders", "Body", None, new[] { "j_sebo_c" }, new Vector3(0.14f, 0, 0.06f), 0, Vector3.Zero),
        new("arms", "Body", None, Both("j_ude_a", "j_ude_b"), new Vector3(0.20f, 0, 0.20f), 0, Vector3.Zero),
        new("thighs", "Body", None, Both("j_asi_a"), new Vector3(0.20f, 0, 0.20f), 0, Vector3.Zero),
        new("calves", "Body", None, Both("j_asi_b", "j_asi_c"), new Vector3(0.20f, 0, 0.20f), 0, Vector3.Zero),
        new("hands", "Body", None, Both("j_te"), new Vector3(0.16f), 0, Vector3.Zero),
        new("feet", "Body", None, Both("j_asi_d"), new Vector3(0.16f), 0, Vector3.Zero),
        new("tail", "Body", new[] { "Tail" }, None, new Vector3(0.22f), 0, Vector3.Zero),
        new("height", "Body", None, new[] { "n_root" }, new Vector3(0.07f), 0, Vector3.Zero),

        // The fine ones: they show next to the area you picked, not in the long list. Forward pushes a part out of the
        // face (towards where the nose points), in metres.
        new("eyewide", "Fine", None, Both("j_f_mab", "j_f_eye"), new Vector3(0.14f, 0, 0), 0, Vector3.Zero),
        new("eyehigh", "Fine", None, Both("j_f_mab", "j_f_eye"), new Vector3(0, 0.14f, 0), 0, Vector3.Zero),
        new("iris", "Fine", None, Both("j_f_eyepuru"), new Vector3(0.20f), 0, Vector3.Zero),
        new("eyeouter", "Fine", None, Both("j_f_mabup_02out", "j_f_mabdn_02out"), Vector3.Zero, 0, new Vector3(0, 0.0015f, 0)),
        new("lidup", "Fine", None, Both("j_f_mabup_01", "j_f_mabup_02out", "j_f_mabup_03in", "j_f_umab"), Vector3.Zero, 0, new Vector3(0, 0.0012f, 0)),
        new("liddown", "Fine", None, Both("j_f_mabdn_01", "j_f_mabdn_02out", "j_f_mabdn_03in", "j_f_dmab"), Vector3.Zero, 0, new Vector3(0, -0.0012f, 0)),

        new("browsouter", "Fine", None, Both("j_f_mayu"), Vector3.Zero, 0, new Vector3(0, 0.0020f, 0)),
        new("browsinner", "Fine", None, Both("j_f_miken", "j_f_miken_01"), Vector3.Zero, 0, new Vector3(0, 0.0020f, 0)),
        new("browsapart", "Fine", None, Both("j_f_mayu", "j_f_miken", "j_f_mmayu", "j_f_miken_01", "j_f_miken_02"), Vector3.Zero, 0.0015f, Vector3.Zero),
        new("browsout", "Fine", None, Both("j_f_mayu", "j_f_miken", "j_f_mmayu", "j_f_miken_01", "j_f_miken_02"), Vector3.Zero, 0, Vector3.Zero, 0.0015f),

        new("nosewide", "Fine", None, new[] { "j_f_hana", "j_f_hana_l", "j_f_hana_r" }, new Vector3(0.20f, 0, 0), 0, Vector3.Zero),
        new("nostrils", "Fine", None, Both("j_f_hana"), Vector3.Zero, 0.0012f, Vector3.Zero),
        new("noseup", "Fine", None, new[] { "j_f_hana", "j_f_hana_l", "j_f_hana_r" }, Vector3.Zero, 0, new Vector3(0, 0.0015f, 0)),
        new("nosetip", "Fine", None, new[]{"j_f_hana"},Vector3.Zero,0,Vector3.Zero,.0015f),
        new("noseout", "Fine", None, new[] { "j_f_hana", "j_f_hana_l", "j_f_hana_r" }, Vector3.Zero, 0, Vector3.Zero, 0.0020f),
        new("bridge", "Fine", None, new[] { "j_f_uhana", "j_f_memoto" }, Vector3.Zero, 0, Vector3.Zero, 0.0015f),

        new("upperlip", "Fine", None, Both("j_f_ulip_01", "j_f_ulip_02", "j_f_umlip_01", "j_f_umlip_02").Concat(new[] { "j_f_ulip_a", "j_f_ulip_b" }).ToArray(), new Vector3(0.22f), 0, Vector3.Zero),
        new("lowerlip", "Fine", None, Both("j_f_dlip_01", "j_f_dlip_02", "j_f_dmlip_01", "j_f_dmlip_02").Concat(new[] { "j_f_dlip_a", "j_f_dlip_b" }).ToArray(), new Vector3(0.22f), 0, Vector3.Zero),
        new("corners", "Fine", None, Both("j_f_uslip", "j_f_dslip", "j_f_lip"), Vector3.Zero, 0, new Vector3(0, 0.0012f, 0)),
        new("mouthup", "Fine", new[] { "Lips" }, Both("j_f_lip").Concat(new[] { "j_f_ulip_a", "j_f_ulip_b", "j_f_dlip_a", "j_f_dlip_b" }).ToArray(), Vector3.Zero, 0, new Vector3(0, 0.0015f, 0)),
        new("lipsout", "Fine", new[] { "Lips" }, Both("j_f_lip").Concat(new[] { "j_f_ulip_a", "j_f_ulip_b", "j_f_dlip_a", "j_f_dlip_b" }).ToArray(), Vector3.Zero, 0, Vector3.Zero, 0.0015f),

        new("cheekhigh", "Fine", None, Both("j_f_hoho", "j_f_shoho"), Vector3.Zero, 0, new Vector3(0, 0.0018f, 0)),
        new("cheekwide", "Fine", new[] { "Cheeks" }, None, Vector3.Zero, 0.0015f, Vector3.Zero),
        new("cheekout", "Fine", None, Both("j_f_hoho", "j_f_shoho"), Vector3.Zero, 0, Vector3.Zero, 0.0015f),

        new("chinwide", "Fine", None, new[] { "j_f_dago", "j_f_ago" }, new Vector3(0.18f, 0, 0), 0, Vector3.Zero),
        new("chinout", "Fine", None, new[] { "j_f_dago", "j_f_ago" }, Vector3.Zero, 0, Vector3.Zero, 0.0020f),

        new("earslong", "Fine", new[] { "Ears" }, None, new Vector3(0, 0.22f, 0), 0, Vector3.Zero),
        new("earsapart", "Fine", None, Both("j_mimi"), Vector3.Zero, 0.0020f, Vector3.Zero),
        new("facewidth","Face",None,new[] {"j_f_face","j_kao"},new Vector3(.075f,0,0),0,Vector3.Zero),
        new("noselength","Fine",None,new[] {"j_f_hana","j_f_uhana"},new Vector3(0,.15f,0),0,Vector3.Zero),
        new("eyetilt","Fine",None,Both("j_f_mabup_02out","j_f_mabdn_02out","j_f_eye"),Vector3.Zero,0,Vector3.Zero),
        new("ribcage","Body",None,new[] {"j_sebo_b","j_sebo_c"},new Vector3(.11f,0,.09f),0,Vector3.Zero),
        new("pelvis","Body",None,new[]{"j_kosi"},new Vector3(.13f,.06f,.06f),0,Vector3.Zero),
        new("seat","Body",None,Both("iv_shiri","ya_shiri_phys"),new Vector3(.18f),.004f,Vector3.Zero),
        new("armlength","Body",None,Both("j_ude_a","j_ude_b"),new Vector3(.10f),0,Vector3.Zero),
        new("shoulderwidth","Body",None,Both("j_sako"),Vector3.Zero,.008f,Vector3.Zero),
        new("upperarms","Body",None,Both("j_ude_a"),new Vector3(.16f,0,.16f),0,Vector3.Zero),
        new("forearms","Body",None,Both("j_ude_b"),new Vector3(.16f,0,.16f),0,Vector3.Zero),
        new("leglength","Body",None,Both("j_asi_a","j_asi_b"),new Vector3(.10f),0,Vector3.Zero),
        new("handwidth","Body",None,Both("j_te"),new Vector3(0,0,.18f),0,Vector3.Zero),
        new("handlength","Body",None,Both("j_te"),new Vector3(.18f,0,0),0,Vector3.Zero),
        new("footwidth","Body",None,Both("j_asi_d"),new Vector3(.18f,0,0),0,Vector3.Zero),
        new("footlength","Body",None,Both("j_asi_d"),new Vector3(0,0,.18f),0,Vector3.Zero),
    };

    /// <summary> The area on the map a slider belongs to (the same names as the dot filters). </summary>
    public static string ZoneOf(string key)
        => key switch
        {
            "lips" or "mouth" or "upperlip" or "lowerlip" or "corners" or "mouthup" or "lipsout" => "lips",
            "eyes" or "eyetilt" or "eyesapart" or "eyesup" or "eyewide" or "eyehigh" or "iris" or "eyeouter" or "lidup" or "liddown" => "eyes",
            "brows" or "browsouter" or "browsinner" or "browsapart" or "browsout" => "brows",
            "nose" or "nosetip" or "noselength" or "nosewide" or "nostrils" or "noseup" or "noseout" or "bridge" => "nose",
            "cheeks" or "cheekhigh" or "cheekwide" or "cheekout" => "cheeks",
            "jaw" or "chin" or "chinwide" or "chinout" => "jaw",
            "ears" or "earslong" or "earsapart" => "ears",
            "head" or "facewidth" => "face",
            "chest" or "shoulderwidth" or "ribcage" => "chest",
            "waist" or "pelvis" or "seat" or "hips" or "shoulders" or "height" => "torso",
            "arms" or "upperarms" or "armlength" or "forearms" => "arms",
            "hands" or "handwidth" or "handlength" => "hands",
            "leglength" or "thighs" or "calves" => "legs",
            "feet" or "footwidth" or "footlength" => "feet",
            "tail" => "tail",
            _ => "other",
        };

}
