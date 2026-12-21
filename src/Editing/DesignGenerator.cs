using System.Text.RegularExpressions;

namespace Forma;

/// <summary>A bounded, local description vocabulary. Always show the interpreted controls
/// before the user creates alternatives. Free-form prompts can also use the connected stylist.</summary>
internal static class DesignGenerator
{
    private static readonly (string[] Terms,(string Key,float Value)[] Goals)[] Directions =
    [
        (["cute","sweet","soft","süß","süße","süßer","niedlich","weich"],
            [("eyes",.26f),("cheeks",.18f),("chin",-.16f),("nosewide",-.16f),("corners",.18f),("upperlip",.12f),("shoulders",-.08f),("hips",.10f)]),
        (["elegant","graceful","refined","elegante","anmutig"],
            [("eyewide",.17f),("eyeouter",.19f),("nosewide",-.14f),("brows",.08f),("cheekhigh",.16f),("waist",-.17f),("leglength",.17f)]),
        (["alluring","glamorous","glam","sultry","sexy","verführerisch"],
            [("lips",.22f),("eyeouter",.22f),("eyehigh",-.11f),("cheekhigh",.20f),("waist",-.23f),("hips",.21f),("thighs",.14f)]),
        (["mature","sharp","defined","markant","reif"],
            [("jaw",.13f),("chin",.11f),("eyes",-.09f),("cheekwide",-.12f),("brows",-.16f),("shoulders",.12f)]),
        (["natural","balanced","natürlich","harmonisch"],
            [("cheeks",.09f),("eyes",.06f),("lips",.07f),("waist",-.08f),("hips",.06f)]),
        (["doll","porcelain","puppenhaft"],
            [("eyes",.34f),("mouth",-.26f),("lips",.14f),("nosewide",-.26f),("chin",-.13f),("shoulders",-.12f),("waist",-.15f)]),
        (["athletic","strong","sporty","muscular","sportlich","athletisch","kräftig"],
            [("jaw",.08f),("cheekhigh",.12f),("shoulders",.25f),("upperarms",.22f),("thighs",.20f),("calves",.14f),("waist",-.11f)]),
        (["curvy","hourglass","kurvig","sanduhr"],
            [("chest",.18f),("waist",-.27f),("hips",.24f),("seat",.21f),("thighs",.18f)]),
        (["lean","petite","slender","zierlich","schlank"],
            [("shoulders",-.12f),("waist",-.21f),("arms",-.11f),("thighs",-.13f),("calves",-.08f)]),
        (["tall","taller","großgewachsen"],[("leglength",.21f),("height",.18f)]),
    ];

    private static readonly (string Key,string[] Terms)[] Features =
    [
        ("nosewide",["nose","nase"]),("lips",["lips","lippen"]),("upperlip",["upper lip","oberlippe"]),
        ("lowerlip",["lower lip","unterlippe"]),("mouth",["mouth","mund"]),("jaw",["jaw","kiefer"]),
        ("eyes",["eyes","eye","augen","auge"]),("cheeks",["cheeks","wangen"]),("brows",["brows","eyebrows","brauen","augenbrauen"]),
        ("chin",["chin","kinn"]),("facewidth",["face","gesicht"]),("ears",["ears","ohren"]),
        ("shoulders",["shoulders","schultern"]),("arms",["arms","arme"]),("waist",["waist","taille"]),
        ("hips",["hips","hüfte"]),("chest",["chest","bust","brust"]),("seat",["seat","butt","po"]),
        ("thighs",["thighs","oberschenkel"]),("calves",["calves","waden"]),("leglength",["legs","beine"]),
        ("tail",["tail","schweif","schwanz"]),("height",["height","größe"]),
        ("hands",["hands","hände"]),("feet",["feet","füße"]),("head",["head","kopf"])
    ];

    private static string[] Words(string value) => Regex.Matches(Configuration.CleanStyle(value).ToLowerInvariant(),
        @"[\p{L}]+|[.,;:!?]").Select(m=>m.Value).ToArray();

