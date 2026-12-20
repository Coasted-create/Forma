using System.Numerics;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Forma;

internal static class ShapeCodec
{
    internal const int MaxChars = 4 * 1024 * 1024;
    internal const string Prefix = "FORMA2:";
    internal static readonly string[] Options = ["ChildScaling", "ChildScaleIndependent", "PropagateTranslation", "PropagateRotation", "PropagateScale"];
    internal static readonly JsonSerializerSettings Settings = new()
    {
        TypeNameHandling = TypeNameHandling.None,
        MetadataPropertyHandling = MetadataPropertyHandling.Ignore,
        MaxDepth = 32,
        DateParseHandling = DateParseHandling.None,
        CheckAdditionalContent = true,
        ObjectCreationHandling = ObjectCreationHandling.Replace
    };
    internal static JObject ParseObject(string text, int limit = MaxChars)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > limit) throw new InvalidDataException("Invalid document size.");
        using var reader = new JsonTextReader(new StringReader(text)) { MaxDepth = 32, DateParseHandling = DateParseHandling.None };
        var root = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
        if (reader.Read()) throw new InvalidDataException("Trailing data.");
        return root;
    }

    internal static bool IsBone(string? name)
        => name is { Length: > 0 and <= 128 } && !name.Any(c => char.IsControl(c) || c is '$' or '#' or '/' or '\\');

    internal static void ValidateBones(JObject bones, bool delta = false)
    {
        if (bones.Count > 4096) throw new InvalidDataException("Too many bones.");
        foreach (var p in bones.Properties())
        {
            if (!IsBone(p.Name) || p.Value is not JObject bone) throw new InvalidDataException("Invalid bone.");
            foreach (var attribute in bone.Properties())
            {
                if (attribute.Name is "Scaling" or "Translation" or "Rotation")
                {
                    var v = CheckedVector(attribute.Value, attribute.Name == "Rotation" ? 360 : 512);
                    if (delta && attribute.Name == "Scaling" && (v.X <= 0 || v.Y <= 0 || v.Z <= 0)) throw new InvalidDataException("Invalid scale.");
                }
                else if (attribute.Name == "Options" && delta && attribute.Value is JObject extra)
                {
                    foreach (var option in extra.Properties()) CheckOption(option);
                }
                else CheckOption(attribute);
            }
        }

        static Vector3 CheckedVector(JToken value, float max)
        {
            if (value is not JObject v || v.Count != 3 || v.Properties().Any(p => p.Name is not ("X" or "Y" or "Z") ||
                    p.Value.Type is not (JTokenType.Integer or JTokenType.Float) || !float.IsFinite((float)p.Value) || Math.Abs((float)p.Value) > max))
                throw new InvalidDataException("Invalid vector.");
            return TransformValue.Vec(v, 0);
        }
        static void CheckOption(JProperty p)
        {
            if (p.Name == "ChildScaling") CheckedVector(p.Value, 512);
            else if (!Options.Contains(p.Name) || p.Value.Type != JTokenType.Boolean) throw new InvalidDataException("Invalid bone option.");
        }
    }

    internal static JObject Baseline(string json)
    {
        if (ParseObject(json)["Bones"] is not JObject bones) throw new InvalidDataException("Missing profile bones.");
        ExpandIpcVectors(bones, true);
        ValidateBones(bones);
        return bones;
    }

    // IPC 6.4 uses DefaultValueHandling.Ignore. An omitted float in an existing
    // Vector3 is zero, including the zero axes of a one-axis translation.
    // Template files and Forma documents use explicit vectors instead.
    private static void ExpandIpcVectors(JObject bones, bool fromProfile)
    {
        foreach (var p in bones.Properties())
        {
            if (p.Value is not JObject bone) throw new InvalidDataException("Invalid transform.");
            foreach (var key in new[] { "Translation", "Rotation", "Scaling", "ChildScaling" })
            {
                if (bone[key] is JObject v)
                {
                    v["X"] ??= 0f;
                    v["Y"] ??= 0f;
                    v["Z"] ??= 0f;
                }
                else if (fromProfile && bone[key] == null && key is "Scaling" or "ChildScaling")
                {
                    // A completely omitted IPC scale deserializes as Vector3.Zero, not One.
                    bone[key] = TransformValue.Json(Vector3.Zero);
                }
            }
        }
    }

    internal static string Template(string name, JObject composed)
        => SculptMath.Pack("\u0007" + TemplateData(name, composed).ToString(Formatting.None));

    internal static JObject TemplateData(string name, JObject composed)
    {
        ValidateBones(composed);
        var bones = new JObject();
        foreach (var item in composed.Properties())
        {
            var b = (JObject)item.Value.DeepClone();
            TransformValue.Read(b).Write(bones, item.Name);
            var dst = (JObject)bones[item.Name]!;
            var independent = (bool?)b["ChildScaleIndependent"] ?? false;
            dst.Remove("ChildScaleIndependent");
            dst["ChildScalingIndependent"] = independent;
            if (independent) dst["ChildScaling"] = b["ChildScaling"] ?? TransformValue.Json(Vector3.One);
            else dst.Remove("ChildScaling");
            foreach (var flag in Options.Skip(2)) dst[flag] = (bool?)b[flag] ?? false;
        }
        var now = DateTimeOffset.UtcNow;
        var template = new JObject
        {
            ["Version"] = 7,
            ["UniqueId"] = Guid.NewGuid(),
            ["CreationDate"] = now,
            ["ModifiedDate"] = now,
            ["Name"] = CleanName(name),
            ["Bones"] = bones,
            ["IsWriteProtected"] = false,
            ["Source"] = 0
        };
        return template;
    }

    internal static string CleanName(string? name)
    {
        var safe = new string((name ?? "").Where(c => !char.IsControl(c) && c != '#').Take(72).ToArray()).Trim();
        return safe.Length > 0 ? safe : Loc.T("Shape");
    }

    internal static string Share(SculptShape shape)
    {
        var payload = new JObject { ["Name"] = shape.Name, ["Version"] = 2, ["Document"] = shape.Document, ["Bones"] = ParseObject(shape.Output) };
        if (shape.Feature != null) payload["Feature"] = shape.Feature;
        var text = payload.ToString(Formatting.None);
        if (System.Text.Encoding.UTF8.GetByteCount(text) > MaxChars) throw new InvalidDataException("Shape too large.");
        return Prefix + SculptMath.Pack(text);
    }

    public static SculptShape Read(string text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > MaxChars * 2) throw new InvalidDataException("Invalid clipboard size.");
        text = text.Trim();
        var forma = text.StartsWith(Prefix, StringComparison.Ordinal);
        var legacy = text.StartsWith("SCULPT1:", StringComparison.Ordinal);
        JObject root;
        if (forma || legacy)
            root = ParseObject(SculptMath.Unpack(text[(forma ? Prefix.Length : "SCULPT1:".Length)..]));
        else if (text.StartsWith('{')) root = ParseObject(text);
        else
        {
            var decoded = SculptMath.Unpack(text);
            if (decoded.Length < 2 || decoded[0] is < (char)4 or > (char)7) throw new InvalidDataException("Unsupported Customize+ version.");
            root = ParseObject(decoded[1..]);
            if ((int?)root["Version"] != decoded[0]) throw new InvalidDataException("Header mismatch.");
        }
        if (forma && (int?)root["Version"] != 2 || !legacy && !forma && root["Version"] != null && (int)root["Version"]! is < 4 or > 7)
            throw new InvalidDataException("Unknown version.");
        if (root[legacy ? "o" : "Bones"] is not JObject bones) throw new InvalidDataException("Missing shape.");
        foreach (var property in bones.Properties())
        {
            if (property.Value is not JObject bone) throw new InvalidDataException();
            if (bone["ChildScalingIndependent"] is { } child)
            {
                if (bone["ChildScaleIndependent"] != null) throw new InvalidDataException("Duplicate child scale setting.");
                bone.Remove("ChildScalingIndependent");
                bone["ChildScaleIndependent"] = child;
            }
        }
        if (legacy || !forma && root["Version"] == null) ExpandIpcVectors(bones, false);
        ValidateBones(bones);
        var document = forma ? (string?)root["Document"] ?? "" : "";
        if (document.Length > 0) document = LayerDocument.Parse(document).Snapshot();
        if (document.Length == 0 && bones.Count == 0) throw new InvalidDataException("Empty template.");
        var feature = forma ? (string?)root["Feature"] : null;
        var output = bones.ToString(Formatting.None);
        FeatureLibrary.Validate(feature, output, document);
        return new SculptShape { Name = CleanName((string?)root[legacy ? "n" : "Name"]), Output = output, Document = document, Feature = feature };
    }
}
