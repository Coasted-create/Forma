using System.Numerics;
using System.Reflection;
using Forma;

internal static class DirectSculptTests
{
    internal static void Run(Action<string, bool> check)
    {
        const string upper = "j_f_mabup_01_l", outer = "j_f_mabup_02out_l", lower = "j_f_mabdn_01_l",
            iris = "j_f_eyepuru_l", upperLip = "j_f_ulip_01_l", lowerLip = "j_f_dlip_01_l",
            nose = "j_f_hana", bridge = "j_f_uhana", wing = "j_f_hana_l";
        var skin = new Dictionary<string, Vector3>
        {
            [upper] = new(.030f, 1.610f, .1f), [outer] = new(.039f, 1.610f, .1f),
            [lower] = new(.030f, 1.609f, .1f), [iris] = new(.030f, 1.608f, .1f),
            ["j_f_mabup_01_r"] = new(.028f, 1.61f, .1f),
            [upperLip] = new(.004f, 1.552f, .1f), [lowerLip] = new(.004f, 1.551f, .1f),
            ["j_f_umlip_02_l"] = new(.012f, 1.552f, .1f),
            [nose] = new(0, 1.58f, .12f), [bridge] = new(0, 1.59f, .11f), [wing] = new(.007f, 1.58f, .11f)
        };
        // The eye controls share a pivot but influence distinct parts of the skin.
        var pose = skin.ToDictionary(x => x.Key, x =>
        {
            var p = AnatomyGroups.GroupOf(x.Key) == "eyes" ? new Vector3(.030f, 1.61f, .08f) : x.Value;
            return new LiveBone(x.Key, p, p, Quaternion.Identity);
        });
        Dictionary<string, float> Pull(string name, Influence[]? hit = null, HashSet<string>? locked = null) =>
            SmartSculptService.Weights(pose[name], pose, hit, 1, true, skin: skin, locked: locked);
        var lid = Pull(upper, [new(upper, .4f), new(lower, .4f), new(iris, .2f)]);
        check("direct: a closed upper lid spreads along its skin, excluding iris, lower lid and opposite side",
            lid.Count == 2 && lid[upper] == 1 && lid[outer] is > 0 and < .7f);
        check("direct: moving the iris does not stretch either eyelid", Pull(iris, [new(upper, .8f), new(iris, .2f)]).Count == 1);
        var lips = Pull(upperLip, [new(upperLip, .45f), new(lowerLip, .55f)]);
        check("direct: upper lip cannot pull the lower lip along a closed seam",
            lips.Count == 2 && lips.ContainsKey("j_f_umlip_02_l") && Pull(lowerLip).Count == 1);
        check("direct: detailed bridge and nostril edits stay local while the main nose still spreads",
            Pull(bridge).Count == 1 && Pull(wing).Count == 1 && Pull(nose).Count == 3);
        check("direct: a masked primary cannot redirect a drag to unmasked neighbors",
            Pull(upper, [new(outer, 1)], [upper]).Count == 1 && Pull(nose, locked: [nose]).Count == 1);
        check("direct: a masked neighbor is excluded from all smart influences",
            !Pull(bridge, locked: [nose]).ContainsKey(nose) && Pull(upper, [new(outer, 1)], [outer]).Count == 1);
        skin[outer] += new Vector3(.002f, 0, 0);
        check("direct: spread decreases with distance on the moving skin", Pull(upper)[outer] < lid[outer]);
        skin.Remove(outer);
        check("direct: a missing anchor falls back to paired pivots", Pull(upper).Count == 1);
    }

    internal static void CheckNudges(Action<string, bool> check, SculptWindow window, Sculptor editor)
    {
        const string nose = "j_f_hana", eye = "j_f_eye_l";
        var nudge = typeof(SculptWindow).GetMethod("NudgeSelection", BindingFlags.NonPublic | BindingFlags.Instance)!;
        void Step(string name, Vector2 dir, int depth = 0) => nudge.Invoke(window, [editor.Live[name], dir, depth]);
        var before = editor.Document.Snapshot();
        int prior = editor.History.Count;
        Step(nose, Vector2.Zero, -1);
        Step(nose, Vector2.Zero, -1);
        check("direct: repeated depth steps move 0.4 mm toward the camera in one gesture",
            Vector3.Distance(editor.Get(nose).Move, new(0, 0, .0004f)) < .000001f &&
            editor.History.Count == prior + 1 && editor.Layer.Hand.Count == 1 && !editor.InGesture);
        var noseOnly = editor.Document.Snapshot();
        Step(eye, Vector2.Zero, -1);
        editor.Undo();
        check("direct: a new target gets its own undo step", editor.Document.Snapshot() == noseOnly);
        Step(eye, Vector2.Zero, -1);
        check("direct: stepping again after undo creates a fresh edit", !editor.CanRedo && editor.History.Count == prior + 2);
        editor.Undo();
        Step(nose, Vector2.UnitX);
        check("direct: a screen step preserves the depth edit", Vector3.Distance(editor.Get(nose).Move, new(.0002f, 0, .0004f)) < .000001f);
        editor.Undo();
        editor.Undo();
        check("direct: undo restores all previous facial values", editor.Document.Snapshot() == before);
    }
}
