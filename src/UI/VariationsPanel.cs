// Modified for Forma, based on Sculpt+ by Coasted-create and contributors (Apache-2.0).
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Windowing;

namespace Forma;

public sealed partial class SculptWindow
{
    private static string SliderLabel(string key)
        => key switch
        {
            "lips" => Loc.T("Fuller lips"),
            "mouth" => Loc.T("Wider mouth"),
            "eyes" => Loc.T("Bigger eyes"),
            "eyesapart" => Loc.T("Eyes further apart"),
            "eyesup" => Loc.T("Eyes higher"),
            "brows" => Loc.T("Brows higher"),
            "nose" => Loc.T("Bigger nose"),
            "cheeks" => Loc.T("Fuller cheeks"),
            "jaw" => Loc.T("Wider jaw"),
            "chin" => Loc.T("Longer chin"),
            "head" => Loc.T("Bigger head"),
            "ears" => Loc.T("Bigger ears"),
            "chest" => Loc.T("Bigger chest"),
            "waist" => Loc.T("Wider waist"),
            "hips" => Loc.T("Wider hips"),
            "shoulders" => Loc.T("Broader upper body"),
            "arms" => Loc.T("Thicker arms"),
            "thighs" => Loc.T("Thicker thighs"),
            "calves" => Loc.T("Thicker calves"),
            "hands" => Loc.T("Bigger hands"),
            "feet" => Loc.T("Bigger feet"),
            "tail" => Loc.T("Bigger tail"),
            "eyewide" => Loc.T("Wider eyes"),
            "eyehigh" => Loc.T("Taller eyes"),
            "iris" => Loc.T("Bigger iris"),
            "eyeouter" => Loc.T("Outer corners higher"),
            "lidup" => Loc.T("Upper lid higher"),
            "liddown" => Loc.T("Lower lid lower"),
            "browsouter" => Loc.T("Outer brows higher"),
            "browsinner" => Loc.T("Inner brows higher"),
            "browsapart" => Loc.T("Brows further apart"),
            "browsout" => Loc.T("Brows further out"),
            "nosewide" => Loc.T("Wider nose"),
            "nostrils" => Loc.T("Wider nostrils"),
            "noseup" => Loc.T("Nose higher"),
            "noseout" => Loc.T("Nose further out"),
            "bridge" => Loc.T("Bridge further out"),
            "upperlip" => Loc.T("Fuller upper lip"),
            "lowerlip" => Loc.T("Fuller lower lip"),
            "corners" => Loc.T("Corners of the mouth higher"),
            "mouthup" => Loc.T("Mouth higher"),
            "lipsout" => Loc.T("Lips further out"),
            "cheekhigh" => Loc.T("Cheekbones higher"),
            "cheekwide" => Loc.T("Cheeks further apart"),
            "cheekout" => Loc.T("Cheekbones further out"),
            "chinwide" => Loc.T("Wider chin"),
            "chinout" => Loc.T("Chin further out"),
            "earslong" => Loc.T("Longer ears"),
            "earsapart" => Loc.T("Ears further apart"),
            "facewidth" => Loc.T("Face width"),
            "noselength" => Loc.T("Nose length"),
            "eyetilt" => Loc.T("Eye tilt"),
            "ribcage" => Loc.T("Rib cage"),
            "pelvis" => Loc.T("Pelvis"),
            "seat" => Loc.T("Buttocks"),
            "armlength" => Loc.T("Arm length"),
            "shoulderwidth" => Loc.T("Shoulder width"),
            "upperarms" => Loc.T("Upper arm thickness"),
            "nosetip" => Loc.T("Nose tip projection"),
            "forearms" => Loc.T("Forearms"),
            "leglength" => Loc.T("Leg length"),
            "handwidth" => Loc.T("Hand width"),
            "handlength" => Loc.T("Hand length"),
            "footwidth" => Loc.T("Foot width"),
            "footlength" => Loc.T("Foot length"),
            _ => Loc.T("Taller"),
        };

    private static string PresetLabel(string key)
        => key switch
        {
            "softer" => Loc.T("Softer"),
            "sharper" => Loc.T("Sharper"),
            "doll" => Loc.T("Doll-like"),
            "mature" => Loc.T("More mature"),
            "curvier" => Loc.T("Curvier"),
            "athletic" => Loc.T("Athletic"),
            _ => Loc.T("Slender"),
        };

