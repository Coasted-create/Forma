using System.Numerics;

namespace Forma;

/// <summary>One worker per active studio, no frame queue. The draw thread snapshots
/// joints and uploads completed pixels synchronously before those pixels are reused.</summary>
internal sealed class BodyStudioFeed(SurfacePicker source,
    IReadOnlyDictionary<string, (Vector3 Position, Quaternion Rotation)> rest,
    Func<CancellationToken, StudioMaterials>? load = null) : IDisposable
{
    private readonly CancellationTokenSource _stop = new();
    private readonly BodyStudioRenderer _renderer = new(source, load);
    private readonly Dictionary<string, (Vector3 Position, Quaternion Rotation)> _rest = new(rest);
    private readonly Dictionary<string, LiveBone> _snapshot = new(StringComparer.Ordinal);
    private Task<StudioImage>? _pending;
    private BodyStudioView? _request;
    private long _next;

    internal SurfacePicker Source { get; } = source;
    internal bool Busy => _pending != null;

    internal void Update(BodyStudioView view, IReadOnlyDictionary<string, LiveBone> live, long now,
        Action<StudioImage> upload)
    {
        if (_pending is { IsCompleted: false }) return;
        if (_pending is { } finished)
        {
            _pending = null;
            var image = finished.GetAwaiter().GetResult();
            if (_request?.FitId == view.FitId) upload(image);
        }
        bool newView = _request != view;
        if (!newView)
        {
            if (now < _next) return;
            _next = now + 83;
            if (live.Count == _snapshot.Count && live.All(p => _snapshot.TryGetValue(p.Key, out var old)
                && old.Model == p.Value.Model && old.ModelRotation == p.Value.ModelRotation &&
                old.ModelScale == p.Value.ModelScale && old.Parent == p.Value.Parent)) return;
        }
        if (newView && _request != null && now < _next - 50) return;
        _next = now + 83;
        _request = view;
        _snapshot.Clear();
        foreach (var (key, bone) in live) _snapshot.Add(key, bone);
        var token = _stop.Token;
        _pending = Task.Run(() => _renderer.Render(view, _snapshot, _rest, token), token);
    }

    public void Dispose()
    {
        _stop.Cancel();
        _stop.Dispose();
        if (_pending is { } task)
            _ = task.ContinueWith(static t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
    }
}
