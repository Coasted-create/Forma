using Forma;

internal static class SafetyTests
{
    internal static void Run(Action<string, bool> check)
    {
        foreach (var (name, configure) in new (string, Action<Provider>)[]
        {
            ("foreign temporary at startup", p=>p.Temporary=Guid.NewGuid()),("hidden template editor",p=>p.Editor=true),
            ("invalid ipc",p=>p.Ready=false),("Customize+ disabled",p=>p.Disabled=true),
            ("unknown profile query error",p=>p.ActiveCode=255),("invalid character",p=>p.ActiveCode=1),
            ("profile read exception",p=>p.ReadThrows=true),("observer exception",p=>p.InspectThrows=true),
            ("query reports missing profile and ID at once",p=>p.ActiveCode=3),
            ("empty Guid",p=>p.Normal=Guid.Empty),("no player",p=>p.Local=null),
            ("same address but different character",p=>p.Local=Provider.Player with {ContentId=43}),
            ("only index zero",p=>p.Local=Provider.Player with {Index=5})
        })
        {
            var p = new Provider();
            configure(p);
            var lease = new TemporaryProfileManager(p);
            check("safety: reject " + name, !lease.Begin(Provider.Player) && !lease.Apply("{}") && lease.End() &&
                p.Sent.Count == 0 && p.Deleted.Count == 0);
        }

        var ipc = new Provider();
        var manager = new TemporaryProfileManager(ipc);
        var me = Provider.Player;
        check("opening reads only", manager.Begin(me) && ipc.Sent.Count == 0 && ipc.Deleted.Count == 0);
        check("first preview assigned to lease", manager.Apply("{}") && manager.Owned == ipc.Temporary && manager.Owned != null);
        var first = manager.Owned;
        check("replacement tracks newest ID", manager.Apply("{}") && manager.Owned != first && manager.Owned == ipc.Temporary);
        var active = manager.Owned;
        check("original releases newest ID only", manager.Release() && manager.Owned == null && ipc.Deleted.SequenceEqual(new[] { active!.Value }));
        check("original release idempotent", manager.Release() && ipc.Deleted.Count == 1);
        check("reapply after original", manager.Apply("{}"));
        var foreign = Guid.NewGuid();
        ipc.Temporary = foreign;
        check("another writer replaced ours", !manager.Apply("{}") && manager.Paused && manager.End() && ipc.Temporary == foreign &&
            ipc.Deleted.All(ipc.Issued.Contains) && ipc.Sent.Count == 3);

        ipc = new Provider { Normal = null };
        manager = new(ipc);
        check("code 3 with no active profile is allowed", manager.Begin(me) && manager.Base?.Id == null && manager.Apply("{}"));
        ipc.RemoveCode = 255;
        active = manager.Owned;
        check("delete failure retains lease and blocks new session", !manager.End() && !manager.Begin(me) && manager.Owned == active);
        ipc.RemoveCode = 0;
        check("delete retry uses same confirmed ID", manager.End() && ipc.Deleted.All(g => g == active));
        ipc = new Provider { NoActive = true };
        manager = new(ipc);
        check("global default visible only in effective list", manager.Begin(me) && manager.Base?.Id == ipc.Normal);
        ipc.Normal = Guid.NewGuid();
        check("underlying profile ID changed", !manager.Apply("{}") && manager.Paused && ipc.Sent.Count == 0);
        ipc = new Provider();
        manager = new(ipc);
        manager.Begin(me);
        ipc.Json = "{\"Bones\":{}}";
        check("external edit of same base ID", !manager.Validate(true) && !manager.Apply("{}") && ipc.Sent.Count == 0);
        ipc = new Provider();
        manager = new(ipc);
        manager.Begin(me);
        ipc.Json = "{}";
        check("same-ID edit immediately before write stops preview", !manager.Apply("{}") && manager.Paused && ipc.Sent.Count == 0);
        foreach (var bad in new[] { new Provider { ShowCode = 2 }, new Provider { NullId = true } })
        {
            manager = new(bad);
            check("no cleanup for unconfirmed write", manager.Begin(me) && !manager.Apply("{}") && manager.End() && bad.Deleted.Count == 0);
        }
        ipc = new Provider();
        manager = new(ipc);
        manager.Begin(me);
        ipc.Temporary = Guid.NewGuid();
        check("temporary appeared after session opened", !manager.Apply("{}") && ipc.Sent.Count == 0 && manager.End() && ipc.Deleted.Count == 0);
        var source = new Manager();
        var normal = new Profile(false, 1);
        var other = new Profile(true, 2);
        var temp = new Profile(true, 1);
        source.Profiles.AddRange([other, normal, temp]);
        var read = ProfileObserver.Observe(source, me);
        check("read-only observer sees only matching local hidden temporary", read.Temporary == temp.UniqueId && read.Baseline == normal.UniqueId);
        source.Profiles.Add(new Profile(true, 1));
        try { ProfileObserver.Observe(source, me); check("duplicate previews", false); }
        catch (PreviewException) { check("duplicate previews fail closed", true); }
        source._templateEditorManager.IsEditorActive = true;
        check("observer detects editor override", ProfileObserver.Observe(source, me).EditorActive);
    }
    private sealed class Manager
    {
        public readonly Options _configuration = new(), _templateEditorManager = new();
        public readonly object _actorManager = new();
        public readonly Service _gameObjectService = new();
        public readonly List<Profile> Profiles = [];
        public IEnumerable<Profile> GetEnabledProfilesByActor(Id id) => Profiles.Where(x => !x.IsTemporary);
    }
    private sealed class Options
    {
        public bool PluginEnabled { get; } = true;
        public bool IsEditorActive { get; set; }
    }
    private sealed record Id(int World)
    {
        public bool IsValid => true;
        public Id CreatePermanent() => this;
        public bool Matches(Id other) => World == other.World;
    }
    private sealed class Profile(bool temp, int world)
    {
        public List<Id> Characters { get; } = [new Id(world)];
        public bool IsTemporary => temp;
        public Guid UniqueId { get; } = Guid.NewGuid();
        public string ProfileType => temp ? "Temporary" : "Normal";
        public int Priority => 0;
    }
    private sealed class Service
    {
        public Actor? GetActorByObjectIndex(ushort index) => index == 0 ? new() : null;
    }
    private sealed class Actor
    {
        public readonly nint Address = Provider.Player.Address;
        public bool Valid => true;
        public Id GetIdentifier(object manager) => new(1);
    }
}