    private void DrawRandomizer(float s)
    {
        var i = 0;
        foreach (var region in Sculptor.Regions)
        {
            var on = _regions.Contains(region.Key);
            if (ImGui.Checkbox(RegionLabel(region.Key) + "##r" + region.Key, ref on))
            {
                if (on)
                    _regions.Add(region.Key);
                else
                    _regions.Remove(region.Key);
            }

            if (++i % 2 == 1)
                ImGui.SameLine(190 * s);
        }

        if (i % 2 == 1)
            ImGui.NewLine();
        ImGui.SetNextItemWidth(160 * s);
        ImGui.SliderFloat(Loc.T("How much") + "##strength", ref _strength, 0.2f, 3f, _strength < 0.7f ? Loc.T("a touch") : _strength < 1.5f ? Loc.T("visible") : _strength < 2.3f ? Loc.T("bold") : Loc.T("wild"));
        ImGui.TextColored(Theme.Faint, Sculptor.Locked.Count > 0 ? Loc.F("{0} part(s) locked", Sculptor.Locked.Count) : Loc.T("Unticked parts stay as they are."));
        if (Sculptor.Locked.Count > 0)
        {
            ImGui.SameLine();
            if (ImGui.SmallButton(Loc.T("Unlock all")))
            {
                Sculptor.Checkpoint("Unmask");
                Sculptor.Locked.Clear();
                Sculptor.Changed();
            }
        }

        if (Sculptor.Evolving)
        {
            DrawEvolve(s);
            return;
        }

        ImGui.Checkbox(Loc.T("On top of how it looks now"), ref _fromCurrent);
        Tip(Loc.T("Off: every roll starts from how the character was when you began, so rolls don't pile up. On: each roll changes what is there."));
        if (Theme.Button(Loc.T("Roll"), new Vector2(0, 0), Theme.Kind.Primary, FontAwesomeIcon.Dice, _regions.Count > 0, "##roll"))
            Sculptor.Randomize(_regions, _strength, _fromCurrent);
        Tip(Loc.T("Changes the ticked parts a little at random, both sides the same. Undo takes a roll back."));
        ImGui.SameLine();
        if (Theme.Button(Loc.T("Evolve"), new Vector2(0, 0), Theme.Kind.Secondary, FontAwesomeIcon.Seedling, _regions.Count > 0, "##evolve"))
        {
            Sculptor.EvolveStart(_regions, _strength, 4);
            _evolvePlay = true;
            _evolveNext = DateTime.UtcNow.AddSeconds(1.6);
        }

        Tip(Loc.T("Shows you four variations of how the character looks now, one after another. You take the one you like best, and the next four vary around that one, a little less each round. A few rounds usually land somewhere good."));
    }

    private void DrawEvolve(float s)
    {
        ImGui.Separator();
        ImGui.TextColored(Theme.Accent, Loc.F("Evolve · round {0}", Sculptor.EvolveRound));
        for (var k = 0; k < Sculptor.EvolveCount; ++k)
        {
            if (k > 0)
                ImGui.SameLine(0, 4 * s);
            var on = Sculptor.EvolveShown == k;
            ImGui.PushStyleColor(ImGuiCol.Button, on ? Theme.AccentDeep : Theme.Card);
            if (ImGui.Button($"  {k + 1}  ##evo{k}"))
            {
                Sculptor.EvolveShow(k);
                _evolvePlay = false;
            }

            ImGui.PopStyleColor();
        }

        ImGui.SameLine(0, 10 * s);
        if (ImGui.SmallButton((Sculptor.EvolveShown < 0 ? "> " : string.Empty) + Loc.T("Before these") + "##evoparent"))
        {
            Sculptor.EvolveShow(-1);
            _evolvePlay = false;
        }

        Tip(Loc.T("The one these four came from, to compare."));
        ImGui.SameLine();
        ImGui.Checkbox(Loc.T("Show in turn"), ref _evolvePlay);

        if (Theme.Button(Loc.T("Take this one"), new Vector2(0, 0), Theme.Kind.Primary, FontAwesomeIcon.Check, Sculptor.EvolveShown >= 0, "##evopick"))
        {
            Sculptor.EvolvePick();
            _evolvePlay = true;
            _evolveNext = DateTime.UtcNow.AddSeconds(1.6);
        }

        Tip(Loc.T("The one you see becomes the new starting point, and four new variations are made around it."));
        ImGui.SameLine();
        if (Theme.Button(Loc.T("None of these"), new Vector2(0, 0), Theme.Kind.Ghost, FontAwesomeIcon.Redo, true, "##evoagain"))
        {
            Sculptor.EvolveAgain();
            _evolveNext = DateTime.UtcNow.AddSeconds(1.6);
        }

        ImGui.SameLine();
        if (Theme.Button(Loc.T("Done"), new Vector2(0, 0), Theme.Kind.Ghost, FontAwesomeIcon.Stop, true, "##evodone"))
            Sculptor.EvolveEnd(true);
        Tip(Loc.T("Ends evolving and keeps what you see now."));
    }

