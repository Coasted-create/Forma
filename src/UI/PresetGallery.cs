using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace Forma;

public sealed partial class SculptWindow
{
    private string _galleryFilter = "", _rename = "", _category = "", _tags = "";
    private Guid? _gallerySelection;
    private (Guid Id, int Revision, int Rig) _conversion;
    private readonly Dictionary<string,string> _conversionMap = new(StringComparer.Ordinal);
    private string _replacementSearch = "";

    private void ConversionPanel(SculptShape shape, Sculptor.RigCompatibility report)
    {
        if (report.MissingBones.Length + report.MissingSliders.Length == 0 || !ImGui.TreeNode(Loc.T("Convert for this skeleton"))) return;
        var now = (shape.Id, shape.Revision, Sculptor.RigVersion);
        if (_conversion != now)
        {
            _conversion = now;
            _conversionMap.Clear();
            _replacementSearch = "";
        }
        Wrapped(Theme.Muted, Loc.T("Choose replacements for unavailable bones or skip them. Sliders without targets are omitted. The original stays in your library."));
        if (report.MissingBones.Length > 0)
        {
            ImGui.SetNextItemWidth(-1);
            ImGui.InputTextWithHint("##replaceFilter", Loc.T("Find replacement"), ref _replacementSearch, 90);
            ImGui.BeginChild("##mapping", new Vector2(0, Math.Min(190, 62 * report.MissingBones.Length + 12) * Theme.S), true);
            foreach (var missing in report.MissingBones)
            {
                ImGui.PushID(missing);
                ImGui.TextUnformatted(missing);
                ImGui.SetNextItemWidth(-1);
                var chosen = _conversionMap.GetValueOrDefault(missing);
                if (ImGui.BeginCombo("##target", chosen ?? Loc.T("Skip")))
                {
                    if (ImGui.Selectable(Loc.T("Skip"), chosen == null)) _conversionMap.Remove(missing);
                    foreach (var name in Sculptor.Live.Keys.Where(n => n != "n_root" &&
                        (n == chosen || !_conversionMap.ContainsValue(n)) &&
                        (shape.Feature == null || FeatureLibrary.Matches(shape.Feature, n)) &&
                        (n.Contains(_replacementSearch, StringComparison.OrdinalIgnoreCase) || Label(n).Contains(_replacementSearch, StringComparison.OrdinalIgnoreCase)))
                        .OrderByDescending(n => GroupOf(n) == GroupOf(missing)).ThenBy(n => n))
                        if (ImGui.Selectable(Label(name) + " · " + name, chosen == name)) _conversionMap[missing] = name;
                    ImGui.EndCombo();
                }
                ImGui.PopID();
            }
            ImGui.EndChild();
        }
        if (ImGui.Button(Loc.T("Save compatible copy")))
        {
            _message = "";
            if (Sculptor.CompatibleCopy(shape, _conversionMap) is { } copy)
            {
                _gallerySelection = copy.Id;
                (_rename, _category, _tags) = (copy.Name, copy.Category, copy.Tags);
                _galleryFilter = "";
                _favShapes = false;
            }
        }
        ImGui.TreePop();
    }
    private bool _favShapes, _focusSave;
    private string _saveArea = "", _mixArea = "eyes";
    private float _mixPercent = 65;
    private SculptShape? _compareVersion;
    private (string A, string B, string[] Names)? _changeCache;
    private static string AreaTitle(string key) => key switch
    {
        "" => Loc.T("Whole character"), "facial" => Loc.T("Facial features"), _ => GroupLabel(key)
    };
    private static void PickArea(string label, ref string area, bool whole)
    {
        ImGui.SetNextItemWidth(Math.Max(100 * Theme.S, ImGui.GetContentRegionAvail().X * .54f));
        if (!ImGui.BeginCombo(label, AreaTitle(area))) return;
        if (whole && ImGui.Selectable(AreaTitle(""), area == "")) area = "";
        foreach (var key in FeatureLibrary.Areas)
            if (ImGui.Selectable(AreaTitle(key), area == key)) area = key;
        ImGui.EndCombo();
    }

