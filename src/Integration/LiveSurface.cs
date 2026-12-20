using System.Diagnostics;
using System.Numerics;
using Forma.Model;

namespace Forma;

/// <summary>Capture model names and masks on the framework thread. Workers only see file data.</summary>
internal sealed class LiveSurface(Plugin plugin)
{
    internal sealed record Result(SurfacePicker Picker, int Models, int Failed, Dictionary<string, Vector3> Anchors, double LoadMs);
    private Task<Result>? _pending;
    private CancellationTokenSource? _cancel;
    private (int Slot, string Path, uint Attributes, uint Shapes)[]? _signature;
    private long _nextCheck;
    public Result? Current { get; private set; }
    public bool Loading => _pending != null;
    public string Problem { get; private set; } = "";
    public double QueryMs { get; private set; }
    public bool Fallback { get; set; }
    public void Clear()
    {
        _cancel?.Cancel();
        _cancel?.Dispose();
        _pending = null;
        _signature = null;
        _nextCheck = 0;
        Current = null;
        _cancel = null;
        Fallback = false;
        Problem = "";
    }
    public bool Refresh(nint address, long now)
    {
        if (_pending?.IsCompleted == true)
        {
            var task = _pending;
            _pending = null;
            if (task.IsCompletedSuccessfully)
            {
                Current = task.Result;
                if (Current.Picker.MeshCount == 0) Problem = Loc.T("This model has no usable skin weights.");
            }
            else
            {
                _ = task.Exception;
                Problem = Loc.T("Model files unavailable. Using anatomical points.");
            }
        }
        if (now < _nextCheck || address == 0) return false;
        _nextCheck = now + 1200;
        var models = LiveModels.Read(address, out _, false);
        if (models == null || models.Count == 0)
        {
            Clear();
            _nextCheck = now + 500;
            Problem = Loc.T("Waiting for the character model.");
            return false;
        }
        var signature = models.Select(m => (m.Slot, m.Path, m.Attributes, m.Shapes)).ToArray();
        if (_signature?.SequenceEqual(signature) == true) return false;
        var changed = _signature != null;
        Clear();
        _nextCheck = now + 1200;
        _signature = signature;
        _cancel = new CancellationTokenSource();
        var token = _cancel.Token;
        _pending = Task.Run(() => Decode(models, path => plugin.Data.GetFile(path)?.Data, token), token);
        return changed;
    }
    internal static Result Decode(IReadOnlyList<LiveModel> models, Func<string, byte[]?> game, CancellationToken cancel)
    {
        var clock = Stopwatch.StartNew();
        var picker = new SurfacePicker();
        var loaded = 0;
        var failed = 0;
        int remaining = ModelSource.PerCharacter;
        var anchors = new Dictionary<string, (float Weight, Vector3 Point)>(StringComparer.Ordinal);
        // Keep the face and body usable even if a high-poly hair or accessory exceeds the budget.
        foreach (var model in models.OrderBy(m => Part(m.Path) switch { "face" => 0, "body" => 1, "hair" => 3, _ => 2 }))
        {
            cancel.ThrowIfCancellationRequested();
            try
            {
                var kind = Part(model.Path);
                var data = ModelSource.Read(model.Path, game, remaining);
                if (data == null) { failed++; continue; }
                remaining -= data.Length;
                var file = MdlFile.Read(data);
                var count = picker.MeshCount;
                foreach (var mesh in ModelDecode.DecodeLod0(file, model.Attributes, model.Shapes))
                {
                    cancel.ThrowIfCancellationRequested();
                    if (kind == "face" && mesh.MaterialIndex >= 0 && mesh.MaterialIndex < file.Materials.Count &&
                        file.Materials[mesh.MaterialIndex].Contains("_etc_", StringComparison.OrdinalIgnoreCase)) continue;
                    if (!picker.Add(mesh, kind)) continue;
                    var slots = mesh.Weights.Length / mesh.VertexCount;
                    // Attribute masks and active shape keys can hide whole ranges of
                    // vertices. Use only visible corners to locate the on-skin handles.
                    var used = new bool[mesh.VertexCount];
                    foreach (var i in mesh.Indices)
                    {
                        if (used[i]) continue;
                        used[i] = true;
                        var v = new Vector3(mesh.Positions.AsSpan(i * 3, 3));
                        for (var j = i * slots; j < (i + 1) * slots; j++)
                        {
                            var w = mesh.Weights[j];
                            var b = mesh.BoneIndices[j];
                            if (w < .05f || b >= mesh.BoneNames.Length) continue;
                            var name = mesh.BoneNames[b];
                            var prior = anchors.GetValueOrDefault(name);
                            anchors[name] = (prior.Weight + w * w, prior.Point + v * (w * w));
                        }
                    }
                }
                if (count == picker.MeshCount) failed++;
                else loaded++;
            }
            catch (Exception e) when (e is not OperationCanceledException) { failed++; }
        }
        return new(picker, loaded, failed, anchors.Where(x => x.Value.Weight > .5f)
            .ToDictionary(x => x.Key, x => x.Value.Point / x.Value.Weight), clock.Elapsed.TotalMilliseconds);
    }
    private static string Part(string file)
    {
        var path = file.Replace('\\', '/').ToLowerInvariant();
        if (path.Contains("/face/") || path.EndsWith("_fac.mdl", StringComparison.Ordinal)) return "face";
        if (path.Contains("/hair/") || path.EndsWith("_hir.mdl", StringComparison.Ordinal)) return "hair";
        return path.Contains("/equipment/") || path.Contains("/body/") || path.Contains("/tail/") ? "body" : "extra";
    }
    public List<SurfaceHit> Pick(SurfaceRay ray, Sculptor editor)
    {
        if (Current == null || !editor.ByRestPose) return [];
        var start = Stopwatch.GetTimestamp();
        var hits = Current.Picker.Pick(ray, editor.Rest, editor.Live);
        QueryMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        return hits;
    }
}
