namespace Forma.Tests;

/// <summary>Optional test-only peer for the Forma Closet suite. No live plugin, player or camera is used.</summary>
public sealed class PairedEditor : IDisposable
{
    private readonly TestEnvironment _world;
    private readonly Configuration _config = new() { AllowWardrobe=true, AllowOutfitFit=true };
    private readonly Sculptor _editor;
    private readonly string _profile;
    private long _time=Environment.TickCount64;
    public string? Worn => _editor.WornShape()?.Name;
    public string? Overlay => _editor.ClosetPreview;
    public string Draft => _editor.Document.Snapshot();
    public bool ProfileIntact => _world.Ipc.Json==_profile && _world.Errors.Count==0;
    public int Restores {get; private set;}
    public int Pictures {get; private set;}
    public bool Enabled { set => _config.AllowWardrobe=value; }
    public string Dispatch(string request) => _editor.ClosetRequest(request);

    public PairedEditor(string root)
    {
        _world=new(root);
        _profile=_world.Ipc.Json;
        _editor=new(_config,_world);
        if (!_editor.Start()) throw new InvalidOperationException(_editor.Note);
        _editor.SetSlider("hips",.2f);
        Frame();
        if (_editor.Save("Moonlight")==null) throw new InvalidOperationException(_editor.Note);
        _editor.SetSlider("nose",.1f);
        Frame();
    }

    public void Frame()
    {
        _time+=35;
        _editor.Update(_time);
        _editor.Views?.UpdateTurn(false);
        _editor.PumpChat();
    }

    private sealed class Turn(PairedEditor host) : IViewTurn
    {
        private int _frames;
        public bool Ready => _frames>=3;
        public bool Tick() { ++_frames; return true; }
        public void Dispose() => host.Restores++;
    }

    public void Connect()
    {
        var crop=new CharacterCrop(11,new(.3f),new(.7f)) {ViewportSize=new(1920,1080)};
        _editor.ConfigureChat(true,new CharacterViews(true,_=>crop,(_,_)=>{
            Pictures++;
            return Task.FromResult<byte[]>([255,216,255,1,2,255,217]);
        },()=>_time,_=>new Turn(this),()=>"forma",_=>crop,(_,_)=>new Turn(this)), "Forma.Tests."+Guid.NewGuid().ToString("N"));
        if (!_editor.ChatEnabled) throw new InvalidOperationException("The private test pipe did not start.");
        Frame();
    }

    public void Dispose() => _editor.Dispose();
}
