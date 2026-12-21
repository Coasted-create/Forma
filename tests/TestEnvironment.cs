using System.Numerics;
using Forma;

internal sealed class Provider : IScalingProvider
{
    internal static readonly LocalActor Player = new(42, (nint)256, 0);
    public LocalActor? Local { get; set; } = Player;
    public bool Ready { get; set; } = true;
    public bool Editor, Disabled, InspectThrows, NullId, ReadThrows, NoActive;
    public int? ActiveCode;
    public int ShowCode, RemoveCode;
    public Guid? Normal = Guid.NewGuid(), Temporary;
    public string Json = "{\"Bones\":{\"j_kosi\":{\"Scaling\":{\"X\":1.1,\"Y\":1.0,\"Z\":1.0},\"PropagateScale\":true}}}";
    public List<string> Sent = [];
    public List<Guid> Issued = [], Deleted = [];
    public ProfileStatus Inspect(LocalActor actor) => InspectThrows ? throw new Exception() : new(Normal, Temporary, Editor, !Disabled);
    public ProfileRead ReadActive(ushort index) => new(ActiveCode ?? (Normal == null || NoActive ? 3 : 0), NoActive ? null : Normal);
    public string ReadProfile(Guid id) => ReadThrows || id != Normal ? throw new InvalidOperationException() : Json;
    public ProfileRead Show(ushort index, string json)
    {
        if (Local is not { IsLocal: true } actor || index != actor.Index) throw new InvalidOperationException();
        Sent.Add(json);
        if (ShowCode != 0 || NullId) return new(ShowCode, null);
        Temporary = Guid.NewGuid();
        Issued.Add(Temporary.Value);
        return new(0, Temporary);
    }
    public int Remove(Guid id)
    {
        Deleted.Add(id);
        if (RemoveCode != 0) return RemoveCode;
        if (id != Temporary) return 3;
        Temporary = null;
        return 0;
    }
}

internal sealed class TestEnvironment(string root) : IEditorEnvironment
{
    public readonly Provider Ipc = new();
    public string StorageRoot => root;
    public IScalingProvider Scaling => Ipc;
    public float Speed = 1;
    public int Released;
    public List<Exception> Errors = [];
    public void Hold(LocalActor actor, float speed) => Speed = speed;
    public void Release() { Released++; Speed = 1; }
    public void SaveSettings() { }
    public void Report(Exception error) => Errors.Add(error);
    public RigFrame ReadRig(LocalActor actor)
    {
        var b = new Dictionary<string, LiveBone>();
        void Add(string name, float x, float y, float z, string? parent = null)
        {
            var p = new Vector3(x, y, z);
            b[name] = new(name, p, p, Quaternion.Identity) { Parent = parent };
        }
        Add("n_root", 0, 0, 0);
        Add("j_kosi", 0, 1, 0, "n_root");
        Add("j_sebo_a", 0, 1.1f, 0, "j_kosi");
        Add("j_sebo_b", 0, 1.2f, 0, "j_sebo_a");
        Add("j_sebo_c", 0, 1.35f, 0, "j_sebo_b");
        Add("j_kubi", 0, 1.45f, 0, "j_sebo_c");
        Add("j_kao", 0, 1.6f, 0, "j_kubi");
        Add("j_f_face", 0, 1.6f, .06f, "j_kao");
        Add("j_f_hana", 0, 1.58f, .12f, "j_f_face");
        Add("j_f_uhana", 0, 1.59f, .11f, "j_f_face");
        Add("n_sippo_a", 0, 1, -.15f, "j_kosi");
        foreach (var side in new[] { -1, 1 })
        {
            string tag = side == 1 ? "_l" : "_r";
            Add("j_f_hana" + tag, side * .008f, 1.578f, .112f, "j_f_hana");
            Add("j_f_eye" + tag, side * .032f, 1.607f, .08f, "j_f_face");
            Add("j_f_hoho" + tag, side * .047f, 1.58f, .08f, "j_f_face");
            Add("j_f_lip" + tag, side * .02f, 1.55f, .08f, "j_f_face");
            Add("j_ude_a" + tag, side * .16f, 1.38f, 0, "j_sebo_c");
            Add("j_ude_b" + tag, side * .38f, 1.35f, 0, "j_ude_a" + tag);
            Add("j_te" + tag, side * .55f, 1.3f, 0, "j_ude_b" + tag);
            Add("j_asi_a" + tag, side * .12f, .95f, 0, "j_kosi");
            Add("j_asi_b" + tag, side * .12f, .5f, 0, "j_asi_a" + tag);
            Add("j_asi_c" + tag, side * .12f, .2f, 0, "j_asi_b" + tag);
            Add("j_asi_d" + tag, side * .12f, .09f, .04f, "j_asi_c" + tag);
            Add("iv_shiri" + tag, side * .1f, .98f, -.1f, "j_kosi");
            Add("extra" + tag, side * .04f, 1.6f, .09f, "j_kao");
        }
        return new(b, Quaternion.Identity, Vector3.One, b.ToDictionary(x => x.Key, x => (x.Value.Model, x.Value.ModelRotation)));
    }
}
