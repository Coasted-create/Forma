// Adapted for Forma from Sculpt+ by Coasted-create and contributors (Apache-2.0).
using System.Numerics;
using Newtonsoft.Json.Linq;

namespace Forma;

internal static class AnatomyGroups
{
    /// <summary> Which filter a bone belongs to (by what it is called and the part of the body Customize+ files it under). </summary>
    internal static string GroupOf(string bone)
    {
        var family = SculptBones.Info(bone)?.Family;
        if (family is null or "Unknown")
            return TailChain.Named(bone) ? "tail" : "other";
        if (bone.Contains("haguki", StringComparison.Ordinal) || family == "Tongue")
            return "teeth";
        // Some Dawntrail brows are filed under Eyes in the source bone table.
        if (family is "Eyes" or "Face" && (bone.Contains("mayu", StringComparison.Ordinal) || bone.Contains("miken", StringComparison.Ordinal)))
            return "brows";
        switch (family)
        {
            case "Lips": return "lips";
            case "Eyes": return "eyes";
            case "Cheeks": return "cheeks";
            case "Jaw": return "jaw";
            case "Ears": return "ears";
            case "Chest": return "chest";
            case "Arms": return "arms";
            case "Hands": return "hands";
            case "Legs": return "legs";
            case "Feet": return "feet";
            case "Tail": return "tail";
            case "Hair": return "hair";
            case "Spine" or "Root" or "Groin": return "torso";
            case "Earrings" or "Hat" or "Cape" or "Armor" or "Skirt" or "Equipment": return "clothes";
        }

        // the older face bones are all filed under "Face"
        if (bone.Contains("lip", StringComparison.Ordinal))
            return "lips";
        if (bone.Contains("eye", StringComparison.Ordinal) || bone.Contains("mab", StringComparison.Ordinal))
            return "eyes";
        if (bone.Contains("hana", StringComparison.Ordinal) || bone.Contains("memoto", StringComparison.Ordinal))
            return "nose";
        if (bone.Contains("hoho", StringComparison.Ordinal))
            return "cheeks";
        if (bone.Contains("ago", StringComparison.Ordinal))
            return "jaw";
        return "face";
    }

    internal static bool IsFeature(string name)
        => GroupOf(name) is "lips" or "eyes" or "brows" or "nose" or "cheeks" or "jaw" or "ears";

    internal static bool IsHeadRoot(string name) => name is "j_kao" or "j_f_face";

    internal static readonly string[][] Links =
    [
        ["j_kosi","j_sebo_a","iv_shiri_l","iv_shiri_r","ya_shiri_phys_l","ya_shiri_phys_r","j_asi_a_l","j_asi_a_r"],
        ["j_sebo_a","j_sebo_b","j_sebo_c"],
        ["j_sebo_c","j_sako_l","j_sako_r","n_hkata_l","n_hkata_r"],
        ["j_mune_l","iv_c_mune_l"], ["j_mune_r","iv_c_mune_r"],
        ["j_ude_a_l","iv_nitoukin_l","n_hhiji_l"], ["j_ude_a_r","iv_nitoukin_r","n_hhiji_r"],
        ["j_ude_b_l","n_hhiji_l","n_hte_l"], ["j_ude_b_r","n_hhiji_r","n_hte_r"],
        ["j_f_hana","j_f_uhana","j_f_hana_l","j_f_hana_r","j_f_memoto"],
        ["j_f_dago","j_f_ago","j_ago"]
    ];
}
