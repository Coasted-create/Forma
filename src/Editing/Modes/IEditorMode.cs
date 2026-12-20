namespace Forma;

public enum EditorMode { Direct, Points, Precision, Sculpt, Sliders, Custom }
[Flags] public enum Tools { Surface = 1, Points = 2, Gizmo = 4, Brush = 8, Sliders = 16, Expert = 32, Multi = 64, Smart = 128 }
public enum EditSide { Both, Left, Right }
public enum Operation { Move, Scale, Rotate }
public enum AxisSpace { Local, Body, World }
public enum BrushTool { Pull, Inflate, Shrink, Smooth, Mask, Unmask }

internal interface IEditorMode
{
    EditorMode Mode { get; }
    string Label { get; }
    string Hint { get; }
    Tools ToolsFor(ModeSettings preferences);
}

public sealed class ModeSettings
{
    public float Sensitivity { get; set; } = 1;
    public Operation Operation { get; set; }
    public AxisSpace Space { get; set; } = AxisSpace.Body;
    public int LockedAxes { get; set; }
    public BrushTool Brush { get; set; }
    public float Radius { get; set; } = .04f;
    public float Strength { get; set; } = .65f;
    public float Hardness { get; set; } = .35f;
    public bool Smart { get; set; } = true;
    public float Spread { get; set; } = .45f;
    public bool MultiSelect { get; set; }
    public bool FaceSlidersOnly { get; set; }
    public bool OnlyFavorites { get; set; }
    public EditSide SliderSide { get; set; }
    public int SliderCategory { get; set; }
    public Tools Custom { get; set; } = Tools.Surface | Tools.Smart | Tools.Gizmo | Tools.Sliders;
    public HashSet<string> Groups { get; set; } = new(["lips", "eyes", "brows", "nose", "cheeks", "jaw", "face", "ears", "chest", "torso", "arms", "legs", "feet", "tail"]);
    public HashSet<string> Hidden { get; set; } = [];
}
