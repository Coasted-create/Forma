// Rewritten for Forma from Sculpt+ by Coasted-create and contributors (Apache-2.0).
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using System.Numerics;

namespace Forma;

internal sealed class CustomizePlusIpc : IScalingProvider
{
    private readonly ICallGateSubscriber<(int, int)> _version;
    private readonly ICallGateSubscriber<bool> _valid;
    private readonly ICallGateSubscriber<ushort, (int, Guid?)> _activeProfile;
    private readonly ICallGateSubscriber<Guid, (int, string?)> _profileById;
    private readonly ICallGateSubscriber<ushort, string, (int, Guid?)> _setTemporary;
    private readonly ICallGateSubscriber<Guid, int> _deleteTemporary;
    private readonly ICallGateSubscriber<Guid, (int, List<(Guid, string, List<(string, Vector3, Vector3, Vector3, bool, bool, bool, Vector3, bool)>, bool)>?)> _templates;
    private readonly Func<LocalActor?> _local;
    private readonly IDalamudPluginInterface _pi;
    public CustomizePlusIpc(IDalamudPluginInterface pi, Func<LocalActor?> local)
    {
        _pi = pi;
        _local = local;
        _version = pi.GetIpcSubscriber<(int, int)>("CustomizePlus.General.GetApiVersion");
        _valid = pi.GetIpcSubscriber<bool>("CustomizePlus.General.IsValid");
        _activeProfile = pi.GetIpcSubscriber<ushort, (int, Guid?)>("CustomizePlus.Profile.GetActiveProfileIdOnCharacter");
        _profileById = pi.GetIpcSubscriber<Guid, (int, string?)>("CustomizePlus.Profile.GetByUniqueId");
        _setTemporary = pi.GetIpcSubscriber<ushort, string, (int, Guid?)>("CustomizePlus.Profile.SetTemporaryProfileOnCharacter");
        _deleteTemporary = pi.GetIpcSubscriber<Guid, int>("CustomizePlus.Profile.DeleteTemporaryProfileByUniqueId");
        _templates = pi.GetIpcSubscriber<Guid, (int, List<(Guid, string, List<(string, Vector3, Vector3, Vector3, bool, bool, bool, Vector3, bool)>, bool)>?)>("CustomizePlus.Profile.GetTemplates");
    }
    public LocalActor? Local => _local();
    public bool Ready
    {
        get
        {
            try
            {
                return _pi.InstalledPlugins.Count(p => p.InternalName == "CustomizePlus" && p.IsLoaded) == 1 &&
                       _version.InvokeFunc() == (6, 4) && _valid.InvokeFunc();
            }
            catch { return false; }
        }
    }
    public ProfileStatus Inspect(LocalActor actor) => ProfileObserver.Inspect(actor);
    public ProfileRead ReadActive(ushort index)
    {
        var (code, id) = _activeProfile.InvokeFunc(index);
        return new(code, id);
    }
    public string ReadProfile(Guid id)
    {
        var (code, json) = _profileById.InvokeFunc(id);
        return code == 0 && json != null ? json : throw new PreviewException("The base profile could not be read.");
    }
    public ProfileRead Show(ushort index, string json)
    {
        if (index != 0) throw new ArgumentOutOfRangeException(nameof(index));
        var (code, id) = _setTemporary.InvokeFunc(index, json);
        return new(code, id);
    }
    public int Remove(Guid id) => id != Guid.Empty ? _deleteTemporary.InvokeFunc(id) : throw new ArgumentException(nameof(id));
    public List<(Guid Id, string Name, int Bones, bool On)>? Templates(Guid id)
    {
        try
        {
            var (code, items) = _templates.InvokeFunc(id);
            return code == 0 ? items?.Select(t => (t.Item1, t.Item2, t.Item3.Count, t.Item4)).ToList() : null;
        }
        catch { return null; }
    }
}
