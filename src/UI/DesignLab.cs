using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace Forma;

public sealed partial class SculptWindow
{
    private readonly Dictionary<Guid,ReferencePhoto> _designCards=[];
    private string _localPrompt="", _localAvoid="";
    private bool _designFullBody;
    private CancellationTokenSource? _designCardLife;
    private (string Prompt,string Avoid,long Revision,int Rig,bool CanEdit)? _goalKey;
    private Dictionary<string,float> _localGoals=[];

    private void ClearDesignCards()
    {
        _designCardLife?.Cancel();
        _designCardLife?.Dispose();
        _designCardLife=null;
        foreach(var card in _designCards.Values)card.Clear();
        _designCards.Clear();
        _goalKey=null;
    }

    private void DesignLab(float s)
    {
        if(!ImGui.CollapsingHeader(Loc.T("Create three designs"),ImGuiTreeNodeFlags.DefaultOpen))return;
        Wrapped(Theme.Muted,Loc.T("Local keywords · Try soft, elegant, athletic, narrower nose or fuller lips. Review the controls below."));
        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("##localBrief",Loc.T("Describe the shape"),ref _localPrompt,160);
        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("##localAvoid",Loc.T("Keep unchanged · eyes, lips, body…"),ref _localAvoid,160);
        if(ImGui.SmallButton(Loc.T("Use my preferences")))
            (_localPrompt,_localAvoid)=(Config.AssistantStyle,Config.AvoidStyle);
        var key=(_localPrompt,_localAvoid,Sculptor.Revision,Sculptor.RigVersion,Sculptor.Editable);
        if(_goalKey!=key)
        {
            _localGoals=Sculptor.LocalGoals(_localPrompt,_localAvoid);
            _goalKey=key;
        }
        if(_localPrompt.Length!=0)
            Wrapped(Theme.Accent,_localGoals.Count==0?Loc.T("No matching unlocked controls."):
                string.Join("  ·  ",_localGoals.Select(p=>SliderLabel(p.Key)+(p.Value>0?" +":" −"))));
        int value=Config.PreferredIntensity;
        ImGui.SetNextItemWidth(136*s);
        if(ImGui.SliderInt(Loc.T("Intensity")+"##local",ref value,5,100,"%d %%",ImGuiSliderFlags.AlwaysClamp))Config.PreferredIntensity=value;
        if(ImGui.IsItemDeactivatedAfterEdit())_plugin.SaveConfig();
        if(Theme.Button(Loc.T("Preview three alternatives"),new(-1,30*s),Theme.Kind.Primary,
            enabled:Sculptor.Editable && !Sculptor.InGesture && !Sculptor.PreviewPending && _localGoals.Count>0))
        {
            var issue=Sculptor.CreateDesigns(_localPrompt,_localAvoid,value);
            if(issue==null)ClearDesignCards();
            _message=issue??Loc.T("Three alternatives added. Select one to refine or compare.");
        }
        var active=Sculptor.Layer;
        if(active.VariantGroup is not { } id)return;
        var choices=Sculptor.Document.Layers.Where(x=>x.VariantGroup==id).ToArray();
        if(choices.Length is <2 or >4)return;
        foreach(var keyId in _designCards.Keys.Where(k=>!choices.Any(c=>c.Id==k)).ToArray())
        {
            _designCards[keyId].Clear();
            _designCards.Remove(keyId);
        }
        if(ImGui.Checkbox(Loc.T("Full body")+"##designCrop",ref _designFullBody))ClearDesignCards();
        float width=Math.Max(1,(ImGui.GetContentRegionAvail().X-(choices.Length-1)*ImGui.GetStyle().ItemSpacing.X)/choices.Length);
        for(int i=0;i<choices.Length;i++)
        {
            var choice=choices[i];
            if(i!=0)ImGui.SameLine();
            ImGui.PushID(choice.Id.ToString("N"));
            ImGui.BeginGroup();
            var card=_designCards.GetValueOrDefault(choice.Id);
            var p=ImGui.GetCursorScreenPos();
            var box=new Vector2(width,width*1.25f);
            var draw=ImGui.GetWindowDrawList();
            draw.AddRectFilled(p,p+box,Theme.U32(Theme.Card),5*s);
            if(card?.Load is {IsCompletedSuccessfully:true} task)
            {
                var img=task.Result;
                var size=new Vector2(img.Width,img.Height)*Math.Min(width/img.Width,box.Y/img.Height);
                var a=p+(box-size)/2;
                draw.AddImage(img.Handle,a,a+size);
            }
            else
            {
                if(card?.Load is {IsFaulted:true} fault)_=fault.Exception;
                var label=card?.Load is {IsCompleted:false}?"…":card?.Load?.IsFaulted==true?"!":((char)('A'+i)).ToString();
                draw.AddText(p+(box-ImGui.CalcTextSize(label))/2,Theme.U32(Theme.Muted),label);
            }
            if(choice.Visible)draw.AddRect(p,p+box,Theme.U32(Theme.Accent),5*s);
            ImGui.Dummy(box);
            if(Theme.Button(((char)('A'+i)).ToString(),new(width,ImGui.GetFrameHeight()),
                choice.Visible?Theme.Kind.Primary:Theme.Kind.Secondary,enabled:Sculptor.Editable && !Sculptor.PreviewPending))
                if(!Sculptor.ChooseVariation(choice))_message=Loc.T("Check protected features and locked layers.");
            Tip(choice.Name);
            if(Theme.Button(Loc.T("Capture"),new(width,ImGui.GetFrameHeight()),enabled:choice==Sculptor.Layer &&
                choice.Visible && Sculptor.Editable && !Sculptor.PreviewPending && Sculptor.Views?.Turning!=true &&
                card?.Load is not {IsCompleted:false}))
            {
                if(FrameCharacter(_designFullBody) is { } frame)
                {
                    _designCardLife??=new();
                    card?.Clear();
                    _designCards[choice.Id]=new ReferencePhoto{Load=ReadCurrent(frame,_designCardLife.Token)};
                }
                else _message=Loc.T("Frame your character in the game and retry.");
            }
            ImGui.EndGroup();
            ImGui.PopID();
        }
        Wrapped(Theme.Faint,Loc.T("Select and capture each design at the same angle. Capture again after refining."));
        if(ImGui.TreeNode(Loc.T("Refine selected design")))
        {
            try
            {
                var sliders=Sculptor.Sliders.Where(x=>active.Sliders.ContainsKey(x.Key)).ToArray();
                SliderRows(Sculptor.Live as Dictionary<string,LiveBone>??Sculptor.Live.ToDictionary(),sliders,s);
            }
            finally{ImGui.TreePop();}
        }
    }
}
