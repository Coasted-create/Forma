using System.Numerics;
using System.Text.Json;
using Newtonsoft.Json.Linq;

namespace Forma;

// Numeric edits and character views have separate, session-local permissions.
// Neither accepts executable text, a file path or caller-supplied screen coordinates.
internal sealed class ChatPreview(Sculptor editor, bool editAccess = true, CharacterViews? views = null)
{
    private readonly string _session = Guid.NewGuid().ToString("N");
    internal string Session => _session;
    private readonly LocalActor? _owner = editor.Actor;
    private string _token = "";
    private (long Revision, int Rig, string Document, int Grants, string Style, string? Linked) _seen;
    private EditStep? _lastChatStep;
    private string? _undoAt;
    private static readonly JsonDocumentOptions Options = new() { AllowDuplicateProperties = false, MaxDepth = 8 };

    private void Refresh()
    {
        var current = (editor.Revision, editor.RigVersion, editor.Document.Snapshot(), editor.AssistantGrantRevision, editor.DesignKey, editor.ClosetToken);
        if (current == _seen) return;
        views?.Discard();
        _seen = current;
        _token = Guid.NewGuid().ToString("N");
    }

    private bool CanUndo => _undoAt == _token && _lastChatStep != null && editor.CanUndo &&
        ReferenceEquals(editor.History[^1], _lastChatStep);

