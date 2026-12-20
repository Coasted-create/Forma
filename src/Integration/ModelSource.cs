namespace Forma;

/// <summary>Read the currently loaded resource or an absolute local mod file. Models are never written back.</summary>
internal static class ModelSource
{
    internal const int PerFile = 32 * 1024 * 1024;
    internal const int PerCharacter = 128 * 1024 * 1024;
    internal static byte[]? Read(string path, Func<string, byte[]?> game, int remaining)
        => ReadResource(path, game, remaining, ".mdl");
    internal static byte[]? ReadFit(string path, Func<string, byte[]?> game)
        => ReadResource(path, game, 8 * 1024 * 1024, ".pbd");
    private static byte[]? ReadResource(string path, Func<string, byte[]?> game, int remaining, string extension)
    {
        if (remaining <= 0 || string.IsNullOrWhiteSpace(path) || !path.EndsWith(extension, StringComparison.OrdinalIgnoreCase)) return null;
        int limit = Math.Min(remaining, PerFile);
        var normalized = path.Replace('\\', '/');
        if (normalized.StartsWith("//", StringComparison.Ordinal) || normalized.Split('/').Any(s => s == "..")) return null;
        if (!Path.IsPathRooted(path))
        {
            if (path.Contains(':')) return null;
            var bytes = game(path);
            return bytes != null && bytes.Length <= limit ? bytes : null;
        }
        if (!Path.IsPathFullyQualified(path) || path.Length < 4 || path[1] != ':' || path.AsSpan(2).Contains(':')) return null;
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var length = stream.Length;
        if (length > limit) return null;
        var data = new byte[(int)length];
        stream.ReadExactly(data);
        return data;
    }
}
