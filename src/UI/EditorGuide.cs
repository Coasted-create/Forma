using Dalamud.Bindings.ImGui;

namespace Forma;

public sealed partial class SculptWindow
{
    private string PanelHint(Panel panel) => panel switch
    {
        Panel.Tools => Modes.Current.Hint + " " + Loc.F("Use a short drag. Hold {0} to check the original and undo any step from the toolbar.", Config.Bindings[EditorAction.Original]),
        Panel.Layers => Loc.T("Keep separate changes on different layers. Toggle visibility or reduce strength to judge each one."),
        Panel.Presets => Loc.T("Save a shape here. Load replaces layers, Combine adds them and A/B selects a comparison."),
        Panel.Variations => Loc.T("Try a new shape by region. Blend it with a saved shape to control how much carries over."),
        Panel.History => Loc.T("Review your edits and restore earlier checkpoints. Changed drafts are backed up locally."),
        Panel.Studio => Loc.T("Inspect the whole body or edit the face in a separate window. Studio poses leave your game animation alone."),
        Panel.Camera => Loc.T("Frame your character, save a view or pause motion. Check other camera tools before taking control."),
        Panel.Reference => Loc.T("Compare front and side proportions. Review the marks before trying a new layer."),
        Panel.Designer => Loc.T("Set the style you want and protect features before asking the assistant for variations."),
        Panel.Settings => Loc.T("Change shortcuts, language and appearance. Check the rig here if a feature is missing."),
        _ => Loc.T("Choose a task to get started. You can return here at any time.")
    };

    private void GuidePanel(float s)
    {
        Wrapped(Theme.Muted, PanelHint(Panel.Guide));
        Theme.Divider();
        void Step(string name, string detail, Action open)
        {
            if (Theme.Button(name, new(ImGui.GetContentRegionAvail().X, 31 * s), Theme.Kind.Secondary)) open();
            Wrapped(Theme.Muted, detail);
            ImGui.Spacing();
        }
        Step(Loc.T("1   Shape with sliders"), Loc.F("Try a small change to hip width. Hold {0} to compare and press {1} to undo.", Config.Bindings[EditorAction.Original], Config.Bindings[EditorAction.Undo]),
            () => Switch(EditorMode.Sliders));
        Step(Loc.T("2   Edit one feature"), Loc.F("Choose Whole face under Anatomy. Hover over the nose and drag with {0} for a small change.", Config.Bindings[EditorAction.Fine]),
            () => Switch(EditorMode.Direct));
        Step(Loc.T("3   Organize layers"), PanelHint(Panel.Layers), () => Go(Panel.Layers));
        Step(Loc.T("4   Compare a photo"), PanelHint(Panel.Reference), () => Go(Panel.Reference));
        Step(Loc.T("5   Inspect your work"), PanelHint(Panel.Studio), () => Go(Panel.Studio));
        Step(Loc.T("6   Save your shape"), Loc.T("Name the preset and press Enter. End the preview with /forma stop. Restore the draft next time."),
            OpenSave);
        Step(Loc.T("Optional · Work with AI"), PanelHint(Panel.Designer), () => Go(Panel.Designer));
    }

    private void ReferenceHome(float s)
    {
        Wrapped(Theme.Muted, PanelHint(Panel.Reference));
        ReferencePanel(s);
        Theme.Divider();
        Icons.Section(Loc.T("Face"));
        Wrapped(Theme.Text, Loc.T("Use a close portrait with both eyes visible. Try Auto-mark face, then drag any misplaced marks into position."));
        Icons.Section(Loc.T("Body"));
        Wrapped(Theme.Text, Loc.T("Stand upright with both feet visible. Mark the crown and sole, then the outer shoulders."));
        if (ImGui.SmallButton(Loc.T("Camera"))) Go(Panel.Camera);
        Tip(PanelHint(Panel.Camera));
        Wrapped(Theme.Faint, Loc.T("Photos stay in memory. Closing the comparison clears both images and their marks."));
    }

    private bool _showPairing;
    internal void OpenPairing()
    {
        IsOpen = true;
        if (Sculptor.Active) Go(Panel.Designer);
        _showPairing=true;
    }

    private void PairingPanel()
    {
        if (!_plugin.ClosetLoaded && !_showPairing) return;
        if (_showPairing) ImGui.SetNextItemOpen(true,ImGuiCond.Always);
        if (!ImGui.CollapsingHeader("Forma Closet##pair")) return;
        if (_showPairing) ImGui.SetScrollHereY(.15f);
        _showPairing=false;
        Check(Loc.T("Allow wardrobe IPC to wear saved shapes"), Config.AllowWardrobe, v => Config.AllowWardrobe = v);
        if(Config.AllowWardrobe)Check(Loc.T("Allow temporary outfit fit adjustments"),Config.AllowOutfitFit,v=>Config.AllowOutfitFit=v);
        Wrapped(Theme.Muted,Loc.T("Local wardrobe plugins can check model tags and list, preview and wear saved shapes. In Closet, choose a preset on a look, try it on and confirm Keep."));
        Wrapped(Theme.Faint,Loc.T("To use one chat for both plugins, open Closet setup. Enable views or edits in this live editor and grant the same access in Closet."));
        if (_plugin.ClosetLoaded && ImGui.Button(Loc.T("Open Forma Closet setup"))) _plugin.OpenClosetSetup();
    }

    private void DesignerPanel(float s)
    {
        Wrapped(Theme.Muted, PanelHint(Panel.Designer));
        if (Theme.Button(Loc.T("AI Assistant setup"), new(ImGui.GetContentRegionAvail().X, 32 * s), Theme.Kind.Primary))
        { OpenAssistantSetup(); return; }
        PairingPanel();
        DesignLab(s);
        if (VariantControls()) return;
        CompareDesigns(s);
        BriefPanel(s);
        StyleAndProtection();
    }
}
