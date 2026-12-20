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
    internal static bool ValidResource(string path, string extension)
    {
        if (string.IsNullOrWhiteSpace(path) || !path.EndsWith(extension, StringComparison.OrdinalIgnoreCase)) return false;
        var normalized = path.Replace('\\', '/');
        if (normalized.StartsWith("//", StringComparison.Ordinal) || normalized.Split('/').Any(s => s == "..")) return false;
        if (!Path.IsPathRooted(path)) return !path.Contains(':');
        return Path.IsPathFullyQualified(path) && path.Length >= 4 && path[1] == ':' && !path.AsSpan(2).Contains(':') &&
            new DriveInfo(Path.GetPathRoot(path)!).DriveType is DriveType.Fixed or DriveType.Removable;
    }

    internal static byte[]? ReadResource(string path, Func<string, byte[]?> game, int remaining, string extension)
    {
        if (remaining <= 0 || !ValidResource(path, extension)) return null;
        int limit = Math.Min(remaining, PerFile);
        if (!Path.IsPathRooted(path))
        {
            var bytes = game(path);
            return bytes != null && bytes.Length <= limit ? bytes : null;
        }
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var length = stream.Length;
        if (length > limit) return null;
        var data = new byte[(int)length];
        stream.ReadExactly(data);
        return data;
    }
}