    /// <summary> While "Show in turn" is on, the next variation goes on every second and a half. </summary>
    private void EvolveTick()
    {
        if (!Sculptor.Evolving || !_evolvePlay || Sculptor.EvolveCount == 0 || DateTime.UtcNow < _evolveNext)
            return;
        _evolveNext = DateTime.UtcNow.AddSeconds(1.6);
        Sculptor.EvolveShow((Math.Max(Sculptor.EvolveShown, -1) + 1) % Sculptor.EvolveCount);
    }

    private static string RegionLabel(string key)
        => key switch
        {
            "lips" => Loc.T("Lips"),
            "eyes" => Loc.T("Eyes and brows"),
            "nose" => Loc.T("Nose"),
            "cheeks" => Loc.T("Cheeks and jaw"),
            "ears" => Loc.T("Ears"),
            "chest" => Loc.T("Chest"),
            "torso" => Loc.T("Waist and hips"),
            "limbs" => Loc.T("Arms and legs"),
            "tail" => Loc.T("Tail"),
            _ => Loc.T("Overall size"),
        };

    // ---- left and right ----

    private void DrawSides()
    {
        if (ImGui.SmallButton(Loc.T("Make the right side like the left")))
            Sculptor.MirrorSide(true);
        Tip(Loc.T("Copies what you changed by hand on the character's left side onto its right side, mirrored. For when \"Both sides together\" was off for a while and the face has gone lopsided."));
        if (ImGui.SmallButton(Loc.T("Make the left side like the right")))
            Sculptor.MirrorSide(false);
        if (ImGui.SmallButton(Loc.T("Balance pairs"))) Sculptor.BalancePairs();
        Tip(Loc.T("Average hand edits on this layer. Masked pairs and regions excluded from symmetry are skipped."));
        if (ImGui.SmallButton(Loc.T("A touch of asymmetry")))
            Sculptor.TouchOfAsymmetry();
        Tip(Loc.T("Nudges face parts by a hair, each on one side only (a quarter of a millimetre, a percent in size): real faces are not mirror images. Click again for a little more."));
    }

    // ---- blending ----

    private void DrawBlend(float s)
    {
        var shapes = Sculptor.Library.Shapes;
        if (_blendTarget >= shapes.Count)
            _blendTarget = -1;
        var current = _blendTarget < 0 ? Loc.T("How it started") : shapes[_blendTarget].Name;
        ImGui.SetNextItemWidth(200 * s);
        if (ImGui.BeginCombo(Loc.T("Towards") + "##blendto", current))
        {
            if (ImGui.Selectable(Loc.T("How it started"), _blendTarget < 0))
                Pick(-1);
            for (var i = 0; i < shapes.Count; ++i)
                if (ImGui.Selectable(shapes[i].Name + "##bt" + i, _blendTarget == i))
                    Pick(i);
            ImGui.EndCombo();
        }

        ImGui.SetNextItemWidth(200 * s);
        var pct = _blend * 100f;
        if (ImGui.SliderFloat(Loc.T("How far") + "##blend", ref pct, -50f, 150f, "%.0f %%"))
        {
            if (!Sculptor.Blending)
                Sculptor.BeginBlend(_blendTarget < 0 ? null : shapes[_blendTarget]);
            _blend = pct / 100f;
            Sculptor.SetBlend(_blend);
        }

        Tip(Loc.T("0 %: how it looks now. 100 %: the other shape. In between: a mix, so you can take a third of a roll you half like. Below 0 or above 100 goes further than either."));
        if (Sculptor.Blending)
        {
            ImGui.SameLine();
            if (ImGui.SmallButton(Loc.T("Done") + "##blenddone"))
            {
                Sculptor.EndBlend();
                _blend = 0;
            }
        }
        else if (_blend != 0)
            _blend = 0;

        void Pick(int index)
        {
            if (Sculptor.Blending)
                Sculptor.EndBlend();
            _blendTarget = index;
            _blend = 0;
        }
    }

