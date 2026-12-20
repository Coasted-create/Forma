namespace Forma;

internal static class ViewAngles
{
    internal static bool Face(string name) => name is "front" or "frontleft" or "left" or "right" or "frontright";
    internal static bool Feature(string name) =>
        name is "eyes" or "lefteye" or "righteye" or "brows" or "nose" or "lips" or "chin";

    // Relative to the local actor, positive toward the actor's left side.
    internal static bool TryGet(string name, out float radians)
    {
        int step = name switch
        {
            "front" => 0, "frontleft" => 1, "left" => 2, "backleft" => 3,
            "back" => 4, "backright" => -3, "right" => -2, "frontright" => -1,
            _ => 99
        };
        radians = step * (MathF.PI / 4);
        return step != 99;
    }
}

internal interface IViewTurn : IDisposable
{
    bool Ready { get; }
    string Failure => "Camera movement was interrupted.";
    bool Tick();
}