    internal string Process(string line)
    {
        static string Error(string message) => new JObject { ["ok"] = false, ["error"] = message }
            .ToString(Newtonsoft.Json.Formatting.None);

        if (!editor.Active || _owner is not { IsLocal: true } actor || editor.Actor != actor ||
            editor.Local != actor || editor.Paused) return Error("No active local session.");
        try
        {
            using var request = JsonDocument.Parse(line, Options);
            var root = request.RootElement;
            string op = Text(root, "op");
            switch (op)
            {
                case "probe":
                    Fields(root, "op");
                    return new JObject { ["ok"] = true, ["op"] = "probe", ["session"] = _session }
                        .ToString(Newtonsoft.Json.Formatting.None);
                case "status":
                case "controls": Fields(root, "op"); break;
                case "validate":
                case "preview": Fields(root, "op", "session", "revision", "edit"); break;
                case "undo": Fields(root, "op", "session", "revision"); break;
                case "view": Fields(root, "op", "session", "revision", "scope", "angle", "feature"); break;
                case "image": Fields(root, "op", "session", "revision", "ticket"); break;
                default: return Error("Unknown operation.");
            }
            Refresh();
            bool settled = !editor.InGesture && !editor.Evolving && !editor.Blending && !editor.PreviewPending &&
                !editor.ShowOriginal && editor.Compare == null && !editor.AwaitingFaceFrames;
            bool ready = editAccess && editor.Editable && settled && views?.Turning != true;
            if (op is "validate" or "preview" or "undo" or "view" or "image")
            {
                if (Text(root, "session") != _session || Text(root, "revision") != _token)
                    return Error("The session or document changed. Read the current status first.");
            }
            if (op is "view" or "image")
            {
                if (views == null) return Error("Enable character views in Forma settings first.");
                if (!settled) { views.Discard(); return Error("Finish the current edit or comparison first."); }
                var view = new JObject { ["ok"] = true, ["session"] = _session, ["revision"] = _token };
                var error = op == "view" ? views.Begin(Text(root, "scope"), _token, view,
                    root.TryGetProperty("angle", out _) ? Text(root, "angle") : null,
                    root.TryGetProperty("feature", out _) ? Text(root, "feature") : null) :
                    views.Read(Text(root, "ticket"), _token, view);
                return error == null ? view.ToString(Newtonsoft.Json.Formatting.None) : Error(error);
            }
            if (!editAccess && op != "status") return Error("Only character views are enabled.");
            if (op == "validate")
            {
                if (!ready) return Error("Finish the current edit or comparison first.");
                var result = new JObject
                {
                    ["ok"] = true, ["op"] = op, ["session"] = _session, ["revision"] = _token,
                    ["validated"] = true, ["applied"] = false
                };
                var issue = editor.ValidateAssistant(ParseEdit(root.GetProperty("edit")), result);
                return issue == null ? result.ToString(Newtonsoft.Json.Formatting.None) : Error(issue);
            }
            if (op is "preview" or "undo")
            {
                if (!ready) return Error("Finish the current edit or comparison first.");
                var prior = editor.Compose();
                if (op == "preview")
                {
                    if (editor.ApplyAssistant(ParseEdit(root.GetProperty("edit"))) is { } problem) return Error(problem);
                    Refresh();
                    _lastChatStep = editor.History[^1];
                    _undoAt = _token;
                }
                else
                {
                    if (!CanUndo) return Error("The latest edit is not an unchanged chat preview.");
                    if (!editor.Preview.Validate(true)) return Error("Customize+ preview ownership changed.");
                    editor.Undo();
                    Refresh();
                    _lastChatStep = null;
                    _undoAt = null;
                }
                editor.TrackFaceEdit(prior);
                settled = false;
                // The normal framework update sends the temporary preview. A
                // queued edit is not an acknowledgement from Customize+.
                ready = false;
            }
            var reply = new JObject
            {
                ["ok"] = true, ["op"] = op, ["session"] = _session, ["revision"] = _token,
                ["editAccess"] = editAccess, ["views"] = views == null ? "off" : views.AllowBody ? "face+body" : "face",
                ["viewReady"] = views != null && settled && !views.Turning,
                ["angles"] = views?.AllowAngles == true,
                ["faceAngles"] = views?.AllowFaceAngles == true,
                ["features"] = views?.AllowFeatures == true,
                ["camera"] = views?.CameraState ?? "off",
                ["ready"] = ready, ["pending"] = editor.PreviewPending || editor.AwaitingFaceFrames,
                ["awaitingFaceFrames"] = editor.AwaitingFaceFrames, ["canUndoChat"] = CanUndo,
                ["layers"] = editor.Document.Layers.Count, ["layerLimit"] = LayerDocument.Limit,
                ["temporary"] = editor.Preview.Owned.HasValue
            };
            if (op == "status")
            {
                reply["pluginVersion"] = AssistantWorkspace.Version;
                reply["pluginSchemaVersion"] = 2;
                // Only the calling MCP process knows its own version. Old servers
                // relay these fields unchanged, so their users still get recovery steps.
                reply["mcpServerVersion"] = null;
                reply["schemaVersion"] = null;
                reply["mcpHint"] = "No MCP version reported. If using MCP, reopen your assistant from Forma's AI Assistant setup and start a fresh chat in the new project.";
            }
            if (op == "controls")
            {
                editor.DescribeAssistantLayers(reply);
                reply["faceReadback"] = editor.LastFaceEdit?.Report(editor.FaceWeights);
                reply["compatibility"] = new JObject
                {
                    ["modelHints"] = new JArray(editor.BodyFamilies), ["sharedSkinHints"] = new JArray(editor.SkinFamilies),
                    ["additional"] = editor.Health.Additional, ["missingParents"] = editor.Health.Orphans.Length,
                    ["loops"] = editor.Health.Cycles.Length, ["invalid"] = editor.Health.Invalid.Length,
                    ["missingMirrors"] = editor.Health.MissingMirrors.Length, ["restPose"] = editor.ByRestPose
                };
                var sliders = new JArray();
                foreach (var slider in Sculptor.Sliders)
                {
                    var targets = editor.Live.Keys.Where(slider.Has).ToArray();
                    if (targets.Length > 0 && !targets.Any(editor.Locked.Contains)) sliders.Add(slider.Key);
                }
                var bones = new JArray();
                var limits = new JObject();
                foreach (var name in editor.Live.Keys.Order(StringComparer.Ordinal))
                {
                    if (name == "n_root" || !ShapeCodec.IsBone(name)) continue;
                    var item = new JObject { ["name"] = name, ["group"] = AnatomyGroups.GroupOf(name) };
                    item["limits"] = editor.DescribeLimits(name,limits);
                    if (editor.Locked.Contains(name)) item["masked"] = true;
                    if (editor.Tail?.Contains(name) != true && SculptBones.MirrorOf(name) is { } twin && editor.Live.ContainsKey(twin))
                        item["twin"] = twin;
                    bones.Add(item);
                }
                reply["sliders"] = sliders;
                reply["bones"] = bones;
                reply["boneLimits"] = limits;
            }
            if (op is "status" or "controls") editor.RecordAssistantContact(_session);
            return reply.ToString(Newtonsoft.Json.Formatting.None);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException
            or FormatException or InvalidDataException or ArgumentException or OverflowException)
        {
            return Error("Invalid Forma request.");
        }
    }

