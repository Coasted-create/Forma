using System.Numerics;

namespace Forma;

// Keep the calibration with the layer. Asynchronous mesh loading, an outfit
// change or a later session must not silently change a saved slider response.
internal static class AdaptiveFace
{
    internal static bool Supports(string key) => key is
        "eyes" or "eyehigh" or "eyewide" or "lidup" or "liddown" or "eyeouter" or
        "upperlip" or "lowerlip" or "lips" or "lipsout" or "mouth" or "corners" or "mouthup" or
        "cheeks" or "cheekhigh" or "cheekwide" or "cheekout" or "chinwide" or "chinout" or
        "nose" or "nosewide" or "noseup" or "noseout" or "nostrils" or "nosetip" or "bridge" or
        "brows" or "browsouter" or "browsinner" or "browsapart" or "browsout";

    internal static bool Lid(string name) =>
        name.StartsWith("j_f_mabup_", StringComparison.Ordinal) ||
        name.StartsWith("j_f_mabdn_", StringComparison.Ordinal);

    internal static bool Extra(string key, string name) =>
        (key is "eyehigh" or "eyewide" or "eyes") && Lid(name);

    internal static bool HasSliders(EditLayer layer) =>
        layer.Sliders.Keys.Any(Supports) || layer.Exclusions.Keys.Any(Supports);

    internal static Dictionary<string, float>? Snapshot(IReadOnlyDictionary<string,float>? mesh)
    {
        if (mesh == null) return null;
        var result = new Dictionary<string, float>(StringComparer.Ordinal);
        foreach (var (name, weight) in mesh)
        {
            if (!name.StartsWith("j_f_", StringComparison.Ordinal) || !ShapeCodec.IsBone(name) ||
                !float.IsFinite(weight) || weight < .02f || weight > 1 || result.Count >= 512) continue;
            if (Sculptor.Sliders.Any(s => Supports(s.Key) && s.Has(name)))
                result[name] = MathF.Round(weight, 4);
        }
        return result.Count == 0 ? null : result;
    }

    // Scale is a logarithmic change along anatomical axes. Translation is in
    // millimetres, converted once before the ordinary local-axis transform.
    internal static (Vector3 Size, Vector3 Move) Response(Sculptor.Slider slider, string name,
        float weight, float side, float front)
    {
        var size = slider.Size;
        var mm = (slider.Move + new Vector3(side * slider.Outward, 0, front * slider.Forward)) * 1000;
        float gain = 1 + .35f * Math.Clamp((.85f - weight) / .60f, 0, 1);
        switch (slider.Key)
        {
            case "eyehigh" or "eyewide" or "eyes" when Lid(name):
                bool upper = name.StartsWith("j_f_mabup_", StringComparison.Ordinal);
                bool inner = name.Contains("in_", StringComparison.Ordinal);
                bool outer = name.Contains("out_", StringComparison.Ordinal);
                float y = slider.Key == "eyewide" ? 0 : (upper ? 1.65f : -1.05f) * (inner ? .55f : outer ? .8f : 1);
                float x = slider.Key == "eyehigh" ? 0 : side * (outer ? 1.8f : inner ? -1.1f : 0);
                mm = new(x, y, 0);
                size = new(slider.Key == "eyehigh" ? 0 : .10f, slider.Key == "eyewide" ? 0 : .09f, 0);
                break;
            case "lidup" or "liddown" or "eyeouter":
                mm *= name.Contains("in_", StringComparison.Ordinal) ? 1.35f : 1.85f;
                size = new(0, .08f, .035f);
                break;
            case "upperlip" or "lowerlip" or "lips":
                bool top = name.StartsWith("j_f_u", StringComparison.Ordinal);
                bool bottom = name.StartsWith("j_f_d", StringComparison.Ordinal);
                // Avoid pulling the lip seam apart. Project the centre forward;
                // let the outer segments taper toward the corners.
                float taper = name.Contains("_02", StringComparison.Ordinal) ? .65f : 1;
                mm = new(0, (top ? .38f : bottom ? -.38f : 0) * taper, 1.55f * front * taper);
                size = new(.16f, .33f, .27f);
                break;
            case "cheekhigh":
                mm = new(0, 3.25f, .6f * front);
                size = new(.045f, .085f, .055f);
                break;
            case "cheekout" or "cheekwide":
                mm *= 2;
                size = slider.Key == "cheekout" ? new(.04f, .04f, .13f) : new(.13f, .04f, .04f);
                break;
            case "cheeks":
                mm = new(side * 1.25f, .45f, front * 1.45f);
                size = new(.21f);
                break;
            case "chinwide":
                size = new(.32f, 0, .035f);
                mm = new(side * .75f, 0, 0);
                break;
            case "nosewide" or "nose":
                mm = new(side * 1.4f, 0, slider.Key == "nose" ? front * .8f : 0);
                size *= 1.22f;
                break;
            default:
                mm *= 1.55f;
                size *= 1.22f;
                break;
        }
        return (size * gain, mm * (.001f * gain));
    }
}

public sealed partial class Sculptor
{
    internal void PrepareFace(EditLayer layer, string key)
    {
        if (layer.FaceWeightsV1 == null && AdaptiveFace.Supports(key) && !AdaptiveFace.HasSliders(layer))
            layer.FaceWeightsV1 = AdaptiveFace.Snapshot(FaceWeights);
    }

    internal bool AdaptCurrentFace()
    {
        if (!Editable || InGesture || Blending || Evolving || !AdaptiveFace.HasSliders(Layer) ||
            AdaptiveFace.Snapshot(FaceWeights) is not { } weights) return false;
        var candidate = LayerDocument.Parse(Document.Snapshot());
        candidate.Current.FaceWeightsV1 = weights;
        var request = new AssistantEdit("Adaptive face", new(), [], Layer.Id);
        if (CheckChange(candidate, Compose(), request, out _) != null) return false;
        Checkpoint("Adaptive face");
        Document = candidate;
        Changed();
        return true;
    }
}
