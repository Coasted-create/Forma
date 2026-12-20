using System.Numerics;
using System.Reflection;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.DragDrop;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Plugin.Services;
using Forma;

internal static class ReferencePanelTests
{
    internal static unsafe void Run(Action<string,bool> check, Plugin plugin, SculptWindow window, string scratch, Action<string> save)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var type = typeof(SculptWindow);
        object Read(string key) => type.GetField(key, flags)!.GetValue(window)!;
        void Set(string key, object value) => type.GetField(key, flags)!.SetValue(window, value);
        var draw = type.GetMethod("ReferenceWindow", flags)!;
        var clear = type.GetMethod("ClearReference", flags)!;
        var before = plugin.Sculptor.Document.Snapshot();
        var io = ImGui.GetIO();
        var display = io.DisplaySize;
        var lang = Loc.Language;
        int disposed = 0;
        var editor = plugin.Sculptor;
        var oldClipboard = window.ReadReferenceClipboard;
        var oldDrop = plugin.DragDrop;
        var oldTextures = plugin.Textures;
        void Host(string key, object? value) => typeof(Plugin).GetField("<" + key + ">k__BackingField", flags)!.SetValue(plugin, value);
        static T Fake<T>(Func<string,object?[],object?> call) where T : class
        {
            var service = DispatchProxy.Create<T, CharacterPictureTests.FakeService>();
            ((CharacterPictureTests.FakeService)(object)service).Call = call;
            return service;
        }

        List<Vector2> Photo(string field, ulong id)
        {
            var photo = Read(field);
            var image = DispatchProxy.Create<IDalamudTextureWrap, CharacterPictureTests.FakeService>();
            ((CharacterPictureTests.FakeService)(object)image).Call = (method, _) =>
            {
                if (method == "get_Handle") return new ImTextureID(id);
                if (method == "get_Width") return 300;
                if (method == "get_Height") return 350;
                if (method == "Dispose") { Interlocked.Increment(ref disposed); return null; }
                throw new InvalidOperationException(method);
            };
            photo.GetType().GetField("Load", flags)!.SetValue(photo, Task.FromResult(image));
            return (List<Vector2>)photo.GetType().GetField("Points", flags)!.GetValue(photo)!;
        }
        int Frame()
        {
            ImGui.NewFrame();
            window.PreDraw();
            ImGui.SetNextWindowPos(new(5, 5));
            draw.Invoke(window, [Theme.S]);
            window.PostDraw();
            ImGui.Render();
            var data = ImGui.GetDrawData().Handle;
            int pictures = 0;
            for (int i = 0; i < data->CmdListsCount; ++i)
            {
                var commands = data->CmdLists[i]->CmdBuffer;
                for (int j = 0; j < commands.Size; j++)
                    if (commands.Data[j].TextureId.Handle is 10099 or 10100 && commands.Data[j].ElemCount >= 6) pictures++;
            }
            return pictures;
        }