    private static AssistantEdit ParseEdit(JsonElement data, bool variant = false)
    {
        if (variant) Fields(data, "title", "sliders", "bones", "strength","tail");
        else Fields(data, "title", "sliders", "bones", "strength", "layerId", "replace", "choose", "variants", "relative", "adaptFace","tail");
        var sliders = new Dictionary<string, float>(StringComparer.Ordinal);
        if (data.TryGetProperty("sliders", out var values))
            foreach (var p in values.EnumerateObject()) sliders.Add(p.Name, p.Value.GetSingle());
        var bones = new List<AssistantBone>();
        if (data.TryGetProperty("bones", out var list))
            foreach (var bone in list.EnumerateArray())
            {
                Fields(bone, "name", "moveMm", "turnDeg", "scalePct", "mirror");
                var name = Text(bone, "name");
                if (name == "n_root") throw new InvalidDataException();
                bones.Add(new(name, Vector(bone, "moveMm"), Vector(bone, "turnDeg"), Vector(bone, "scalePct"),
                    bone.TryGetProperty("mirror", out var mirror) && mirror.GetBoolean()));
            }
        Guid? id = data.TryGetProperty("layerId", out _) ? Guid.ParseExact(Text(data, "layerId"), "N") : null;
        float? strength = data.TryGetProperty("strength", out var weight) ? weight.GetSingle() : null;
        var replace = data.TryGetProperty("replace", out var r) && r.GetBoolean();
        var choose = data.TryGetProperty("choose", out var c) && c.GetBoolean();
        var variants = data.TryGetProperty("variants", out var items)
            ? items.EnumerateArray().Select(v => ParseEdit(v, true)).ToArray() : null;
        return new(Text(data, "title"), sliders, bones, id, strength, replace, choose, variants,
            data.TryGetProperty("relative", out var rel) && rel.GetBoolean(),
            data.TryGetProperty("adaptFace", out var adapt) && adapt.GetBoolean(),
            data.TryGetProperty("tail", out var tail) ? TailRequest.Parse(tail) : null);
    }

    private static string Text(JsonElement obj, string key) => obj.GetProperty(key).GetString() ?? throw new InvalidDataException();

    private static Vector3 Vector(JsonElement obj, string key)
    {
        if (!obj.TryGetProperty(key, out var a)) return Vector3.Zero;
        if (a.GetArrayLength() != 3) throw new InvalidDataException();
        return new(a[0].GetSingle(), a[1].GetSingle(), a[2].GetSingle());
    }

    private static void Fields(JsonElement obj, params string[] allowed)
    {
        foreach (var p in obj.EnumerateObject())
            if (!allowed.Contains(p.Name, StringComparer.Ordinal)) throw new InvalidDataException();
    }
}

public sealed partial class Sculptor
{
    private PreviewPipe? _chatPipe;
    private Func<string, string>? _chatHandler;
    internal string? AssistantSession { get; private set; }
    private string? _viewGrant;
    internal bool AssistantContact { get; private set; }
    internal void RecordAssistantContact(string session)
    {
        if (AssistantSession == session) AssistantContact = true;
    }
    internal bool ChatEnabled => _chatPipe != null;
    internal bool ChatEdits { get; private set; }
    internal CharacterViews? Views { get; private set; }
    internal bool ChatFailed { get; private set; }
    internal int RigVersion => _rigVersion;
    internal bool PreviewPending => _dirty;

    internal void EnableChat(string pipeName = "Forma.Codex.v1")
        => ConfigureChat(true, null, pipeName);

    internal void ConfigureChat(bool edits, CharacterViews? views, string pipeName = "Forma.Codex.v1")
    {
        if ((!edits && views == null) || !Active || Paused || _actor is not { IsLocal: true } actor || Local != actor)
        {
            DisableChat();
            return;
        }
        _chatPipe ??= new PreviewPipe(pipeName);
        ChatFailed = _chatPipe.Failed;
        if (ChatFailed) { DisableChat(); return; }
        Views?.Discard();
        if (ChatEdits && !edits) ClearAssistantPermissions();
        Views = views;
        ChatEdits = edits;
        // Changing permissions invalidates every earlier session id and ticket.
        var chat = new ChatPreview(this, edits, views);
        _job=null;
        AssistantSession = chat.Session;
        _viewGrant = views == null ? null : Guid.NewGuid().ToString("N");
        AssistantContact = false;
        _chatHandler = chat.Process;
    }

    internal void PumpChat()
    {
        if (_chatPipe == null) return;
        if (_chatPipe.Failed || !Active || Paused || Local != _actor)
        {
            ChatFailed = _chatPipe.Failed;
            DisableChat();
            return;
        }
        Views?.Expire();
        PumpClosetChat();
        _chatPipe.Pump(_chatHandler!);
    }

    internal void DisableChat()
    {
        _faceReadback = null;
        ClearAssistantPermissions();
        _job=null;
        _chatHandler = null;
        AssistantSession = null;
        _viewGrant = null;
        AssistantContact = false;
        Views?.Discard();
        Views = null;
        ChatEdits = false;
        _chatPipe?.Dispose();
        _chatPipe = null;
    }
}
