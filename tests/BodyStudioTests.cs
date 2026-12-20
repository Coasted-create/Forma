using System.Numerics;
using System.Reflection;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures.TextureWraps;
using Forma;
using Forma.Model;

internal static class BodyStudioTests
{
    internal static void Run(Action<string, bool> check)
    {
        EquipmentFitTests.Basic(check);
        static LiveBone Bone(string name, Vector3 centre, string? parent = null)
            => new(name, centre, centre, Quaternion.Identity) { Parent = parent };
        var live = new Dictionary<string, LiveBone>(StringComparer.Ordinal)
        {
            ["j_kosi"] = Bone("j_kosi", Vector3.Zero),
            ["j_kao"] = Bone("j_kao", Vector3.UnitY, "j_kosi")
        };
        foreach (var side in new[] { "_l", "_r" })
        {
            var x = side == "_l" ? .2f : -.2f;
            void Add(string name, Vector3 p, string parent)
                => live[name + side] = Bone(name + side, p, parent);
            Add("j_ude_a", new(x, .8f, 0), "j_kosi");
            Add("j_ude_b", new(x, .5f, 0), "j_ude_a" + side);
            Add("n_hte", new(x, .25f, .15f), "j_ude_b" + side);
            Add("j_te", new(x, .2f, .18f), "n_hte" + side);
            Add("mod", new(x, .2f, .20f), "j_te" + side);
        }
        live["mod_r"] = live["mod_r"] with { ModelScale = new(1, 1.15f, 1.5f) };
        var original = live.ToDictionary();
        var t = StudioRig.Pose(live, StudioPose.T, out var ok);
        var a = StudioRig.Pose(live, StudioPose.A, out var okA);
        check("body studio: separate pose copies and mirrored arm chains", ok && okA &&
            Math.Abs(t["n_hte_l"].Model.Y - .8f) < 1e-5f && t["n_hte_r"].Model.X < -.76f &&
            a["n_hte_l"].Model.Y is > .25f and < .55f && a["n_hte_l"].Model.X > .5f &&
            a["j_kao"] == live["j_kao"] && live.SequenceEqual(original));
        check("body studio: preserve relative lengths and modded child scales",
            Math.Abs(Vector3.Distance(t["j_te_r"].Model, t["mod_r"].Model) - .02f) < 1e-5f &&
            t["mod_r"].ModelScale == live["mod_r"].ModelScale &&
            Math.Abs(t["mod_r"].ModelRotation.Length() - 1) < 1e-5f);
        var incomplete = live.Where(x => x.Key != "j_ude_b_l").ToDictionary();
        var fallback = StudioRig.Pose(incomplete, StudioPose.T, out var supported);
        check("body studio: missing joints fall back to the full live pose", !supported &&
            fallback.SequenceEqual(incomplete));
        var cycle = live.ToDictionary();
        cycle["j_ude_a_r"] = cycle["j_ude_a_r"] with { Parent = "mod_r" };
        StudioRig.Pose(cycle, StudioPose.A, out supported);
        check("body studio: malformed joint cycle does not propagate", !supported);

        static DecodedMesh Patch(float z, string root = "j_kosi") => new()
        {
            // The fourth vertex is hidden, as in an equipment masking range.
            Positions = [-.5f, 0, z, .5f, 0, z, 0, 1, z, 23, 23, 23],
            Indices = [0, 1, 2], BoneIndices = [0, 0, 0, 0], BoneNames = [root], Weights = [1, 1, 1, 1]
        };
        var picker = new SurfacePicker();
        picker.Add(Patch(.1f), "hair");
        picker.Add(Patch(.0f), "body");
        picker.Add(Patch(.25f, "unknown"), "extra");
        var studio = new BodyStudioRenderer(picker);
        var view = new BodyStudioView(100, 100, 0, 0, Vector2.Zero, 1, StudioPose.Current,
            StudioLighting.Soft, true, 0);
        var rest = live.ToDictionary(p => p.Key, p => (p.Value.Model, p.Value.ModelRotation));
        var first = studio.Render(view, live, rest, default);
        var front = first.Pixels.ToArray();
        const int centre = (50 * 100 + 50) * 4;
        check("body studio: skinning coverage and fit ignore unsupported parts and unused vertices",
            first.Omitted == 1 && front[centre] > front[0] && front[(87 * 100 + 24) * 4] > front[0] &&
            front[3] == 255);
        var back = studio.Render(view with { Yaw = MathF.PI, FitId = 1 }, live, rest, default).Pixels.ToArray();
        var noHair = studio.Render(view with { Hair = false, FitId = 2 }, live, rest, default).Pixels.ToArray();
        check("body studio: per-pixel depth switches front and back and respects hair toggle",
            back[centre] == noHair[centre] && noHair[centre] > front[centre]);
        var layers = new SurfacePicker();
        layers.Add(Patch(0), "body", 3);
        layers.Add(Patch(.15f), "extra", 4);
        layers.Add(Patch(.1f), "extra", 4);
        var parts = layers.StudioParts;
        var layered = new BodyStudioRenderer(layers);
        byte Pixel(uint mask) => layered.Render(view with { HiddenSlots = mask }, live, rest, default).Pixels[centre];
        var clothed = Pixel(0);
        var legs = Pixel(1u << 4);
        check("body studio: hiding one slot hides all its meshes and restores the original view",
            parts == (1u << 3 | 1u << 4) && clothed < legs && legs == noHair[centre] &&
            Pixel(0) == clothed && layers.Pick(new(new(0, .5f, 1), -Vector3.UnitZ), rest, live).Count == 3);
        check("body studio: never hide the last part when a face is unavailable",
            BodyStudioView.Visible(parts, parts, true) == 0 && Pixel(parts) == clothed);
        check("body studio: face, connectors, tail and unslotted parts stay visible even with all gear hidden",
            new[] { -1, 11, 12, 13, 14 }.All(slot =>
                BodyStudioView.Visible(BodyStudioView.Part("body", slot), uint.MaxValue, false) != 0) &&
            BodyStudioView.Visible(BodyStudioView.Part("face", 1), uint.MaxValue, false) != 0 &&
            BodyStudioView.Visible(BodyStudioView.Part("hair", 10), uint.MaxValue, true) != 0 &&
            BodyStudioView.Visible(BodyStudioView.Part("hair", 10), 0, false) == 0);
        var poses = new[] { StudioPose.Relaxed, StudioPose.Forward, StudioPose.Raised, StudioPose.Hips };
        var wrists = poses.Select(p => StudioRig.Pose(live, p, out _)["n_hte_l"].Model).ToArray();
        check("studio: four additional poses keep live skeleton unchanged", wrists.Distinct().Count() == 4 &&
            wrists[2].Y > .8f && wrists[1].Z > .35f && live.SequenceEqual(original));
        var cloth = Patch(0);
        cloth.Uvs = [0,0,1,0,.5f,1,0,0];
        var uvScene = new SurfacePicker();
        uvScene.Add(cloth, "body", 1);
        var colors = new StudioMaterials();
        var redBlue = new TexImage { Width = 2, Height = 1, Rgba = [255,0,0,255,0,0,255,255] };
        colors.Set(1, 0, new(redBlue, null, null, [], false, false, false));
        var painted = new BodyStudioRenderer(uvScene, _ => colors);
        var frame = painted.Render(view, live, rest, default);
        check("studio: barycentric material UVs sample both sides and count visible meshes",
            frame.Textured == 1 && frame.Visible == 1 && frame.Pixels[centre - 40] > 80 &&
            frame.Pixels[centre - 38] == 0 && frame.Pixels[centre + 42] > 80 && frame.Pixels[centre + 40] == 0);
        var dawn = painted.Render(view with { Backdrop = StudioBackdrop.Dawn, Warmth = 1 }, live, rest, default);
        check("studio: warm gradient has distinct top and bottom", dawn.Pixels[0] != dawn.Pixels[^4]);
        var file = new byte[88];
        file[4] = 0x50; file[5] = 0x14; file[8] = 2; file[10] = 1; file[14] = 1; file[28] = 80;
        file[82] = file[83] = file[84] = file[87] = 255;
        check("studio: bounded texture decode and invalid format rejection",
            StudioMaterials.LoadTexture("chara/test.tex", _ => file, 2)?.Rgba.SequenceEqual(redBlue.Rgba) == true &&
            StudioMaterials.LoadTexture("chara/test.tex", _ => file, 1) == null &&
            StudioMaterials.LoadTexture("chara/test.tex", _ => file[..84], 2) == null &&
            StudioMaterials.LoadTexture("../test.tex", _ => throw new Exception(), 2) == null);
        var originalMaterial = new LiveModel(1, "chara/test.mdl", 1, 0, [new("chara/test.mtrl", ["chara/test.tex"])]);
        var changedMaterial = originalMaterial with { Materials = [new("chara/test.mtrl", ["chara/other.tex"])] };
        check("studio: material-only changes invalidate a texture snapshot",
            LiveSurface.SameMaterials([originalMaterial], [originalMaterial]) &&
            !LiveSurface.SameMaterials([originalMaterial], [changedMaterial]));
        var lighting = studio.Render(view with { Light = StudioLighting.High }, live, rest, default);
        check("body studio: changing light and background alters clay and backdrop independently",
            front[0] != lighting.Pixels[0] && front[centre] != lighting.Pixels[centre]);
        var shifted = studio.Render(view with { Pan = new(.8f, 0) }, live, rest, default);
        check("body studio: panning and clipping", shifted.Pixels[centre] == shifted.Pixels[0]);
        var result = picker.Pick(new(new(0, .5f, 1), -Vector3.UnitZ), rest, live);
        check("body studio: independent skinning leaves picking and live rig intact",
            result.Count == 2 && result[0].Part == "hair" && live.SequenceEqual(original));
        var size = BodyStudioView.Resolution(new Vector2(2800, 5600));
        check("body studio: oversize viewport is bounded without changing aspect",
            size.Height == BodyStudioView.Maximum && size.Width * 2 == size.Height);
        bool stopped = false;
        try { studio.Render(view, live, rest, new CancellationToken(true)); }
        catch (OperationCanceledException) { stopped = true; }
        check("body studio: cancelled work exits before rendering", stopped);
        using var feed = new BodyStudioFeed(picker, rest);
        int delivered = 0;
        void Upload(StudioImage frame) => delivered++;
        feed.Update(view, live, 1, Upload);
        bool WaitForFrame(BodyStudioView target, long now) => SpinWait.SpinUntil(() =>
        {
            feed.Update(target, live, now, Upload);
            return !feed.Busy;
        }, TimeSpan.FromSeconds(4));
        bool received = WaitForFrame(view, 100);
        feed.Update(view, live, 250, Upload);
        check("body studio: one frame until the rig or camera changes", received && delivered == 1 && !feed.Busy);
        live["j_kosi"] = live["j_kosi"] with { Model = new(.05f, 0, 0) };
        feed.Update(view, live, 400, Upload);
        bool queued = feed.Busy;
        check("body studio: live edits refresh the preview", queued && WaitForFrame(view, 450) && delivered == 2);
    }