        try
        {
            Set("_matching", true);
            Set("_photoLifetime", new CancellationTokenSource());
            Set("_photoRevision", editor.Revision);
            var a = Photo("_example", 10099);
            var b = Photo("_currentPhoto", 10100);
            io.DisplaySize = new(1150,770);
            Loc.SetLanguage("en");
            Frame();
            check("reference UI: each side renders its own local texture", Frame() == 2);
            io.AddMousePosEvent(210,240);
            Frame();
            io.AddMouseButtonEvent(0,true);
            Frame();
            io.AddMouseButtonEvent(0,false);
            Frame();
            check("reference UI: click adds only one source-space landmark", a.Count == 1 && a[0].X is > 0 and < 300 && a[0].Y is > 0 and < 350 && b.Count == 0);
            a.Clear();
            a.AddRange([new(100,110),new(200,110),new(128,140),new(172,140)]);
            b.AddRange([new(100,110),new(200,110),new(125,140),new(175,140)]);
            Loc.SetLanguage("de");
            check("reference UI: displaying suggestions leaves document unchanged", Frame() == 2 && before == editor.Document.Snapshot());
            clear.Invoke(window, null);
            check("reference UI: closing clears landmarks and releases both textures",
                SpinWait.SpinUntil(() => Volatile.Read(ref disposed) == 2, TimeSpan.FromSeconds(2)) && a.Count == 0 && b.Count == 0);

            var file = Path.Combine(scratch, "test photo ä.PNG");
            var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");
            File.WriteAllBytes(file, png);
            string[]? drop = null;
            bool source = false;
            int raw = 0, encoded = 0, clipReads = 0, released = 0;
            string payload = "";
            IDragDropManager? manager = null;
            manager = Fake<IDragDropManager>((method, args) =>
            {
                switch (method)
                {
                    case "get_ServiceAvailable": return true;
                    case "get_Files": return drop ?? Array.Empty<string>();
                    case "get_Directories": return Array.Empty<string>();
                    case "CreateImGuiSource":
                        payload = (string)args[0]!;
                        source = ((Func<IDragDropManager,bool>)args[1]!)(manager!);
                        return null;
                    case "CreateImGuiTarget":
                        if (!source || drop == null || payload != (string)args[0]! || ImGui.GetItemRectSize().Y < 120) return false;
                        args[1] = drop;
                        args[2] = Array.Empty<string>();
                        drop = null;
                        return true;
                    default: throw new InvalidOperationException(method);
                }
            });
            Host("DragDrop", manager);
            IDalamudTextureWrap Texture() => Fake<IDalamudTextureWrap>((name, _) => name switch
            {
                "get_Width" or "get_Height" => 1,
                "get_Handle" => new ImTextureID(10099),
                "Dispose" => Release(),
                _ => throw new InvalidOperationException(name)
            });
            object? Release() { Interlocked.Increment(ref released); return null; }
            Host("Textures", Fake<ITextureProvider>((name, args) =>
            {
                if (name == "CreateFromImageAsync" && ((ReadOnlyMemory<byte>)args[0]!).Span.SequenceEqual(png))
                    Interlocked.Increment(ref encoded);
                else if (name == "CreateFromRawAsync" && ((ReadOnlyMemory<byte>)args[1]!).Span.SequenceEqual(new byte[] {1,2,3,255}))
                    Interlocked.Increment(ref raw);
                else throw new InvalidOperationException(name);
                return Task.FromResult(Texture());
            }));
            var next = new ReferenceInput(Rgba: [1,2,3,255], Width: 1, Height: 1);
            window.ReadReferenceClipboard = _ => { Interlocked.Increment(ref clipReads); return Task.FromResult(next); };
            Set("_matching", true);
            var life = new CancellationTokenSource();
            Set("_photoLifetime", life);
            Loc.SetLanguage("en");
            io.AddMousePosEvent(210,240);
            Frame(); Frame(); save("reference-input-en");
            Loc.SetLanguage("de");
            Set("_referenceHelp", true);
            Frame(); save("reference-help-de");
            Set("_referenceHelp", false);
            Loc.SetLanguage("en");
            bool Complete()
            {
                if (Read("_referenceImport") is not Task task || !SpinWait.SpinUntil(() => task.IsCompleted, 3000)) return false;
                Frame();
                return Read("_referenceImport") == null;
            }
            void Paste()
            {
                io.AddKeyEvent(ImGuiKey.ModCtrl, true);
                io.AddKeyEvent(ImGuiKey.V, true);
                Frame();
                io.AddKeyEvent(ImGuiKey.V, false);
                io.AddKeyEvent(ImGuiKey.ModCtrl, false);
                Frame();
            }
            drop = [file, file];
            Frame();
            check("reference input: reject multi-file drag and never read clipboard on hover", !source && clipReads == 0);
            drop = [file];
            Frame();
            check("reference input: drop on empty left panel loads the PNG automatically",
                Complete() && Frame() == 1 && encoded == 1 && (string)Read("_referencePath") == file);
            a.Add(new(.5f,.5f));
            b.Add(new(.4f,.4f));
            drop = [file];
            Frame();
            check("reference input: replacement drop clears only reference marks",
                Complete() && a.Count == 0 && b.Count == 1 && encoded == 2);
            a.Add(new(.5f,.5f));
            void Select(string path) => type.GetMethod("SelectReferenceFiles", flags)!.Invoke(window,
                [new[]{path}, Array.Empty<string>(), life.Token]);
            Select(file + ".missing.jpg");
            check("reference input: failed browse keeps previous picture and marks",
                Complete() && Frame() == 1 && a.Count == 1 && (string)Read("_referenceInputError") != "");
            Select(file);
            check("reference input: successful browser selection loads without a second click",
                Complete() && encoded == 3 && a.Count == 0 && (string)Read("_referenceInputError") == "");
            Paste();
            if (Read("_referenceImport") != null) Complete();
            check("reference input: focused Ctrl+V imports raw RGBA once with no file path",
                clipReads == 1 && raw == 1 && Frame() == 1 && (string)Read("_referencePath") == "");
            next = new(Encoded: png);
            Paste();
            if (Read("_referenceImport") != null) Complete();
            check("reference input: Ctrl+V imports a compressed image through the texture service",
                clipReads == 2 && encoded == 4 && raw == 1);
            next = new(Path: '"' + file + '"');
            Paste();
            if (Read("_referenceImport") != null) Complete();
            check("reference input: Ctrl+V accepts an Explorer path in quotes",
                clipReads == 3 && encoded == 5 && (string)Read("_referencePath") == file);
            next = new(Encoded: [1,2,3]);
            Paste();
            if (Read("_referenceImport") != null) Complete();
            check("reference input: invalid clipboard data does not replace the picture",
                Frame() == 1 && encoded == 5 && (string)Read("_referenceInputError") != "");
            var outstanding = new TaskCompletionSource<ReferenceInput>(TaskCreationOptions.RunContinuationsAsynchronously);
            window.ReadReferenceClipboard = _ => outstanding.Task;
            Paste();
            var import = Read("_referenceImport") as Task;
            clear.Invoke(window, null);
            outstanding.SetResult(new(Encoded: png));
            check("reference input: closing cancels pending paste and releases all textures without editing",
                import != null && SpinWait.SpinUntil(() => import.IsCompleted && Volatile.Read(ref released) == raw + encoded, 3000) &&
                encoded == 5 && life.IsCancellationRequested && before == editor.Document.Snapshot());
        }
        finally
        {
            clear.Invoke(window, null);
            window.ReadReferenceClipboard = oldClipboard;
            Host("DragDrop", oldDrop);
            Host("Textures", oldTextures);
            io.DisplaySize = display;
            Loc.SetLanguage(lang);
        }
    }
}
