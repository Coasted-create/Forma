using System.Diagnostics;
using System.Numerics;
using Forma.Model;

namespace Forma;

/// <summary>Capture model names and masks on the framework thread. Workers only see file data.</summary>
internal sealed class LiveSurface(Plugin plugin)
{
    internal sealed record Result(SurfacePicker Picker, int Models, int Failed, Dictionary<string, Vector3> Anchors, double LoadMs)
    {
        internal int Unfitted { get; init; }
        internal IReadOnlyDictionary<string, float>? FaceWeights { get; init; }
        internal IReadOnlyDictionary<string, float>? TailWeights { get; init; }
        internal string[] BodyFamilies { get; init; } = [];
        internal string[] SkinFamilies { get; init; } = [];
    }
    private Task<Result>? _pending;
    private CancellationTokenSource? _cancel;
    private (int Slot, string Path, uint Attributes, uint Shapes, ushort Wearer, ushort EquipmentRace)[]? _signature;
    private string? _fitPath;
    private Dalamud.Plugin.Ipc.ICallGateSubscriber<string, string>? _resolve;
    private long _nextCheck;
    internal bool WantMaterials { get; set; }
    internal IReadOnlyList<LiveModel>? Materials { get; private set; }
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
        Materials = null;
        _nextCheck = 0;
        Current = null;
        _cancel = null;
        Fallback = false;
        Problem = "";
    }
    public bool Refresh(nint address, long now, IReadOnlyDictionary<string, LiveBone> bones)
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
        var models = LiveModels.Read(address, out _, WantMaterials);
        if (models == null || models.Count == 0)
        {
            Clear();
            _nextCheck = now + 500;
            Problem = Loc.T("Waiting for the character model.");
            return false;
        }
        var signature = models.Select(m => (m.Slot, m.Path, m.Attributes, m.Shapes, m.Wearer, m.EquipmentRace)).ToArray();
        var fitPath = models.Any(NeedsFit) ? ResolveFit() : EquipmentFit.GamePath;
        if (_signature?.SequenceEqual(signature) == true && _fitPath == fitPath)
        {
            if (!WantMaterials) Materials = null;
            else if (!SameMaterials(Materials, models)) Materials = models;
            return false;
        }
        var changed = _signature != null;
        Clear();
        _nextCheck = now + 1200;
        _signature = signature;
        Materials = WantMaterials ? models : null;
        _fitPath = fitPath;
        var parents = bones.ToDictionary(pair => pair.Key, pair => pair.Value.Parent, StringComparer.Ordinal);
        _cancel = new CancellationTokenSource();
        var token = _cancel.Token;
        _pending = Task.Run(() => Decode(models, path => plugin.Data.GetFile(path)?.Data, token, parents, fitPath), token);
        return changed;
    }
    internal static bool SameMaterials(IReadOnlyList<LiveModel>? previous, IReadOnlyList<LiveModel> models)
    {
        if (previous == null || previous.Count != models.Count) return false;
        for (int i = 0; i < models.Count; i++)
        {
            var a = previous[i].Materials;
            var b = models[i].Materials;
            if (a.Length != b.Length) return false;
            for (int j = 0; j < a.Length; j++)
            {
                if (a[j]?.Path != b[j]?.Path || a[j] is { } x && b[j] is { } y && !x.Textures.SequenceEqual(y.Textures)) return false;
            }
        }
        return true;
    }

    private string ResolveFit()
    {
        try
        {
            _resolve ??= plugin.PluginInterface.GetIpcSubscriber<string, string>("Penumbra.ResolvePlayerPath.V5");
            if (_resolve.HasFunction && _resolve.InvokeFunc(EquipmentFit.GamePath) is { Length: > 0 } path)
                return LiveModels.Clean(path);
        }
        catch (Exception) { _resolve = null; }
        return EquipmentFit.GamePath;
    }
    private static bool NeedsFit(LiveModel model)
        => model.Wearer != 0 && model.EquipmentRace != 0 && model.EquipmentRace != model.Wearer && !model.IsBodyProxy;

    internal static Result Decode(IReadOnlyList<LiveModel> models, Func<string, byte[]?> game, CancellationToken cancel,
        IReadOnlyDictionary<string, string?>? parents = null, string fitPath = EquipmentFit.GamePath)
    {
        var clock = Stopwatch.StartNew();
        var picker = new SurfacePicker();
        var body = new HashSet<string>();
        var skin = new HashSet<string>();
        var loaded = 0;
        var failed = 0;
        int remaining = ModelSource.PerCharacter;
        EquipmentFit? LoadFit(string path, ushort wearer)
        {
            try { return EquipmentFit.Read(ModelSource.ReadFit(path, game), wearer); }
            catch (Exception e) when (e is not OperationCanceledException) { return null; }
        }
        cancel.ThrowIfCancellationRequested();
        var wearer = models.FirstOrDefault(NeedsFit)?.Wearer ?? 0;
        var fit = wearer == 0 ? null : LoadFit(fitPath, wearer);
        if (wearer != 0 && fit == null && fitPath != EquipmentFit.GamePath) fit = LoadFit(EquipmentFit.GamePath, wearer);
        var anchors = new Dictionary<string, (float Weight, Vector3 Point)>(StringComparer.Ordinal);
        var faceWeights = new Dictionary<string, float>(StringComparer.Ordinal);
        var tailWeights = new Dictionary<string, float>(StringComparer.Ordinal);
        // Keep the face and body usable even if a high-poly hair or accessory exceeds the budget.
        foreach (var model in models.Where(m => !m.IsBodyProxy).OrderBy(m => m.Part switch { "face" => 0, "body" => 1, "hair" => 3, _ => 2 }))
        {
            cancel.ThrowIfCancellationRequested();
            try
            {
                var kind = model.Part;
                var data = ModelSource.Read(model.Path, game, remaining);
                if (data == null) { failed++; continue; }
                remaining -= data.Length;
                var file = MdlFile.Read(data);
                if (kind == "body" && model.Slot is 1 or 2 or 3 or 4 or 13 or 14)
                {
                    // Local paths can contain private information. Only retain known
                    // family labels. Skin materials are shared and are weaker evidence.
                    body.UnionWith(BodyMods.In(model.Path));
                    skin.UnionWith(BodyMods.InAll(file.Materials));
                }
                var count = picker.MeshCount;
                foreach (var mesh in ModelDecode.DecodeLod0(file, model.Attributes, model.Shapes))
                {
                    cancel.ThrowIfCancellationRequested();
                    if (kind == "face" && mesh.MaterialIndex >= 0 && mesh.MaterialIndex < file.Materials.Count &&
                        file.Materials[mesh.MaterialIndex].Contains("_etc_", StringComparison.OrdinalIgnoreCase)) continue;
                    if (model.Wearer == wearer && NeedsFit(model)) fit?.Apply(mesh, model.EquipmentRace, parents);
                    if (!picker.Add(mesh, kind, model.Slot)) continue;
                    var slots = mesh.Weights.Length / mesh.VertexCount;
                    var tailNames = mesh.BoneNames.Select(TailChain.Named).ToArray();
                    // Attribute masks and active shape keys can hide whole ranges of
                    // vertices. Use only visible corners to locate the on-skin handles.
                    var areas = kind == "face" ? SurfaceAreas(mesh) : null;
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
                            if (w > 0 && b < tailNames.Length && tailNames[b])
                            {
                                var key = mesh.BoneNames[b];
                                tailWeights[key] = Math.Max(tailWeights.GetValueOrDefault(key), w);
                            }
                            if (kind == "face" && w > 0 && b < mesh.BoneNames.Length)
                            {
                                var key = mesh.BoneNames[b];
                                faceWeights[key] = Math.Max(faceWeights.GetValueOrDefault(key), w);
                            }
                            if (w < .05f || b >= mesh.BoneNames.Length) continue;
                            var name = mesh.BoneNames[b];
                            var prior = anchors.GetValueOrDefault(name);
                            float importance = w * w;
                            if (areas != null && AnatomyGroups.IsFeature(name))
                            {
                                importance *= areas[i];
                                // A jaw also drives the inside of the mouth. Place its
                                // handle on the front of the chin in the bind pose (+Z).
                                if (name is "j_f_dago" or "j_ago")
                                {
                                    var front = Math.Clamp(v.Z * 10, .01f, 4);
                                    importance *= front * front * front * w * w;
                                }
                            }
                            anchors[name] = (prior.Weight + importance, prior.Point + v * importance);
                        }
                    }
                }
                if (count == picker.MeshCount) failed++;
                else loaded++;
            }
            catch (Exception e) when (e is not OperationCanceledException) { failed++; }
        }
        return new(picker, loaded, failed, anchors.Where(x => x.Value.Weight > .5f)
            .ToDictionary(x => x.Key, x => x.Value.Point / x.Value.Weight), clock.Elapsed.TotalMilliseconds)
        {
            BodyFamilies = body.Order().ToArray(),
            FaceWeights = faceWeights.Count > 0 ? faceWeights : null,
            TailWeights = tailWeights.Count > 0 ? tailWeights : null,
            SkinFamilies = skin.Order().ToArray(),
            Unfitted = models.Count(m => NeedsFit(m) && (m.Wearer != wearer || fit?.Supports(m.EquipmentRace) != true))
        };
    }
    // Give each corner a third of its triangle's area in mm². A dense modded
    // detail (teeth, eye highlights) must not pull the skin anchor off target
    // simply because it has more vertices than the underlying skin.
    private static float[] SurfaceAreas(DecodedMesh mesh)
    {
        var areas = new float[mesh.VertexCount];
        Vector3 Point(int index) => new(mesh.Positions.AsSpan(index * 3, 3));
        for (int i = 0; i < mesh.Indices.Length; i += 3)
        {
            int a = mesh.Indices[i], b = mesh.Indices[i + 1], c = mesh.Indices[i + 2];
            var area = Vector3.Cross(Point(b) - Point(a), Point(c) - Point(a)).Length() * (1_000_000f / 6);
            areas[a] += area;
            areas[b] += area;
            areas[c] += area;
        }
        return areas;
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
