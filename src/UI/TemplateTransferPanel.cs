using Dalamud.Bindings.ImGui;

namespace Forma;

public sealed partial class SculptWindow
{
    private string _templateName = "";
    private string _templateFeedback = "";

    private void DrawTemplateTransfer(SculptShape preset, float s)
    {
        string id = $"##createTemplate{preset.Id:N}-{preset.Revision}";
        if (Theme.Button(Loc.T("Create C+ template"), new(ImGui.GetContentRegionAvail().X, 30 * s)))
        {
            _templateName = TemplateTransfer.Suggest(preset.Name);
            _templateFeedback = "";
            ImGui.OpenPopup(id);
        }
        Tip(Loc.T("Create a new Customize+ template from this saved version. No profile is changed."));
        if (!ImGui.BeginPopup(id)) return;
        try
        {
            ImGui.TextColored(Theme.Accent, Loc.F("Saved preset · {0} · v{1}", Short(preset.Name, 26), preset.Revision));
            ImGui.SetNextItemWidth(310 * s);
            ImGui.InputTextWithHint("##templateName", Loc.T("Template name"), ref _templateName, 72);
            ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + 310 * s);
            ImGui.TextWrapped(preset.Feature == null ? Loc.T("Includes the full saved shape and its starting proportions. Existing templates and profiles stay unchanged.")
                : Loc.T("Includes only the saved feature. Existing templates and profiles stay unchanged."));
            if (_templateFeedback.Length > 0) ImGui.TextWrapped(_templateFeedback);
            ImGui.PopTextWrapPos();
            if (ImGui.Button(Loc.T("Create new template")))
            {
                var name = _templateName.Trim();
                var result = TemplateTransfer.Create(Sculptor, preset, name);
                _templateFeedback = result switch
                {
                    TemplateResult.Created => Loc.F("Created in Customize+ Templates · {0}", name),
                    TemplateResult.Duplicate => Loc.T("That template already exists. Choose another name."),
                    TemplateResult.InvalidName => Loc.T("Enter a template name without slashes or #."),
                    TemplateResult.Empty => Loc.T("The saved preset has no edited bones."),
                    TemplateResult.Unconfirmed => Loc.T("Check Customize+ Templates before trying again. Creation could not be confirmed."),
                    _ => Loc.T("Direct import unavailable. Close the Customize+ editor or use Copy preset for Customize+.")
                };
                if (result is TemplateResult.Created or TemplateResult.Unconfirmed)
                {
                    _message = _templateFeedback;
                    ImGui.CloseCurrentPopup();
                }
            }
            ImGui.SameLine();
            if (ImGui.Button(Loc.T("Cancel"))) ImGui.CloseCurrentPopup();
        }
        finally { ImGui.EndPopup(); }
    }
}
