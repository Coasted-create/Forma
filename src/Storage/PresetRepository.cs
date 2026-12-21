using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Forma;

public sealed class SculptShape
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string Output { get; set; } = "{}";
    public string Document { get; set; } = "";
    public string Picture { get; set; } = "";
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
    public string? Feature { get; set; }
    public string Category { get; set; } = "";
    public List<string> Collections { get; set; } = [];
    public string Tags { get; set; } = "";
    public bool Favorite { get; set; }
    public DateTime SavedUtc { get; set; } = DateTime.UtcNow;
    public int Revision { get; set; } = 1;
    public List<SavedRevision> Versions { get; set; } = [];
}

public sealed record SavedRevision(int Revision, DateTime Utc, string Document, string Output, string Picture);
public sealed record RecoveryPoint(DateTime Utc, string Document);

internal sealed class CharacterLibrary
{
    public int Version { get; set; } = 2;
    public List<SculptShape> Shapes { get; set; } = [];
    public Guid? Worn { get; set; }
    public Guid? Compare { get; set; }
    public HashSet<string> Favorites { get; set; } = [];
    public List<RecoveryPoint> History { get; set; } = [];
}

internal static class AtomicFile
{
    // Write in the destination directory. Never delete the last good file before a replacement is ready.
    internal static void Write(string file, string text, long max, bool repairing = false)
    {
        var data = Encoding.UTF8.GetBytes(text);
        if (data.Length > max) throw new InvalidDataException("The document is too large.");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var fs = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                fs.Write(data);
                fs.Flush(true);
            }
            if (File.Exists(file))
            {
                var old = repairing ? file + "." + Guid.NewGuid().ToString("N") + ".damaged" : file + ".bak";
                File.Replace(temp, file, old, true);
            }
            else File.Move(temp, file);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    internal static string Read(string path, long max)
    {
        if (new FileInfo(path).Length > max) throw new InvalidDataException("Oversized document.");
        return File.ReadAllText(path, Encoding.UTF8);
    }

    internal static T? Load<T>(string file, long max, Func<string, T> parse, out bool recovered) where T : class
    {
        recovered = false;
        Exception? error = null;
        foreach (var candidate in new[] { file, file + ".bak" })
        {
            if (!File.Exists(candidate)) continue;
            try
            {
                var text = Read(candidate, max);
                var value = parse(text);
                recovered = candidate != file;
                if (recovered) Write(file, text, max, repairing: true);
                return value;
            }
            catch (NotSupportedException) { throw; }
            catch (Exception e) { error = e; }
        }
        if (error != null) throw new InvalidDataException("Neither document nor backup could be read.", error);
        return null;
    }
}

internal sealed class PresetRepository
{
    private const int LibraryMax = 48 * 1024 * 1024, DraftMax = 8 * 1024 * 1024;
    private readonly string _library, _draft;
    public CharacterLibrary Data { get; private set; } = new();
    public RecoveryPoint? Draft { get; private set; }
    public bool Recovered { get; private set; }
    public string DirectoryPath { get; }
    public ulong ContentId { get; }
    public PresetRepository(string root, ulong character)
    {
        if (character == 0) throw new ArgumentOutOfRangeException(nameof(character));
        ContentId = character;
        DirectoryPath = Path.Combine(root, "characters", character.ToString("X16"));
        _library = Path.Combine(DirectoryPath, "library.json");
        _draft = Path.Combine(DirectoryPath, "recovery.json");
        Data = AtomicFile.Load(_library, LibraryMax, DecodeLibrary, out var recovered) ?? new();
        Draft = AtomicFile.Load(_draft, DraftMax, DecodeDraft, out var restored);
        Recovered = recovered || restored;
    }

    private static CharacterLibrary DecodeLibrary(string text)
    {
        var root = ShapeCodec.ParseObject(text, LibraryMax);
        var version = (int?)root["Version"] ?? 1;
        if (version > 2) throw new NotSupportedException("A newer version of Forma is required.");
        if (version < 1 || root["Shapes"] is not JArray shapes || shapes.Count > 1000) throw new InvalidDataException();
        var library = root.ToObject<CharacterLibrary>(JsonSerializer.Create(ShapeCodec.Settings)) ?? throw new InvalidDataException();
        if (library.Shapes.Select(x => x.Id).Distinct().Count() != library.Shapes.Count || library.Favorites == null || library.History == null)
            throw new InvalidDataException();
        foreach (var shape in library.Shapes)
        {
            if (!CharacterPackage.ValidCollections(shape.Collections) || shape.Id == Guid.Empty || shape.Versions == null || shape.Versions.Count > 20 || shape.Name == null || shape.Name.Length > 96 ||
                shape.Tags == null || shape.Category == null || shape.Output == null || shape.Document == null || shape.Revision < 1) throw new InvalidDataException();
            if (version == 1)
            {
                var source = shapes[library.Shapes.IndexOf(shape)]!;
                if (shape.Document.Length == 0 && source["Hand"] is JObject hand)
                {
                    var legacy = new JObject { ["h"] = hand, ["s"] = source["Sliders"] ?? new JObject() };
                    shape.Document = LayerDocument.Parse(legacy.ToString(Formatting.None)).Snapshot();
                }
                else if (shape.Document.Length > 0) shape.Document = LayerDocument.Parse(shape.Document).Snapshot();
            }
            Validate(shape.Output, shape.Document, shape.Picture);
            FeatureLibrary.Validate(shape.Feature, shape.Output, shape.Document);
            foreach (var backup in shape.Versions)
            {
                Validate(backup.Output, backup.Document, backup.Picture);
                FeatureLibrary.Validate(shape.Feature, backup.Output, backup.Document);
            }
        }
        foreach (var h in library.History) LayerDocument.Parse(h.Document);
        library.Version = 2;
        return library;
        static void Validate(string output, string document, string picture)
        {
            ShapeCodec.ValidateBones(ShapeCodec.ParseObject(output));
            if (document.Length > 0) LayerDocument.Parse(document);
            if (picture.Length > 0 && !ValidPicture(picture)) throw new InvalidDataException();
        }
    }

