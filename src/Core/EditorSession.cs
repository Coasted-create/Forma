using System.Diagnostics;
using System.Numerics;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Forma;

internal sealed record RigFrame(Dictionary<string, LiveBone> Bones, Quaternion RootRotation, Vector3 RootScale,
    Dictionary<string, (Vector3 Position, Quaternion Rotation)> Rest);

/// <summary>Isolates the source of a rig, its temporary preview and its optional camera/animation effects.</summary>
internal interface IEditorEnvironment
{
    IScalingProvider Scaling { get; }
    string StorageRoot { get; }
    RigFrame ReadRig(LocalActor actor);
    void Hold(LocalActor actor, float speed);
    void Release();
    void SaveSettings();
    void Report(Exception error);
}

public sealed partial class Sculptor
{
    private readonly IEditorEnvironment _environment;
    private readonly TemporaryProfileManager _preview;
    private IScalingProvider Provider => _environment.Scaling;
    private LocalActor? _actor;
    private PresetRepository? _store;
    private bool _dirty, _unsaved, _showOriginal, _held, _suspendWear, _disposed;
    private SculptShape? _compare;
    private long _nextSend, _nextCheck, _nextSave, _nextBackup, _nextRetry, _moveUntil;
    private string? _lastOutput;
    private string _kept = "";
    private bool _wearing;
    private Guid? _lastWorn;
    public bool Active { get; private set; }
    internal LocalActor? Local => Provider.Local;
    public bool Available => Provider.Ready;
    public bool Paused => _preview.Paused;
    public bool CleanupPending => _preview.Owned.HasValue && !Active && !_wearing;
    public int SentCount => _preview.Writes;
    public double SendMs { get; private set; }
    public long SavedAt { get; private set; }
    private bool _storageError;
    public string StorageError => _storageError ? Loc.T("Could not read or save Forma data. The previous file is retained.") : "";
    public nint Address => Active && Provider.Local == _actor ? _actor?.Address ?? 0 : 0;
    internal LocalActor? Actor => _actor;
    internal PresetRepository Store => _store ?? throw new InvalidOperationException("No local character.");
    internal CharacterLibrary Library => Store.Data;
    internal bool StorageReady => _store != null && Provider.Local is { IsLocal: true } local && local.ContentId == _store.ContentId;
    internal TemporaryProfileManager Preview => _preview;
    public bool Frozen
    {
        get => Config.Frozen;
        set { Config.Frozen = value; _moveUntil = 0; _environment.SaveSettings(); }
    }
    public float Speed
    {
        get => Config.Speed;
        set => Config.Speed = Math.Clamp(value, .05f, 1);
    }
    public void LetMove(double seconds) => _moveUntil = Environment.TickCount64 + (long)(seconds * 1000);
    public bool ShowOriginal
    {
        get => _showOriginal;
        set { if (_showOriginal == value || !Active) return; _showOriginal = value; _dirty = true; _nextSend = 0; }
    }
    public SculptShape? Compare
    {
        get => _compare;
        set { if (ReferenceEquals(_compare, value) || !Active) return; _compare = value; _dirty = true; _nextSend = 0; }
    }

    internal Sculptor(Configuration config, IEditorEnvironment environment)
    {
        Config = config;
        _environment = environment;
        _preview = new(environment.Scaling);
    }

    private bool OpenStore(LocalActor actor)
    {
        if (_store?.ContentId == actor.ContentId) return true;
        _store = null;
        try
        {
            _store = new PresetRepository(_environment.StorageRoot, actor.ContentId);
            _storageError = false;
            if (_store.Recovered) SetNote("The last good backup was recovered.");
            return true;
        }
        catch (Exception ex)
        {
            StorageFailure(ex);
            return false;
        }
    }

    public bool Start(bool recover = false)
    {
        if (Active) return true;
        if (_closet!=null) { SetNote("End the linked outfit preview in Forma Closet first."); return false; }
        if (_disposed || Provider.Local is not { IsLocal: true } actor)
        {
            SetNote("Waiting for your own character or a verified GPose copy.");
            return false;
        }
        if (!OpenStore(actor)) return false;
        if (_wearing) EndWear();
        _suspendWear = false;
        if (!_preview.Begin(actor)) { SetNote(_preview.Problem); _suspendWear = true; return false; }
        try
        {
            _actor = actor;
            _base = ShapeCodec.Baseline(_preview.Base!.Value.Json);
            SetRig(_environment.ReadRig(actor));
            Document = LayerDocument.Empty();
            _history.Clear();
            _showOriginal = false;
            _compare = null;
            _lastOutput = null;
            SavedAt = 0;
            _moveUntil = 0;
            _kept = Document.Snapshot();
            if (recover && Store.Draft != null) Document = LayerDocument.Parse(Store.Draft.Document);
            else if (WornShape() is { } worn)
            {
                Document = DocumentOf(worn);
                _kept = Document.Snapshot();
            }
            Revision++;
            _unsaved = false;
            _dirty = Document.HasChanges;
            var now = Environment.TickCount64;
            _nextCheck = now + 500;
            _nextSave = now + 1500;
            _nextBackup = now + 180000;
            _nextSend = 0;
            if (recover && Store.Draft != null) SetNote("Draft restored.");
            else if (_base.Count > 0) SetNote("Started from your Customize+ profile ({0} bones).", _base.Count);
            else SetNote("Started from scratch (no Customize+ profile is on you).");
            Active = true;
            return true;
        }
        catch (Exception ex)
        {
            _environment.Report(ex);
            _actor = null;
            SetNote("The skeleton or profile could not be read. No preview was applied.");
            _preview.End();
            _suspendWear = true;
            return false;
        }
    }
    private void SetRig(RigFrame frame)
    {
        if (frame.Bones.Count == 0 || !frame.Bones.Values.All(b => float.IsFinite(b.Model.LengthSquared() + b.World.LengthSquared())))
            throw new InvalidDataException("No usable skeleton.");
        _rigVersion++;
        _faceReadback = null;
        FaceWeights = null;
        Health = RigHealth.Inspect(frame.Bones);
        BodyFamilies = SkinFamilies = [];
        _restPose = frame.Rest;
        Live = frame.Bones;
        ReadTail();
    }
    internal void RefreshRig()
    {
        if (_actor is not { } actor || actor != Provider.Local) return;
        SetRig(_environment.ReadRig(actor));
        _dirty = true;
    }

