using System.Numerics;

namespace Forma;

internal static class ConstraintService
{
    internal static (float Move, float Turn, float Size) Range(string bone, int? tailTurn = null)
        => tailTurn.HasValue ? (.05f, (float)tailTurn.Value, 2f) : SculptBones.Info(bone)?.Family switch
        {
            "Face" or "Eyes" or "Cheeks" or "Lips" or "Jaw" or "Tongue" => (.007f, 25f, 1.6f),
            "Ears" or "Tail" or "Hair" => (.05f, 45f, 1.8f),
            "Root" => (.05f, 20f, 1.25f),
            _ => (.03f, 25f, 1.5f),
        };

    internal static TransformValue Limit(string bone, TransformValue start, TransformValue value, int? tailTurn = null)
    {
        var (move, turn, size) = Range(bone, tailTurn);
        var dm = value.Move - start.Move;
        if (dm.Length() > move) dm = Vector3.Normalize(dm) * move;
        var dt = value.Turn - start.Turn;
        for (var i = 0; i < 3; i++) dt[i] = Math.Clamp(MathF.IEEERemainder(dt[i], 360), -turn, turn);
        var rotation = start.Turn + dt;
        for (var i = 0; i < 3; i++) rotation[i] = MathF.IEEERemainder(rotation[i], 360);
        var min = Vector3.Min(start.Size / size, start.Size * size);
        var max = Vector3.Max(start.Size / size, start.Size * size);
        return new(start.Move + dm, rotation, Vector3.Clamp(value.Size, min, max));
    }
    internal static TransformValue Safe(TransformValue start, TransformValue value)
    {
        if (!value.IsFinite) throw new InvalidDataException("Invalid transform.");
        return new(Vector3.Clamp(value.Move, Vector3.Min(start.Move, new(-1)), Vector3.Max(start.Move, new(1))),
            Vector3.Clamp(value.Turn, new(-180), new(180)),
            Vector3.Clamp(value.Size, Vector3.Min(start.Size, new(.05f)), Vector3.Max(start.Size, new(6))));
    }
}
