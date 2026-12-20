// Modified for Forma, based on Sculpt+ by Coasted-create and contributors (Apache-2.0).
using System.Runtime.InteropServices;
using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Control;

namespace Forma;

/// <summary>
/// Holds one character's animations at a chosen speed (0: frozen), only on your screen. The game works the speed out anew
/// for every character all the time, so writing the number once does not last: this listens in where the game sets it and
/// puts the chosen speed in right after, for that one character only. Without a speed to hold, nothing is listened to.
/// </summary>
public sealed unsafe class AnimationSpeed : IDisposable
{
    [return: MarshalAs(UnmanagedType.U1)]
    private delegate bool CalculateSpeedDelegate(TimelineContainer* container);

    private readonly IPluginLog _log;
    private readonly IGameInteropProvider _interop;
    private Hook<CalculateSpeedDelegate>? _hook;
    private bool _tried;
    public bool CanHold { get; }
    private nint _character;
    private float _speed = 1f;
    private float _original;
    private float[] _originalSlots = [];

    /// <summary> False when the game's function was not found: then the speed can only be written each frame, which may not hold. </summary>
    public bool Listening => _hook is { IsDisposed: false };
    internal bool Limited => !CanHold || (_tried && !Listening);

    public AnimationSpeed(IGameInteropProvider interop, IPluginLog log, bool compatible)
    {
        _log = log;
        _interop = interop;
        CanHold = compatible && ActionTimelineSequencer.MemberFunctionPointers.SetSlotSpeed != null &&
            ActionTimelineSequencer.MemberFunctionPointers.GetSlotSpeed != null &&
            TimelineContainer.MemberFunctionPointers.CalculateAndApplyOverallSpeed != null;
    }

    // Loading the plugin must not install a hook. Only the user's first use of
    // freeze or slow motion may request one, after the client and conflicts were checked.
    private void TryEnable()
    {
        if (_tried && _hook == null) return;
        _tried = true;
        try
        {
            var address = (nint)TimelineContainer.MemberFunctionPointers.CalculateAndApplyOverallSpeed;
            _hook ??= _interop.HookFromAddress<CalculateSpeedDelegate>(address, Detour);
            if (!_hook.IsEnabled) _hook.Enable();
        }
        catch (Exception ex)
        {
            _hook?.Dispose();
            _hook = null;
            _log.Warning($"Forma: could not listen for the animation speed, freezing may not hold: {ex.Message}");
        }
    }

    /// <summary> Framework thread: holds this character at this speed from now on (call it every frame while it should hold). </summary>
    public void Hold(nint character, float speed)
    {
        if (!CanHold || !float.IsFinite(speed) || character == 0 || _character != 0 && _character != character) return;
        if (_character == 0)
        {
            var timeline = &((Character*)character)->Timeline;
            _original = timeline->OverallSpeed;
            _originalSlots = timeline->TimelineSequencer.TimelineSpeeds.ToArray();
            if (!float.IsFinite(_original) || !_originalSlots.All(float.IsFinite)) return;
            TryEnable();
        }
        _character = character;
        _speed = Math.Clamp(speed, 0f, 1f);
        Apply(character, _speed);
    }

    /// <summary> The character being held (zero: none). </summary>
    public nint Held => _character;

    /// <summary>
    /// Framework thread: lets the character go; the game's own speed applies again. Say whether the character is still
    /// there: one that has left is not written to any more.
    /// </summary>
    public void Release(bool stillThere)
    {
        if (_character == nint.Zero)
            return;
        var character = _character;
        _character = nint.Zero;
        try { if (_hook is { IsEnabled: true }) _hook.Disable(); }
        catch (Exception ex) { _log.Warning($"Forma: speed hook could not be disabled: {ex.Message}"); }
        if (!stillThere)
            return;
        var timeline = &((Character*)character)->Timeline;
        timeline->OverallSpeed = _original;
        var sequencer = &timeline->TimelineSequencer;
        for (uint i = 0; i < Math.Min(_originalSlots.Length, sequencer->TimelineSpeeds.Length); i++)
            sequencer->SetSlotSpeed(i, _originalSlots[i]);
        try
        {
            // and the game works out its own speeds again (slowed by a spell, mounted, …)
            ((Character*)character)->Timeline.CalculateAndApplyOverallSpeed();
        }
        catch (Exception ex)
        {
            _log.Warning($"Forma: could not hand the animation speed back to the game: {ex.Message}");
        }
    }

    /// <summary> The speed the character has right now (for the test line). </summary>
    public static float Read(nint character)
        => character == nint.Zero ? 1f : ((Character*)character)->Timeline.OverallSpeed;

    /// <summary> How many of the character's animation layers run at this speed right now (for the test line). </summary>
    public static string ReadSlots(nint character)
    {
        if (character == nint.Zero)
            return "-";
        var speeds = ((Character*)character)->Timeline.TimelineSequencer.TimelineSpeeds;
        var parts = new string[speeds.Length];
        for (var i = 0; i < speeds.Length; ++i)
            parts[i] = speeds[i].ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        return string.Join(" ", parts);
    }

    /// <summary>
    /// The overall number alone is not enough: the game hands it on to each animation layer (body, upper body, face,
    /// lips, …) only inside its own function, so every layer is set here as well. A layer already at the speed is left alone.
    /// </summary>
    private static void Apply(nint character, float speed)
    {
        if (character == nint.Zero)
            return;
        var timeline = &((Character*)character)->Timeline;
        timeline->OverallSpeed = speed;
        var sequencer = &timeline->TimelineSequencer;
        var count = sequencer->TimelineSpeeds.Length;
        for (uint slot = 0; slot < count; ++slot)
            if (MathF.Abs(sequencer->GetSlotSpeed(slot) - speed) > 0.0005f)
                sequencer->SetSlotSpeed(slot, speed);
    }

    private bool Detour(TimelineContainer* container)
    {
        var result = _hook!.Original(container);
        var held = _character;
        if (held != nint.Zero && container != null && (nint)container->OwnerObject == held)
            Apply(held, _speed);
        return result;
    }

    public void Dispose()
    {
        try
        {
            _hook?.Disable();
        }
        catch
        {
            // going away anyway
        }

        _hook?.Dispose();
    }
}
