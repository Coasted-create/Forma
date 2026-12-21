namespace Forma;

internal readonly record struct LocalActor(ulong ContentId, nint Address, ushort Index, nint Original = 0)
{
    internal const ushort PoseIndex = 201; // Penumbra.GameData.Enums.ScreenActor.GPosePlayer
    internal bool InPose => Index == PoseIndex && Original != 0 && Original != Address;
    internal bool IsLocal => ContentId != 0 && Address != 0 && (Index == 0 && Original == 0 || InPose);
    internal string Key => ContentId.ToString("X16");

    // Never use the GPose target. A party member can be selected at any time.
    internal LocalActor? BindPose(ushort index, nint address, string name, uint world, string copyName, uint copyWorld)
        => IsLocal && Index == 0 && index == PoseIndex && address != 0 && Address != address &&
            !string.IsNullOrWhiteSpace(name) && name == copyName && world is > 0 and < ushort.MaxValue && world == copyWorld
            ? new(ContentId, address, index, Address) : null;
}

internal readonly record struct ProfileStatus(Guid? Baseline, Guid? Temporary, bool EditorActive, bool Enabled);
internal readonly record struct ProfileRead(int Code, Guid? Id);
internal readonly record struct PreviewBase(LocalActor Actor, Guid? Id, string Json);

/// <summary>All writes are temporary IPC calls. There is deliberately no permanent writer.</summary>
internal interface IScalingProvider
{
    bool Ready { get; }
    LocalActor? Local { get; }
    ProfileStatus Inspect(LocalActor actor);
    ProfileRead ReadActive(ushort index);
    string ReadProfile(Guid id);
    ProfileRead Show(ushort index, string json);
    int Remove(Guid id);
}

/// <summary>One lease per local actor. A lost lease never becomes permission to overwrite another preview.</summary>
internal sealed class TemporaryProfileManager(IScalingProvider provider)
{
    internal Guid? Owned { get; private set; }
    internal PreviewBase? Base { get; private set; }
    internal string Problem { get; private set; } = "";
    internal bool Paused { get; private set; }
    internal int Writes { get; private set; }
    private bool _busy;
    private const int NotFound = 3;

    internal bool Begin(LocalActor actor)
    {
        if (_busy || Base != null) return false;
        if (Owned.HasValue && !Release()) return false;
        Paused = false;
        Problem = "";
        _busy = true;
        try
        {
            var id = Verify(actor);
            var json = id is { } g ? provider.ReadProfile(g) : "{\"Bones\":{}}";
            if (string.IsNullOrWhiteSpace(json)) return Fail("The base profile could not be read.");
            Base = new PreviewBase(actor, id, json);
            return true;
        }
        catch (Exception ex) { return Fail(Reason(ex)); }
        finally { _busy = false; }
    }

    private static string Reason(Exception e)
        => e is PreviewException ? e.Message : "Customize+ could not be checked. Live editing paused.";

    private Guid? Verify(LocalActor actor)
    {
        if (!actor.IsLocal || provider.Local != actor)
            throw new PreviewException("The local character has changed or is unavailable.");
        if (!provider.Ready)
            throw new PreviewException("Customize+ 2.2.1.3 with IPC 6.4 is required.");
        var normal = provider.ReadActive(actor.Index);
        if (!((normal.Code == NotFound && normal.Id is null) || (normal.Code == 0 && normal.Id is { } id && id != Guid.Empty)))
            throw new PreviewException("The active profile query failed.");
        // IPC 6.4 explicitly excludes temporary profiles. Inspect the actual temporary list LAST.
        var status = provider.Inspect(actor);
        if (!status.Enabled || status.EditorActive)
            throw new PreviewException("Customize+ is disabled or its template editor is open.");
        if (status.Temporary != Owned)
            throw new PreviewException("Another preview is active or Forma lost its preview. Close the other editor first.");
        if (status.Baseline == Guid.Empty || normal.Id != null && normal.Id != status.Baseline)
            throw new PreviewException("Customize+ returned conflicting profile information.");
        if (provider.Local != actor)
            throw new PreviewException("The local character has changed or is unavailable.");
        return status.Baseline; // includes a global default missing from the normal IPC query
    }

    internal bool Validate(bool checkContent)
    {
        if (_busy || Paused || Base is not { } session) return false;
        _busy = true;
        try
        {
            if (checkContent && session.Id is { } id && provider.ReadProfile(id) != session.Json)
                return Fail("The base profile changed. Restart the preview.");
            if (Verify(session.Actor) != session.Id)
                return Fail("The base profile changed. Restart the preview.");
            return true;
        }
        catch (Exception ex) { return Fail(Reason(ex)); }
        finally { _busy = false; }
    }

    internal bool Apply(string json)
    {
        if (string.IsNullOrWhiteSpace(json) || !Validate(true) || Base is not { } session) return false;
        _busy = true;
        try
        {
            var result = provider.Show(session.Actor.Index, json);
            if (result.Code != 0 || result.Id is not { } id || id == Guid.Empty || id == session.Id)
                return Fail("Customize+ did not confirm the preview ID.");
            Owned = id;
            Writes++;
            var status = provider.Inspect(session.Actor);
            if (provider.Local != session.Actor || status.Temporary != id || status.Baseline != session.Id || !status.Enabled || status.EditorActive)
                return Fail("The temporary profile could not be verified.");
            return true;
        }
        catch (Exception ex) { return Fail(Reason(ex)); }
        finally { _busy = false; }
    }

    // Only IDs confirmed by a successful SetTemporaryProfileOnCharacter call enter Owned.
    // Codes 1 (actor already gone) and 3 (already absent) are terminal for deletion by ID.
    internal bool Release()
    {
        if (Owned is not { } id) return true;
        if (_busy) return false;
        _busy = true;
        try
        {
            var code = provider.Remove(id);
            if (code is 0 or 1 or NotFound)
            {
                Owned = null;
                return true;
            }
        }
        catch { /* retain the ID so Update can retry after IPC recovers */ }
        finally { _busy = false; }
        return Fail("Cleanup pending. Forma will retry only its own preview ID.");
    }

    internal bool End()
    {
        if (_busy) return false;
        Base = null;
        return Release();
    }

    private bool Fail(string problem)
    {
        Problem = problem;
        Paused = true;
        return false;
    }
}

internal sealed class PreviewException(string message) : Exception(message);
