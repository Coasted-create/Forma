namespace Forma;

/// <summary>Direct hover names the highlighted feature first, then the precise control being dragged.</summary>
internal static class FeatureLabel
{
    internal static string? For(string name)
    {
        var region = HighlightRegion.For(name);
        bool left = region.Side == 1;
        switch (region.Kind)
        {
            case "upperLip":
            case "lowerLip":
                // Both rows share the suffix after j_f_u / j_f_d. A and B
                // identify distinct controls in the reference skeleton.
                var part = name.AsSpan(5) switch
                {
                    "lip_01_l" => Loc.T("left center A"),
                    "lip_02_l" => Loc.T("left center B"),
                    "lip_01_r" => Loc.T("right center A"),
                    "lip_02_r" => Loc.T("right center B"),
                    "mlip_01_l" => Loc.T("left A"),
                    "mlip_02_l" => Loc.T("left B"),
                    "mlip_01_r" => Loc.T("right A"),
                    "mlip_02_r" => Loc.T("right B"),
                    "slip_l" => Loc.T("left corner A"),
                    "slip_r" => Loc.T("right corner A"),
                    "lip_a" => "A",
                    "lip_b" => "B",
                    _ => null
                };
                if (part == null) return null;
                return (region.Kind == "upperLip" ? Loc.T("Upper lip") : Loc.T("Lower lip")) + " · " + part;
            case "upperLid":
            case "lowerLid":
                var lid = region.Kind == "upperLid"
                    ? left ? Loc.T("Left upper eyelid") : Loc.T("Right upper eyelid")
                    : left ? Loc.T("Left lower eyelid") : Loc.T("Right lower eyelid");
                if (name.Contains("_03in_", StringComparison.Ordinal)) return lid + " · " + Loc.T("inner");
                if (name.Contains("_02out_", StringComparison.Ordinal)) return lid + " · " + Loc.T("outer");
                return lid;
            case "nose":
                return name switch
                {
                    "j_f_uhana" or "j_f_memoto" => Loc.T("Nose bridge"),
                    "j_f_hana_l" => Loc.T("Nose · left wing"),
                    "j_f_hana_r" => Loc.T("Nose · right wing"),
                    "j_f_hana" => Loc.T("Nose"),
                    _ => null
                };
            case "brows":
                var brow = left ? Loc.T("Left eyebrow") : Loc.T("Right eyebrow");
                return name switch
                {
                    "j_f_mayu_l" or "j_f_mayu_r" => brow + " · " + Loc.T("outer"),
                    "j_f_miken_l" or "j_f_miken_r" => brow + " · " + Loc.T("inner"),
                    "j_f_mmayu_l" or "j_f_mmayu_r" => brow + " · B",
                    "j_f_miken_01_l" or "j_f_miken_01_r" => brow + " · " + Loc.T("ridge A"),
                    "j_f_miken_02_l" or "j_f_miken_02_r" => brow + " · " + Loc.T("ridge B"),
                    _ => null
                };
            case "cheeks":
                var cheek = left ? Loc.T("Left cheek") : Loc.T("Right cheek");
                return name switch
                {
                    "j_f_dmemoto_l" or "j_f_dmemoto_r" => cheek + " · " + Loc.T("inner"),
                    "j_f_dhoho_l" or "j_f_dhoho_r" => cheek + " · " + Loc.T("outer"),
                    "j_f_shoho_l" or "j_f_shoho_r" => cheek + " · " + Loc.T("middle"),
                    _ => null
                };
            default:
                // Keep established names for other bones and variant-specific anatomy.
                return null;
        }
    }
}