    internal static unsafe void CheckUi(Action<string, bool> check, Plugin plugin, SculptWindow window,
        LiveSurface overlay, SurfacePicker picker)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var type = typeof(SculptWindow);
        object? Read(string key) => type.GetField(key, flags)!.GetValue(window);
        void Set(string key, object? value) => type.GetField(key, flags)!.SetValue(window, value);
        var draw = type.GetMethod("DrawWorkbench", flags)!;
        var close = type.GetMethod("CloseBodyStudio", flags)!;
        var surface = typeof(LiveSurface).GetProperty("Current")!;
        var original = overlay.Current;
        var before = plugin.Sculptor.Document.Snapshot();
        var io = ImGui.GetIO();
        var display = io.DisplaySize;
        var language = Loc.Language;
        var upload = window.CreateStudioTexture;
        int created = 0, disposed = 0;
        bool pixels = false;
        const ulong textureId = 1234567;
        window.CreateStudioTexture = (_, image) =>
        {
            created++;
            var middle = ((image.Height / 2) * image.Width + image.Width / 2) * 4;
            pixels |= image.Pixels[middle] != image.Pixels[0] && image.Pixels[middle + 3] == 255;
            var texture = DispatchProxy.Create<IDalamudTextureWrap, CharacterPictureTests.FakeService>();
            ((CharacterPictureTests.FakeService)(object)texture).Call = (method, _) =>
            {
                if (method == "get_Handle") return new ImTextureID(textureId);
                if (method == "Dispose") { disposed++; return null; }
                throw new InvalidOperationException(method);
            };
            return texture;
        };
        bool Frame()
        {
            ImGui.NewFrame();
            window.PreDraw();
            ImGui.SetNextWindowPos(new(8, 8));
            draw.Invoke(window, [plugin.Sculptor.Live, Theme.S]);
            window.PostDraw();
            ImGui.Render();
            var data = ImGui.GetDrawData().Handle;
            for (int i = 0; i < data->CmdListsCount; i++)
            {
                var commands = data->CmdLists[i]->CmdBuffer;
                for (int j = 0; j < commands.Size; j++)
                    if (commands.Data[j].TextureId.Handle == textureId && commands.Data[j].ElemCount >= 6) return true;
            }
            return false;
        }
        bool Updated(int since) => SpinWait.SpinUntil(() => Frame() && created > since, TimeSpan.FromSeconds(4));
        try
        {
            Loc.SetLanguage("en");
            io.DisplaySize = new(1150, 770);
            io.AddMousePosEvent(5, 5);
            surface.SetValue(overlay, new LiveSurface.Result(picker, 1, 0, [], 1));
            Set("_bodyStudioOpen", true);
            check("body studio UI: posed pixels reach an ImGui image command", Updated(0) && pixels);
            var first = created;
            io.AddMousePosEvent(240, 304);
            Frame();
            io.AddMouseWheelEvent(0, 1);
            Frame();
            check("body studio UI: wheel zoom replaces and releases the previous texture",
                (float)Read("_studioZoom")! > 1 && Updated(first) && disposed == created - 1);
            io.AddMouseButtonEvent(0, true);
            Frame();
            io.AddMousePosEvent(259, 328);
            Frame();
            io.AddMouseButtonEvent(0, false);
            Frame();
            check("body studio UI: orbit updates both axes without writing the live pose",
                (float)Read("_studioYaw")! != 0 && (float)Read("_studioPitch")! != 0 &&
                before == plugin.Sculptor.Document.Snapshot());
            // A loading face workbench exercises the two independent windows without
            // reading client memory or asking for an actual game model.
            var bench = new Workbench(plugin);
            typeof(Workbench).GetProperty("Loading")!.SetValue(bench, true);
            Set("_bench", bench);
            Set("_benchOpen", true);
            Loc.SetLanguage("de");
            bool together = Frame();
            Set("_studioHiddenSlots", 1u << 3);
            surface.SetValue(overlay, null);
            bool dropped = !Frame() && disposed == created && Read("_studioFeed") == null;
            check("body studio UI: model change releases the image and keeps the face studio open",
                together && dropped && (bool)Read("_benchOpen")! && (uint)Read("_studioHiddenSlots")! == 0);
            first = created;
            surface.SetValue(overlay, new LiveSurface.Result(picker, 1, 0, [], 1));
            bool refreshed = Updated(first);
            Set("_studioHiddenSlots", 1u << 4);
            close.Invoke(window, null);
            check("body studio UI: a rebuilt studio releases all textures on close", refreshed &&
                disposed == created && Read("_studioFeed") == null && Read("_studioTexture") == null &&
                (bool)Read("_benchOpen")! && (uint)Read("_studioHiddenSlots")! == 0 &&
                before == plugin.Sculptor.Document.Snapshot());
        }
        finally
        {
            close.Invoke(window, null);
            Set("_bench", null);
            Set("_benchOpen", false);
            surface.SetValue(overlay, original);
            window.CreateStudioTexture = upload;
            io.DisplaySize = display;
            Loc.SetLanguage(language);
        }
    }
}