    private void MixPanel(SculptShape source, float s)
    {
        if (!ImGui.TreeNode(Loc.T("Mix a feature"))) return;
        if (source.Feature == null) PickArea(Loc.T("Area to mix"), ref _mixArea, false);
        else ImGui.TextColored(Theme.Accent, AreaTitle(source.Feature));
        ImGui.SetNextItemWidth(174 * s);
        ImGui.SliderFloat(Loc.T("Amount"), ref _mixPercent, 1, 100, "%.0f %%", ImGuiSliderFlags.AlwaysClamp);
        Wrapped(Theme.Muted, Loc.T("Blend only saved controls into a new layer. Protected features stay unchanged."));
        ImGui.BeginDisabled(_hideDots || !float.IsFinite(_mixPercent));
        if (ImGui.Button(Loc.T("Mix into new layer")))
        {
            _message = "";
            Sculptor.MixFeature(source, source.Feature ?? _mixArea, _mixPercent / 100);
        }
        ImGui.EndDisabled();
        ImGui.TreePop();
    }

    private void VersionComparison(SculptShape shape, float s)
    {
        if (shape.Versions.Count == 0) return;
        if (!ImGui.TreeNode(Loc.T("Compare versions"))) return;
        foreach (var saved in shape.Versions)
        {
            if (!ImGui.TreeNode($"v{saved.Revision}  ·  {saved.Utc.ToLocalTime():g}##old{saved.Revision}")) continue;
            var old = FeatureLibrary.Older(shape, saved);
            foreach (var item in new[] { old, shape })
            {
                if (item == shape) ImGui.SameLine();
                ImGui.BeginGroup();
                ImGui.TextUnformatted("v" + item.Revision);
                if (_plugin.Pictures.Get(item) is { } img) ImGui.Image(img.Handle, new Vector2(102 * s));
                else ImGui.TextDisabled(Loc.T("No picture"));
                ImGui.EndGroup();
            }
            if (_changeCache is not { } pair || pair.A != old.Output || pair.B != shape.Output)
                _changeCache = (old.Output, shape.Output, FeatureLibrary.Changes(old.Output, shape.Output));
            var names = _changeCache.Value.Names;
            Wrapped(Theme.Muted, Loc.F("{0} changed controls", names.Length) + "  " +
                string.Join(", ", names.Select(GroupOf).Distinct().Select(GroupLabel)));
            if (ImGui.SmallButton(Loc.T("Use older version for A/B")))
            {
                old.Name = Short(old.Name, 47) + " · v" + old.Revision;
                _compareVersion = old;
            }
            if (_compareVersion?.Output == old.Output)
                Wrapped(Theme.Accent, Loc.T("Hold A/B to compare with the current preview."));
            MixPanel(old, s);
            ImGui.TreePop();
        }
        ImGui.TreePop();
    }
    private void OpenSave()
    {
        Go(Panel.Presets);
        _focusSave = true;
    }
    private void ShowShape(SculptShape shape)
    {
        _gallerySelection = shape.Id;
        _rename = shape.Name;
        _category = shape.Category;
        _tags = shape.Tags;
        _message = "";
    }
    private long _captureEdit;
    private int _captureRevision;
    private void Capture(SculptShape shape)
    {
        if (!Config.CapturePictures) return;
        _pictureFor = shape;
        _captureEdit = Sculptor.Revision;
        _captureRevision = shape.Revision;
        _pictureIn = 8;
    }
    private void Copy(Func<string> get)
    {
        try
        {
            ImGui.SetClipboardText(get());
            _message = Loc.T("Copied to the clipboard.");
        }
        catch { _message = Loc.T("Clipboard unavailable or shape too large."); }
    }
    private void SaveNew()
    {
        var shape = _saveArea == "" ? Sculptor.Save(_shapeName) : Sculptor.SaveFeature(_shapeName, _saveArea);
        if (shape == null) { _message = ""; return; }
        _message = "";
        ShowShape(shape);
        _collection="";
        Capture(shape);
        _shapeName = "";
        _galleryFilter = "";
        _favShapes = false;
    }
    private void Gallery(float s)
    {
        var library = Sculptor.Library;
        var shapes = library.Shapes;
        PickArea(Loc.T("Save scope"), ref _saveArea, true);
        if (_compareVersion != null && ImGui.SmallButton(Loc.T("Clear version comparison"))) _compareVersion = null;
        if (_focusSave)
        {
            ImGui.SetScrollY(0);
            ImGui.SetKeyboardFocusHere();
            _focusSave = false;
        }
        ImGui.SetNextItemWidth(MathF.Max(100 * s, ImGui.GetContentRegionAvail().X - 120 * s));
        var submit = ImGui.InputTextWithHint("##saveName", Loc.T("New shape name"), ref _shapeName, 72, ImGuiInputTextFlags.EnterReturnsTrue);
        ImGui.SameLine();
        ImGui.BeginDisabled(Sculptor.ShowOriginal || Sculptor.Compare != null);
        if ((ImGui.Button(Loc.T("Save new")) || submit) && !_hideDots) SaveNew();
        ImGui.EndDisabled();
        if (ImGui.SmallButton(Loc.T("Paste a shape")))
        {
            try
            {
                if (Sculptor.ImportCode(ImGui.GetClipboardText() ?? "") is { } added)
                {
                    ShowShape(added);
                    _collection="";
                    _galleryFilter = "";
                    _favShapes = false;
                }
                _message = Sculptor.Note;
            }
            catch { _message = Loc.T("Clipboard unavailable or shape too large."); }
        }
        Tip(Loc.T("Accepts Forma codes, Sculpt+ codes, Customize+ template text and JSON. Imports are saved locally without applying them."));
        ImGui.SameLine();
        if (ImGui.SmallButton(Loc.T("Copy Forma"))) Copy(() => Sculptor.ExportCode(_shapeName));
        Tip(Loc.T("Copies the current layers and their result."));
        if (ImGui.SmallButton(Loc.T("Export Customize+ template"))) Copy(() => Sculptor.ExportTemplate(_shapeName));
        Tip(Loc.T("Copies the current combined result as a Customize+ version 7 template."));
        if (shapes.Count == 0)
        {
            Wrapped(Theme.Muted, Loc.T("Save your first shape here. The gallery belongs to this character."));
            return;
        }
        Theme.Divider();
        ImGui.SetNextItemWidth(MathF.Max(100 * s, ImGui.GetContentRegionAvail().X - 94 * s));
        ImGui.InputTextWithHint("##gallerySearch", Loc.T("Name, category or tag"), ref _galleryFilter, 96);
        ImGui.SameLine();
        if (Icons.Button(FontAwesomeIcon.Star, "filterFavorites", _favShapes ? Theme.Gold : Theme.Faint)) _favShapes = !_favShapes;
        Tip(Loc.T("Favorites"));
        ImGui.SameLine();
        if (Icons.Button(FontAwesomeIcon.Images, "galleryGrid", Config.GalleryGrid ? Theme.Accent : Theme.Faint))
        {
            Config.GalleryGrid = !Config.GalleryGrid;
            _plugin.SaveConfig();
        }
        Tip(Loc.T("Picture grid"));
        var collections = shapes.SelectMany(x=>x.Collections).Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase).ToArray();
        if (!collections.Contains(_collection,StringComparer.OrdinalIgnoreCase)) _collection = "";
        if (collections.Length>0)
        {
            ImGui.SetNextItemWidth(-1);
            if (ImGui.BeginCombo("##collectionFilter",_collection==""?Loc.T("All collections"):_collection))
            {
                if (ImGui.Selectable(Loc.T("All collections"),_collection=="")) _collection="";
                foreach (var label in collections)
                    if (ImGui.Selectable(label+"##collection",label==_collection)) _collection=label;
                ImGui.EndCombo();
            }
        }
        var shown = shapes.Where(x => (_collection=="" || x.Collections.Contains(_collection,StringComparer.OrdinalIgnoreCase)) &&
            (!_favShapes || x.Favorite) &&
            (x.Name + " " + x.Category + " " + x.Tags + " " + AreaTitle(x.Feature ?? "")).Contains(_galleryFilter, StringComparison.OrdinalIgnoreCase)).OrderByDescending(x => x.Favorite)
            .ThenByDescending(x => x.SavedUtc).ToArray();
        if (shown.Length == 0) Wrapped(Theme.Muted, Loc.T("No matching presets."));
        var grid = Config.GalleryGrid;
        var large = grid ? 204 : 70;
        ImGui.BeginChild("##gallery", new Vector2(0, MathF.Min(266, MathF.Max(large, shown.Length * large)) * s), false);
        float fullWidth = ImGui.GetContentRegionAvail().X;
        int cols = grid ? Math.Max(2, (int)(fullWidth / (121 * s))) : 1;
        float width = Math.Max(1, (fullWidth - (cols - 1) * 6 * s) / cols);
        float edge = grid ? Math.Max(1, width - 8 * s) : 52 * s;
        int cell = 0;
        foreach (var shape in shown)
        {
            if (cell++ % cols != 0) ImGui.SameLine(0, 6 * s);
            ImGui.PushID(shape.Id.ToString("N"));
            var p = ImGui.GetCursorScreenPos();
            var size = new Vector2(width, grid ? edge + 49 * s : 60 * s);
            var active = _gallerySelection == shape.Id;
            if (ImGui.InvisibleButton("##tile", size)) ShowShape(shape);
            if (!ImGui.IsItemVisible()) { ImGui.PopID(); continue; }
            var draw = ImGui.GetWindowDrawList();
            draw.AddRectFilled(p, p + size, Theme.U32(ImGui.IsItemHovered() ? Theme.Hover : Theme.Card), 8 * s);
            if (active) draw.AddRect(p, p + size, Theme.U32(Theme.Accent), 8 * s, ImDrawFlags.None, 1.3f * s);
            var img = p + new Vector2(4 * s);
            if (_plugin.Pictures.Get(shape) is { } wrap)
            {
                draw.AddImageRounded(wrap.Handle, img, img + new Vector2(edge), Vector2.Zero, Vector2.One, 0xFFFFFFFF, 6 * s);
                if (ImGui.IsItemHovered() && ImGui.GetIO().MousePos.X < img.X + edge)
                {
                    ImGui.BeginTooltip();
                    ImGui.Image(wrap.Handle, new Vector2(220 * s));
                    ImGui.TextUnformatted(shape.Name);
                    ImGui.EndTooltip();
                }
            }
            else
            {
                var middle = img + new Vector2(edge / 2);
                draw.AddCircleFilled(middle, 21 * s, Theme.U32(Theme.Accent, .13f));
                Icons.Draw(draw, middle - new Vector2(8 * s), Theme.U32(Theme.Accent), shape.Document == "" ? FontAwesomeIcon.FileImport : FontAwesomeIcon.LayerGroup);
            }
            draw.PushClipRect(p, p + size, true);
            var title = (shape.Favorite ? "*  " : "") + (shape.Feature == null ? "" : AreaTitle(shape.Feature) + " · ") + shape.Name;
            var namePos = p + (grid ? new Vector2(7 * s, edge + 7 * s) : new Vector2(66, 9) * s);
            draw.AddText(namePos, Theme.U32(active ? Theme.Accent : Theme.Text), title);
            var tag = (shape.Id == library.Compare ? "A/B  ·  " : "") + (shape.Id == library.Worn ? Loc.T("Worn") + "  ·  " : "");
            draw.AddText(namePos + new Vector2(0, grid ? 19 : 23) * s, Theme.U32(Theme.Muted), tag + "v" + shape.Revision + "  ·  " + shape.SavedUtc.ToLocalTime().ToString("d") + "  " + shape.Category);
            draw.PopClipRect();
            ImGui.PopID();
        }
        ImGui.EndChild();
        var selected = shapes.FirstOrDefault(x => x.Id == _gallerySelection);
        if (selected == null || !shown.Contains(selected)) return;
        Icons.Section(Short(selected.Name, 38));
        var isWorn = library.Worn == selected.Id;
        if (Icons.Button(FontAwesomeIcon.Star, "favShape", selected.Favorite ? Theme.Gold : Theme.Faint))
        {
            selected.Favorite = !selected.Favorite;
            if (!Sculptor.TryStore(Sculptor.Store.Save)) selected.Favorite = !selected.Favorite;
        }
        ImGui.SameLine();
        if (selected.Feature == null)
        {
            if (ImGui.Button(Loc.T("Load") + "##shape")) { _message = ""; Sculptor.Load(selected); }
            Tip(Loc.T("Replace the editor layers. Undo brings them back."));
            ImGui.SameLine();
            if (ImGui.Button(Loc.T("Combine") + "##shape")) { _message = ""; Sculptor.Load(selected, true); }
            Tip(Loc.T("Add its layers to the current document."));
        }
        else if (ImGui.Button(Loc.T("Apply feature") + "##shape")) { _message = ""; Sculptor.Load(selected); }
        ImGui.SameLine();
        if (ImGui.Button((library.Compare == selected.Id ? "A/B ×" : "A/B") + "##choose"))
        {
            var old = library.Compare;
            _compareVersion = null;
            library.Compare = old == selected.Id ? null : selected.Id;
            if (!Sculptor.TryStore(Sculptor.Store.Save)) library.Compare = old;
        }
        Tip(Loc.T("Choose this preset for the A/B button in the toolbar."));
        ProfileTools(selected,collections,s);
        MixPanel(selected, s);
        VersionComparison(selected, s);
        var compatibility = Sculptor.Compatibility(selected);
        if (compatibility.MissingBones.Length > 0)
        {
            Wrapped(Theme.Warn, Loc.F("{0} bones unavailable. They stay in the preset and are skipped in preview.", compatibility.MissingBones.Length));
            Tip(string.Join(", ", compatibility.MissingBones.Take(20)) + (compatibility.MissingBones.Length > 20 ? " …" : ""));
        }
        if (compatibility.MissingSliders.Length > 0)
            Wrapped(Theme.Warn, Loc.T("Sliders without matching bones") + " · " + string.Join(", ", compatibility.MissingSliders.Select(SliderLabel)));
        ConversionPanel(selected, compatibility);
        if (ImGui.SmallButton(Loc.T("Save as next version")) && !_hideDots && Sculptor.Save(selected.Name, selected) is { } next)
        {
            _message = "";
            Capture(next);
        }
        if (ImGui.SmallButton(Loc.T("Copy preset"))) Copy(() => Sculptor.ExportCode(selected));
        ImGui.SameLine();
        if (ImGui.SmallButton(Loc.T("Copy preset for Customize+"))) Copy(() => ShapeCodec.Template(selected.Name, ShapeCodec.ParseObject(selected.Output)));
        DrawTemplateTransfer(selected, s);
        if (ImGui.TreeNode(Loc.T("Details and versions")))
        {
            ImGui.SetNextItemWidth(200 * s);
            ImGui.InputText(Loc.T("Name") + "##shape", ref _rename, 72);
            ImGui.SetNextItemWidth(200 * s);
            ImGui.InputText(Loc.T("Category") + "##shape", ref _category, 54);
            ImGui.SetNextItemWidth(200 * s);
            ImGui.InputText(Loc.T("Tags") + "##shape", ref _tags, 128);
            if (ImGui.Button(Loc.T("Apply") + "##meta"))
            {
                var name = ShapeCodec.CleanName(_rename);
                if (shapes.Any(x => x != selected && x.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) _message = Loc.T("That name is already in use.");
                else
                {
                    var before = (selected.Name, selected.Category, selected.Tags);
                    (selected.Name, selected.Category, selected.Tags) = (name, _category.Trim(), _tags.Trim());
                    if (!Sculptor.TryStore(Sculptor.Store.Save)) (selected.Name, selected.Category, selected.Tags) = before;
                    else ShowShape(selected);
                }
            }
            foreach (var version in selected.Versions)
            {
                if (ImGui.Selectable($"v{version.Revision}  ·  {version.Utc.ToLocalTime():g}   " + Loc.T("Load") + "##version" + version.Revision))
                    Sculptor.Load(FeatureLibrary.Older(selected, version));
                Tip(Loc.T("Load this version into the editor. The saved version stays unchanged."));
            }
            if (ImGui.SmallButton(Loc.T("Delete preset"))) ImGui.OpenPopup("##removePreset");
            if (ImGui.BeginPopup("##removePreset"))
            {
                Wrapped(Theme.Warn, Loc.F("Delete {0} and its versions?", selected.Name));
                if (ImGui.Button(Loc.T("Delete") + "##confirmShape"))
                {
                    Sculptor.Delete(selected);
                    _gallerySelection = null;
                    ImGui.CloseCurrentPopup();
                }
                ImGui.EndPopup();
            }
            ImGui.TreePop();
        }
        if (ImGui.TreeNode(Loc.T("Wear outside the editor")))
        {
            Wrapped(Theme.Warn, Loc.T("When enabled, Forma reapplies this preset on login for this character. It uses a temporary profile. /forma reset switches it off."));
            if (isWorn)
            {
                if (ImGui.Button(Loc.T("Take off"))) Sculptor.TakeShapeOff();
            }
            else if (ImGui.Button(Loc.T("Wear on login")))
            {
                if (Sculptor.Wear(selected)) _message = Loc.T("This preset will stay on after closing the editor.");
            }
            ImGui.TreePop();
        }
    }
}