    internal static Dictionary<string,float> Plan(string prompt,string avoid)
    {
        var result=new Dictionary<string,float>();
        var words=Words(prompt);
        var exclusions=Words(avoid);
        var excluded=exclusions.ToHashSet();
        var excludedText=" "+string.Join(" ",exclusions)+" ";
        var blocked=new HashSet<string>();
        static bool Negative(string w)=>w is "no" or "not" or "without" or "avoid" or "keep" or "preserve" or
            "protect" or "leave" or "never" or "unchanged" or "ohne" or "kein" or "keine" or "nicht" or "behalten" or "unverändert";
        static bool Boundary(string w)=>w is "," or "." or ";" or ":" or "!" or "?" or "but" or "aber" or "instead" or "dafür" or "with" or "mit";
        bool Excludes(int index)
        {
            for(int i=index-1;i>=0 && !Boundary(words[i]);i--)
                if(Negative(words[i]) || words[i]=="t" && i>0 && words[i-1]=="don")return true;
            return false;
        }
        bool Only(string w)=>w is "only" or "nur";
        bool Specific(int index)=>index+1<words.Length && Only(words[index+1]) || index>0 && Only(words[index-1]);
        void ExcludeGroup(bool body)
        {
            foreach(var slider in Sculptor.Sliders.Where(x=>(x.Group=="Body")==body))blocked.Add(slider.Key);
        }
        for(int i=0;i<words.Length;i++)
        {
            if(words[i] is "face" or "gesicht" && Specific(i))ExcludeGroup(true);
            if(words[i] is "body" or "körper")
            {
                if(Excludes(i) || words.ElementAtOrDefault(i+1) is "unchanged" or "unverändert")ExcludeGroup(true);
                if(Specific(i))ExcludeGroup(false);
            }
        }
        foreach(var (terms,goals) in Directions)
        {
            int at=Array.FindIndex(words,terms.Contains);
            if(at<0 || Excludes(at) || terms.Any(excluded.Contains))continue;
            foreach(var (key,value) in goals)result[key]=Math.Clamp(result.GetValueOrDefault(key)+value,-.45f,.45f);
        }
        foreach(var (key,terms) in Features)
        {
            void Block()
            {
                var zone=Sculptor.ZoneOf(key);
                foreach(var slider in Sculptor.Sliders)
                    if(key==slider.Key || key=="facewidth" && slider.Group!="Body" ||
                        key is "lips" or "mouth" or "eyes" or "nosewide" or "brows" or "cheeks" or "arms" or "leglength" && Sculptor.ZoneOf(slider.Key)==zone)
                        blocked.Add(slider.Key);
            }
            if(terms.Any(t=>excludedText.Contains(" "+t+" ",StringComparison.Ordinal)))Block();
            foreach(string term in terms)
            {
                int n=term.Contains(' ')?2:1;
                for(int at=0;at+n<=words.Length;at++)
                {
                    if(string.Join(" ",words,at,n)!=term)continue;
                    var lead=words.Take(at).Reverse().TakeWhile(w=>!Boundary(w) && w is not ("and" or "und")).Take(4);
                    var after=words.Skip(at+n).TakeWhile(w=>!Boundary(w) && w is not ("and" or "und")).Take(4);
                    if(Excludes(at) || after.Any(w=>w is "unchanged" or "unverändert" or "behalten" or "nicht"))
                    {Block();continue;}
                    var modifiers=lead.Concat(after).ToArray();
                    var direction=modifiers.Select(WordDirection).FirstOrDefault(d=>d!=0);
                    if(direction!=0)result[key]=direction*(modifiers.Any(x=>x is "slightly" or "little" or "etwas" or "leicht")?.14f:.29f);
                }
            }
        }
        if(excluded.Overlaps(["body","körper"]))ExcludeGroup(true);
        return result.Where(p=>!blocked.Contains(p.Key) && Math.Abs(p.Value)>.001f).ToDictionary();

        static int WordDirection(string word)=>word switch
        {
            "large" or "larger" or "big" or "bigger" or "long" or "longer" or "thicker" or "fuller" or "wide" or "wider" or
            "höher" or "größer" or "größere" or "voller" or "vollere" or "länger" or "längere" or "breitere" or "breiter"=>1,
            "small" or "smaller" or "shorter" or "narrow" or "narrower" or "thinner" or "slimmer" or "less" or
            "kleiner" or "kleinere" or "schmaler" or "schmalere" or "kürzer" or "kürzere" or "dünner"=>-1,
            _=>0
        };
    }

    internal static AssistantEdit Build(IReadOnlyDictionary<string,float> goals,int intensity)
    {
        var factor=Math.Clamp(intensity,5,100)*.01f;
        AssistantEdit Make(string title,float main,float detail) => new(title,
            goals.ToDictionary(p=>p.Key,p=>p.Value*factor*(Sculptor.Sliders.First(s=>s.Key==p.Key).Group=="Body"?main:detail)),[]);
        return new(Loc.T("Three designs"),[],[],Variants:[
            Make(Loc.T("Subtle"),.52f,.56f), Make(Loc.T("Balanced"),.92f,.86f), Make(Loc.T("Expressive"),1.13f,1.28f)]);
    }
}

public sealed partial class Sculptor
{
    internal Dictionary<string,float> LocalGoals(string prompt,string avoid) =>
        DesignGenerator.Plan(prompt,avoid).Where(p=>Sliders.Any(s=>s.Key==p.Key &&
            Live.Keys.Any(s.Has) && !Live.Keys.Any(n=>s.Has(n) && !CanChange(n)))).ToDictionary();

    internal string? CreateDesigns(string prompt,string avoid,int intensity)
    {
        var goals=LocalGoals(prompt,avoid);
        return goals.Count==0 ? Loc.T("No matching unlocked controls.") : ApplyEdits(DesignGenerator.Build(goals,intensity),true);
    }
}
