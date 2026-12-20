using Forma;

internal static class FeatureLabelTests
{
    internal static void Run(Action<string, bool> check)
    {
        var saved = Loc.Language;
        try
        {
            Loc.SetLanguage("en");
            check("hover: lip row, side, location and control survive grouping",
                FeatureLabel.For("j_f_ulip_01_l") == "Upper lip · left center A" &&
                FeatureLabel.For("j_f_dlip_02_r") == "Lower lip · right center B" &&
                FeatureLabel.For("j_f_uslip_r") == "Upper lip · right corner A" &&
                FeatureLabel.For("j_f_dmlip_01_l") == "Lower lip · left A" &&
                FeatureLabel.For("j_f_ulip_b") == "Upper lip · B");
            check("hover: eyelid segment, side and brow controls are distinct",
                FeatureLabel.For("j_f_mabup_03in_l") == "Left upper eyelid · inner" &&
                FeatureLabel.For("j_f_mabdn_02out_r") == "Right lower eyelid · outer" &&
                FeatureLabel.For("j_f_dmab_l") == "Left lower eyelid" &&
                FeatureLabel.For("j_f_miken_01_l") == "Left eyebrow · ridge A" &&
                FeatureLabel.For("j_f_miken_r") == "Right eyebrow · inner");
            check("hover: nose and cheek landmarks stay distinct",
                FeatureLabel.For("j_f_hana") == "Nose" && FeatureLabel.For("j_f_hana_l") == "Nose · left wing" &&
                FeatureLabel.For("j_f_uhana") == "Nose bridge" && FeatureLabel.For("j_f_memoto") == "Nose bridge" &&
                FeatureLabel.For("j_f_dmemoto_r") == "Right cheek · inner");
            check("hover: preserve existing body, nonstandard anatomy and mod control labels",
                FeatureLabel.For("j_kosi") == null && FeatureLabel.For("j_f_ulip") == null &&
                FeatureLabel.For("extra_l") == null);
            Loc.SetLanguage("de");
            check("hover: German side, row and subcontrol match the English control",
                FeatureLabel.For("j_f_ulip_01_l") == "Oberlippe · links mittig A" &&
                FeatureLabel.For("j_f_dslip_r") == "Unterlippe · rechter Mundwinkel A" &&
                FeatureLabel.For("j_f_mabup_03in_l") == "Linkes Oberlid · innen" &&
                FeatureLabel.For("j_f_mabdn_02out_r") == "Rechtes Unterlid · außen" &&
                FeatureLabel.For("j_f_miken_02_r") == "Rechte Augenbraue · Brauenbogen B" &&
                FeatureLabel.For("j_f_hana_r") == "Rechter Nasenflügel");
        }
        finally { Loc.SetLanguage(saved); }
    }
}