    public void Update() => Update(Environment.TickCount64);
    internal void Update(long now)
    {
        if (_disposed) return;
        CheckCloset(Environment.TickCount64);
        if (_closet!=null && !Active) return;
        if (!Active)
        {
            if (CleanupPending)
            {
                if (now < _nextRetry) return;
                _nextRetry = now + 2000;
                if (_preview.End()) SetNote("Preview removed.");
                else SetNote(_preview.Problem);
                return;
            }
            UpdateWorn(now);
            return;
        }
        if (_actor is not { } actor || actor != Provider.Local)
        {
            Stop(false);
            SetNote("The local character has changed or is unavailable.");
            return;
        }
        if (now >= _nextCheck)
        {
            _nextCheck = now + 500;
            if (!_preview.Validate(true)) { Pause(); return; }
        }
        var speed = Frozen ? 0 : Speed;
        if (now >= _moveUntil && speed < .995f)
        {
            _environment.Hold(actor, speed);
            _held = true;
        }
        else if (_held)
        {
            _environment.Hold(actor, 1);
            _held = false;
        }
        if (_unsaved && now >= _nextSave || HasChanges && now >= _nextBackup)
        {
            var history = now >= _nextBackup;
            SaveDraft(history);
            _nextSave = now + 1500;
            if (history) _nextBackup = now + 180000;
        }
        if (_closet!=null) { _dirty=false; return; }
        if (!_dirty || now < _nextSend || Live.Count == 0) return;
        _dirty = false;
        _nextSend = now + 50;
        if (_showOriginal || _compare == null && !HasChanges)
        {
            _lastOutput = null;
            if (!_preview.Release()) Pause();
            return;
        }
        var start = Stopwatch.GetTimestamp();
        var bones = _compare != null ? ComparisonOutput(_compare) : Compose();
        if (!Send(bones)) { Pause(); return; }
        SendMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }

    private bool Send(JObject bones)
    {
        ShapeCodec.ValidateBones(bones);
        if (JToken.DeepEquals(_base, bones))
        {
            _lastOutput = null;
            return _preview.Release();
        }
        var json = "{\"Bones\":" + bones.ToString(Formatting.None) + "}";
        if (json == _lastOutput && _preview.Owned.HasValue) return true;
        if (!_preview.Apply(json)) return false;
        _lastOutput = json;
        return true;
    }

    private void Pause()
    {
        var problem = _preview.Problem;
        _suspendWear = true;
        Stop(false);
        SetNote(CleanupPending ? _preview.Problem : problem);
    }
    private void StorageFailure(Exception e)
    {
        _environment.Report(e);
        _storageError = true;
    }
    internal bool TryStore(Action save)
    {
        try { save(); _storageError = false; return true; }
        catch (Exception ex) { StorageFailure(ex); return false; }
    }
    internal void SaveDraft(bool history)
    {
        if (_store == null) return;
        if (TryStore(() => Store.Autosave(Document.Snapshot(), history)))
        {
            SavedAt = Environment.TickCount64;
            _unsaved = false;
        }
    }
    public void Stop(bool allowWear = true)
    {
        ReleaseCloset();
        DisableChat();
        ChatFailed = false;
        if (!Active) return;
        Active = false;
        try
        {
            FinishVariation();
            EndGesture();
            if (_unsaved || HasChanges) SaveDraft(true);
        }
        finally
        {
            try { _environment.Release(); }
            finally
            {
                if (!_preview.End()) SetNote(_preview.Problem);
                _held = _showOriginal = _dirty = false;
                _actor = null;
                _compare = null;
                _lastOutput = null;
                _nextRetry = 0;
                if (!allowWear) _suspendWear = true;
            }
        }
    }
    public void Emergency()
    {
        ReleaseCloset();
        _suspendWear = true;
        try
        {
            if (Active) Stop(false);
            else if (_wearing) EndWear();
            else _preview.End();
        }
        finally
        {
            // The reset command can arrive before the first framework update or just
            // after a character switch. Only disarm the current character's own library.
            if (Provider.Local is { IsLocal: true } local && OpenStore(local) && StorageReady && Library.Worn != null)
            {
                Library.Worn = null;
                TryStore(Store.Save);
            }
            _environment.Release();
            SetNote(CleanupPending ? _preview.Problem : "Preview removed.");
        }
    }
    internal List<(Guid Id, string Name, int Bones, bool On)>? Templates()
        => Provider is CustomizePlusIpc ipc && _preview.Base?.Id is { } id ? ipc.Templates(id) : null;

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        ReleaseCloset();
        if (Active) Stop(false);
        if (_wearing) EndWear();
        if (!_preview.End()) _environment.Report(new InvalidOperationException(_preview.Problem));
    }
}