    internal static bool ValidPicture(string name) => name.Length == 42 && name.StartsWith("shape-", StringComparison.Ordinal)
        && name.EndsWith(".jpg", StringComparison.Ordinal) && Guid.TryParseExact(name[6..^4], "N", out _);

    private static RecoveryPoint DecodeDraft(string text)
    {
        var root = ShapeCodec.ParseObject(text, DraftMax);
        if ((int?)root["Version"] > 2) throw new NotSupportedException();
        if ((int?)root["Version"] < 1) throw new InvalidDataException();
        var draft = root.ToObject<RecoveryPoint>(JsonSerializer.Create(ShapeCodec.Settings)) ?? throw new InvalidDataException();
        return draft with { Document = LayerDocument.Parse(draft.Document).Snapshot() };
    }
    public void Save() => AtomicFile.Write(_library, JsonConvert.SerializeObject(Data, ShapeCodec.Settings), LibraryMax);

    public void Autosave(string snapshot, bool history)
    {
        if (Draft?.Document != snapshot)
        {
            LayerDocument.Parse(snapshot);
            var draft = new RecoveryPoint(DateTime.UtcNow, snapshot);
            var root = JObject.FromObject(draft);
            root["Version"] = 2;
            AtomicFile.Write(_draft, root.ToString(Formatting.None), DraftMax);
            Draft = draft;
        }
        if (history && Data.History.FirstOrDefault()?.Document != snapshot)
        {
            var previous = Data.History.ToList();
            Data.History.Insert(0, Draft);
            while (Data.History.Count > 24 || Data.History.Count > 1 && Data.History.Sum(h => h.Document.Length) > 4 * 1024 * 1024)
                Data.History.RemoveAt(Data.History.Count - 1);
            try { Save(); } catch { Data.History = previous; throw; }
        }
    }
    public SculptShape Add(SculptShape shape)
    {
        FeatureLibrary.Validate(shape.Feature, shape.Output, shape.Document);
        ShapeCodec.ValidateBones(ShapeCodec.ParseObject(shape.Output));
        if (shape.Document.Length > 0) LayerDocument.Parse(shape.Document);
        if (shape.Picture.Length > 0 && !ValidPicture(shape.Picture)) throw new InvalidDataException("Invalid picture.");
        var name = ShapeCodec.CleanName(shape.Name);
        shape.Name = name;
        for (var i = 2; Data.Shapes.Any(x => x.Name.Equals(shape.Name, StringComparison.OrdinalIgnoreCase)); i++) shape.Name = $"{name} {i}";
        if (!CharacterPackage.ValidCollections(shape.Collections) || Data.Shapes.Count >= 1000 || Data.Shapes.Any(x => x.Id == shape.Id)) throw new InvalidDataException();
        Data.Shapes.Insert(0, shape);
        try { Save(); } catch { Data.Shapes.Remove(shape); throw; }
        return shape;
    }
    public void Update(SculptShape shape, string document, string output, string picture = "")
    {
        FeatureLibrary.Validate(shape.Feature, output, document);
        if (!Data.Shapes.Contains(shape)) throw new InvalidOperationException();
        if (document.Length > 0) LayerDocument.Parse(document);
        ShapeCodec.ValidateBones(ShapeCodec.ParseObject(output));
        if (picture.Length > 0 && !ValidPicture(picture)) throw new InvalidDataException();
        var prior = new SavedRevision(shape.Revision, shape.SavedUtc, shape.Document, shape.Output, shape.Picture);
        var versions = shape.Versions;
        shape.Versions = versions.Prepend(prior).Take(20).ToList();
        shape.Revision++;
        shape.SavedUtc = DateTime.UtcNow;
        shape.Document = document;
        shape.Output = output;
        shape.Picture = picture;
        try { Save(); }
        catch
        {
            (shape.Revision, shape.SavedUtc, shape.Document, shape.Output, shape.Picture) = prior;
            shape.Versions = versions;
            throw;
        }
    }
}
