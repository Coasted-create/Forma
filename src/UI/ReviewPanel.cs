using Dalamud.Bindings.ImGui;

namespace Forma;

public sealed partial class SculptWindow
{
    private string? _scanTicket,_scanLease;
    private Task<ContactReport>? _scanTask;
    private CancellationTokenSource? _scanCancel;
    private ExpressionSample? _sample;
    private long _scanRevision, _sampleRevision, _sampleUntil, _nextReview;
    private SurfacePicker? _reviewModel;
    private ShapeSummary? _review;
    private SectionWidths[]? _pinnedWidths;
    private string? _reviewError;

    private void ClearReview()
    {
        Sculptor.CompleteInspection(_scanTicket,null);
        _scanTicket=_scanLease=null;
        _scanCancel?.Cancel();
        _scanCancel?.Dispose();
        if (_scanTask != null)
            _ = _scanTask.ContinueWith(static t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
        _scanTask = null;
        _scanCancel = null;
        _sample = null;
        _review = null;
        _pinnedWidths = null;
        _reviewModel = null;
        _reviewError = null;
        Sculptor.LastScan = null;
        Sculptor.LastExpression = null;
    }

    private void ScanContacts(SurfacePicker picker,string? ticket=null)
    {
        if (_scanTask != null) return;
        _scanTicket=ticket;
        _scanLease=Sculptor.ClosetToken;
        _scanRevision = Sculptor.Revision;
        _reviewModel = picker;
        _reviewError = null;
        Sculptor.LastScan = null;
        var bones = Sculptor.Live.ToDictionary();
        var rest = Sculptor.Rest.ToDictionary();
        _scanCancel = new();
        var token = _scanCancel.Token;
        _scanTask = Task.Run(() =>
        {
            var meshes = picker.StudioMeshes();
            Bench.PoseMeshes(meshes, rest, bones, false, false, token);
            return IntersectionReview.Scan(meshes, token) with { WidthsMm = ProjectionReview.Measure(meshes, bones, rest, token) };
        }, token);
    }

    private void ReviewTick()
    {
        if (_reviewModel != null && (_reviewModel != _surface.Current?.Picker ||
            (_scanTask!=null || Sculptor.LastScan!=null) && _scanLease!=Sculptor.ClosetToken))
        { ClearReview(); return; }
        if(_scanTask==null && Sculptor.PendingInspection is { } request && _surface.Current is { } source)
            ScanContacts(source.Picker,request);
        if (_scanTask is { IsCompleted: true } scan)
        {
            Sculptor.CompleteInspection(_scanTicket,scan.IsCompletedSuccessfully?scan.Result:null);
            _scanTicket=null;
            if (scan.IsCompletedSuccessfully) Sculptor.LastScan = (_scanRevision, scan.Result);
            else { _ = scan.Exception; _reviewError = Loc.T("The mesh scan could not finish."); }
            _scanTask = null;
            _scanCancel?.Dispose();
            _scanCancel = null;
        }
        if (_sample == null) return;
        if (_sampleRevision != Sculptor.Revision || Sculptor.Compare != null || Sculptor.ShowOriginal)
        { _sample = null; return; }
        _sample.Measure(_skin);
        if (LastDraw >= _sampleUntil)
        {
            Sculptor.LastExpression = (_sampleRevision, _sample.Result());
            _sample = null;
        }
    }

    private void ReviewPanel()
    {
        if (!ImGui.CollapsingHeader(Loc.T("Character review"), ImGuiTreeNodeFlags.DefaultOpen)) return;
        if (_review == null || LastDraw >= _nextReview)
        {
            _review = Sculptor.AnalyzeShape();
            _nextReview = LastDraw + 500;
        }
        var report = _review;
        Wrapped(Theme.Muted, Loc.F("{0} changed controls · {1} mirrored pairs checked", report.ControlsChanged, report.PairsMeasured));
        Show(Loc.T("Near limits"), report.NearLimits);
        Show(Loc.T("Asymmetric adjustments"), report.AsymmetricPairs);
        Show(Loc.T("Three or more layers"), report.Stacked);
        if (ImGui.TreeNode(Loc.T("Current joint distances")))
        {
            foreach (var span in report.SpansMm)
                ImGui.TextUnformatted(Measurement(span.Key) + $"  {span.Value:0.0} mm");
            ImGui.TreePop();
        }
        bool ready = !Sculptor.PreviewPending && Sculptor.Compare == null && !Sculptor.ShowOriginal;
        ImGui.BeginDisabled(!ready || _scanTask != null || _surface.Current == null || !Sculptor.ByRestPose);
        if (ImGui.Button(_scanTask == null ? Loc.T("Scan for intersections") : Loc.T("Scanning…")) && _surface.Current is { } surface)
            ScanContacts(surface.Picker);
        ImGui.EndDisabled();
        Wrapped(Theme.Faint, Loc.T("One pose, separate meshes only. Hair, seams and clothing can overlap intentionally."));
        if (_reviewError != null) Wrapped(Theme.Warn, _reviewError);
        if (Sculptor.LastScan is { } scan && scan.Revision == Sculptor.Revision)
        {
            Wrapped(Theme.Muted, Loc.F("{0} meshes · {1} triangle pairs tested", scan.Result.Meshes, scan.Result.Checks));
            foreach (var contact in scan.Result.Regions)
            {
                string area=contact.Area switch
                {
                    "hips"=>Loc.T("Hips"),"waist"=>Loc.T("Waist"),"thighs"=>Loc.T("Thighs"),
                    "tail"=>Loc.T("Tail"),_=>Loc.T("Chest")
                };
                Wrapped(Theme.Warn,Loc.F("{0} · gear slot {1} · {2} crossings",area,contact.Slot+1,contact.Crossings));
            }
            foreach (var pair in scan.Result.Pairs)
                ImGui.TextColored(Theme.Warn, $"{PartName(pair.First)} / {PartName(pair.Second)}  ·  {pair.Crossings}");
            if (scan.Result.Limited) Wrapped(Theme.Warn, Loc.T("Partial scan. The processing limit was reached."));
            if (scan.Result.WidthsMm.Length > 0)
            {
                Icons.Section(Loc.T("Silhouette widths"));
                Wrapped(Theme.Muted, Loc.T("Front · left 45° · side · right 45° in mm. Each row spans the whole mesh at that height, including clothing and arms. Keep the same pose."));
                foreach (var row in scan.Result.WidthsMm)
                {
                    var older = _pinnedWidths?.FirstOrDefault(x => x.Region == row.Region);
                    var title = row.Region == "waist" ? Loc.T("Waist") : row.Region == "hips" ? Loc.T("Hips") : GroupLabel(row.Region);
                    ImGui.TextUnformatted($"{title}   {row.Front:0.0}  /  {row.Left45:0.0}  /  {row.Side:0.0}  /  {row.Right45:0.0}");
                    if (older != null)
                        ImGui.TextColored(Theme.Accent, $"Δ   {row.Front-older.Front:+0.0;-0.0;0}  /  {row.Left45-older.Left45:+0.0;-0.0;0}  /  {row.Side-older.Side:+0.0;-0.0;0}  /  {row.Right45-older.Right45:+0.0;-0.0;0}");
                }
                if (ImGui.SmallButton(_pinnedWidths == null ? Loc.T("Pin widths for next scan") : Loc.T("Clear pinned widths")))
                    _pinnedWidths = _pinnedWidths == null ? scan.Result.WidthsMm : null;
            }
        }
        ImGui.BeginDisabled(_sample != null || !Config.SkinDots || _skin.Count == 0 || !ready);
        if (ImGui.Button(_sample != null ? Loc.T("Measuring…") : Loc.T("Measure expression for 6 s")))
        {
            _sample = new();
            _sampleRevision = Sculptor.Revision;
            _sampleUntil = LastDraw + 6000;
            _reviewModel = _surface.Current?.Picker;
            Sculptor.LastExpression = null;
        }
        ImGui.EndDisabled();
        Wrapped(Theme.Faint, Loc.T("Enable skin dots and unfreeze. Blink or try an expression below. Ranges measure distances between skin anchors."));
        if (Sculptor.LastExpression is { } expr && expr.Revision == Sculptor.Revision)
        {
            if (expr.Result.Samples == 0) Wrapped(Theme.Warn, Loc.T("No matching skin anchors."));
            else foreach (var (key, span) in expr.Result.RangesMm)
                ImGui.TextUnformatted($"{Measurement(key)}  {span[0]:0.00} – {span[1]:0.00} mm");
        }

        static void Show(string name, string[] items)
        {
            if (items.Length > 0) Wrapped(Theme.Warn, name + " · " + string.Join(", ", items));
        }
        static string PartName(string key) => key switch
        {
            "face" => Loc.T("Face"), "body" => Loc.T("Body"), "hair" => Loc.T("Hair"), _ => Loc.T("Accessories")
        };
        static string Measurement(string key) => key switch
        {
            "mouthWidth" or "mouth" => Loc.T("Mouth width"), "leftLids" => Loc.T("Left eyelids"), "rightLids" => Loc.T("Right eyelids"),
            "leftLips" => Loc.T("Lips left"), "rightLips" => Loc.T("Lips right"), "shoulders" => Loc.T("Shoulders"),
            "hips" => Loc.T("Hips"), "leftThigh" => Loc.T("Left thigh"), "rightThigh" => Loc.T("Right thigh"),
            "trunk" => Loc.T("Torso"), _ => GroupLabel(key)
        };
    }
}