    // ---- expressions ----

    private void DrawExpressions()
    {
        if(Sculptor.Actor is { InPose:true })
        {
            Wrapped(Theme.Muted,Loc.T("In GPose, test expressions on the Face Studio model. Your in-game expression stays unchanged."));
            foreach(var expression in Enum.GetValues<StudioExpression>())
            {
                if(expression!=StudioExpression.Current && ImGui.GetContentRegionAvail().X>220*Theme.S &&
                    ImGui.GetItemRectMax().X<ImGui.GetWindowPos().X+ImGui.GetWindowWidth()-135*Theme.S)ImGui.SameLine();
                if(ImGui.SmallButton(Loc.Name(expression)+"##poseExpr"))
                {
                    _benchOpen=true;
                    _expression=expression;
                }
            }
            return;
        }
        ImGui.TextColored(Theme.Faint, Loc.T("Plays one of your expressions, so you see the face move. Others near you see it too."));
        var first = true;
        foreach (var (label, command) in new[]
                 {
                     (Loc.T("Smile"), "/smile motion"), (Loc.T("Grin"), "/grin motion"), (Loc.T("Surprised"), "/surprised motion"),
                     (Loc.T("Angry"), "/angry motion"), (Loc.T("Sad"), "/sad motion"), (Loc.T("Kiss"), "/blowkiss motion"),
                     (Loc.T("Neutral"), "/straightface motion"),
                 })
        {
            if (!first && ImGui.GetContentRegionAvail().X > 160 * Theme.S && ImGui.GetItemRectMax().X < ImGui.GetWindowPos().X + ImGui.GetWindowWidth() - 135 * Theme.S) ImGui.SameLine();
            first = false;
            if (ImGui.SmallButton(label + "##expr" + command))
            {
                Sculptor.LetMove(4); // (frozen would freeze the expression too)
                GameChat.Run(command);
            }
        }
    }

    private void PictureTick(Dictionary<string, LiveBone> bones)
    {
        if (_pictureFor is null || --_pictureIn > 0)
            return;
        var shape = _pictureFor;
        _pictureFor = null;
        if (!Config.CapturePictures || !Sculptor.StorageReady || !Sculptor.Library.Shapes.Contains(shape) ||
            _captureEdit != Sculptor.Revision || _captureRevision != shape.Revision || Sculptor.ShowOriginal || Sculptor.Compare != null)
            return;

        var viewport = ImGui.GetMainViewport();
        var min = new Vector2(float.MaxValue);
        var max = new Vector2(float.MinValue);
        var any = 0;
        foreach (var bone in bones.Values)
        {
            if (shape.Feature is { } area ? !FeatureLibrary.Matches(area, bone.Name) : !IsFace(bone.Name)) continue;
            if (!_viewport.WorldToScreen(AtSkin(bone).World, out var at)) continue;
            at -= viewport.Pos;
            min = Vector2.Min(min, at);
            max = Vector2.Max(max, at);
            any++;
        }

        if (any < (shape.Feature == null ? 4 : 2)) return;

        // a square, a good deal larger than the dots span (they sit between brows and chin; hair and ears want room)
        var centre = (min + max) / 2;
        if (shape.Feature == null) centre.Y -= (max.Y - min.Y) * .25f;
        var half = MathF.Max(18, MathF.Max(max.X - min.X, max.Y - min.Y) * (shape.Feature == null ? 1.15f : .76f));
        if (shape.Feature != null && (centre.X < half || centre.Y < half ||
            centre.X + half > viewport.Size.X || centre.Y + half > viewport.Size.Y)) return;
        _plugin.Pictures.Take(shape, viewport.ID, viewport.Size, centre - new Vector2(half), centre + new Vector2(half));
    }

    private static void Wrapped(Vector4 colour, string text)
    {
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X);
        ImGui.TextColored(colour, text);
        ImGui.PopTextWrapPos();
    }

    private static void Tip(string text)
    {
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(text);
    }
}
