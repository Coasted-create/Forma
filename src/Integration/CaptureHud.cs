using FFXIVClientStructs.FFXIV.Client.UI;

namespace Forma;

// Keep the master UI switch and shortcuts enabled so the editor can
// finish or cancel the request. Pair the game HUD hide/show on its UI thread.
internal sealed unsafe class CaptureHud(nint owner) : IDisposable
{
    private const UiFlags Elements = UiFlags.ActionBars | UiFlags.Nameplates |
        UiFlags.Hud | UiFlags.Chat | UiFlags.TargetInfo;
    private bool _restored;

    internal static CaptureHud? Hide()
    {
        var ui = UIModule.Instance();
        if (ui == null) return null;
        var lease = new CaptureHud((nint)ui);
        ui->ToggleUi(Elements, false, true);
        return lease;
    }

    public void Dispose()
    {
        if (_restored) return;
        _restored = true;
        var ui = UIModule.Instance();
        if (ui != null && (nint)ui == owner) ui->ToggleUi(Elements, true, true);
    }
}
