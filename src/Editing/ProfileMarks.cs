using System.Numerics;

namespace Forma;

/// <summary>Local foreground model trained on the outer strips of this image. Prefer a
/// single connected subject and fail closed on busy backgrounds or unclear landmarks.
/// A front view and a side view each have their own pixel-to-length calibration.</summary>
internal static class ProfileMarks
{
    internal static Vector2[] Detect(int width,int height,int pitch,byte[] pixels,bool body,bool side,
        Vector2[] anchors,CancellationToken cancel)
    {
        if(width is <32 or >1024 || height is <32 or >1024 || pitch<width*4 ||
            (long)pitch*(height-1)+width*4>pixels.Length || anchors.Length is not (0 or 2) ||
            anchors.Any(p=>!(p.X>=0 && p.X<=width && p.Y>=0 && p.Y<=height)))return [];
        if(!body && !side)return [];
        Vector3 Pixel(int x,int y)
        {
            int k=y*pitch+4*x;
            return new(pixels[k],pixels[k+1],pixels[k+2]);
        }
        // Three-means background palette. Includes vertical gradients and studio lighting.
        var border=new List<Vector3>();
        for(int y=0;y<height;y++)
        {
            border.Add(Pixel(1,y));
            border.Add(Pixel(width-2,y));
        }
        var centers=new[]{border[0],border[height],border[^1]};
        int Nearest(Vector3 rgb,out float distance)
        {
            int best=0;
            distance=float.MaxValue;
            for(int i=0;i<centers.Length;i++)
            {
                float d=Vector3.DistanceSquared(rgb,centers[i]);
                if(d<distance){distance=d;best=i;}
            }
            return best;
        }
        for(int iter=0;iter<8;iter++)
        {
            var sums=new Vector3[3];
            var count=new int[3];
            foreach(var rgb in border)
            {
                int k=Nearest(rgb,out _);
                count[k]++;sums[k]+=rgb;
            }
            for(int i=0;i<3;i++)if(count[i]>0)centers[i]=sums[i]/count[i];
        }
        var noise=border.Select(x=>{Nearest(x,out var d);return d;}).Order().ToArray();
        if(noise[noise.Length*9/10]>7200)return [];
        float threshold=Math.Max(30*30,noise[noise.Length*9/10]*1.65f);
        var map=new byte[width*height];
        for(int y=0;y<height;y++)
        {
            cancel.ThrowIfCancellationRequested();
            for(int x=1;x<width-1;x++)
            {
                Nearest(Pixel(x,y),out float d);
                if(d>threshold)map[y*width+x]=1;
            }
        }
        // Retain a single central component so scenery does not set the silhouette.
        var queue=new int[map.Length];
        int[] best=[];
        int score=0;
        for(int p=0;p<map.Length;p++)
        {
            if(map[p]!=1)continue;
            int first=0,last=0,central=0;
            void Add(int i)
            {
                if((uint)i>=(uint)map.Length || map[i]!=1)return;
                map[i]=2;queue[last++]=i;
            }
            Add(p);
            while(first<last)
            {
                int i=queue[first++];
                if(Math.Abs(i%width-width/2)<width/4)central++;
                Add(i+1);Add(i-1);Add(i-width);Add(i+width);
            }
            if(central>score && last>width*height/60){score=central;best=queue[..last];}
        }
        if(score<width*height/80 || best.Length>.90f*map.Length)return [];
        int[] l=Enumerable.Repeat(width,height).ToArray(), r=Enumerable.Repeat(-1,height).ToArray();
        int top=height,bottom=0;
        foreach(var p in best)
        {
            int x=p%width,y=p/width;
            l[y]=Math.Min(x,l[y]);r[y]=Math.Max(x,r[y]);
            top=Math.Min(top,y);bottom=Math.Max(bottom,y);
            map[p]=3;
        }
        int h=bottom-top;
        if(h<Math.Max(28,height*.42f))return [];
        Vector2 Mid(int y)=>new((l[y]+r[y])*.5f,y);
        int Row(float t)=>Math.Clamp(top+(int)MathF.Round(h*t),top,bottom);
        // Long, isolated runs are more reliable than an extreme pixel of a hand or loose clothing.
        (int a,int b) Run(int y)
        {
            int a=0,b=0;
            for(int x=l[y];x<=r[y];x++)
            {
                if(map[y*width+x]!=3)continue;
                int start=x;
                while(x<r[y] && map[y*width+x+1]==3)x++;
                if(x-start>b-a)(a,b)=(start,x);
            }
            return(a,b);
        }
        if(body)
        {
            if(anchors.Length==2)
            {
                top=(int)MathF.Round(anchors[0].Y);
                bottom=Math.Min(height-1,(int)MathF.Round(anchors[1].Y));
                h=bottom-top;
                if(h<28 || Enumerable.Range(top,h).Count(y=>r[y]<l[y])>h/6)return [];
            }
            var points=anchors.Length==2 ? anchors.ToList() : [Mid(top),new(l[bottom],bottom)];
            int Span(float start,float end,bool widest)
            {
                int row=-1;
                float high=float.NegativeInfinity;
                for(int y=Row(start);y<=Row(end);y++)
                {
                    var (a,b)=Run(y);
                    if(b-a<Math.Max(4,h/26) || b-a>.72f*h)continue;
                    float value=(widest?1:-1)*(b-a)-Math.Abs(Mid(y).X-(a+b)*.5f)*.38f;
                    if(value>high){ high=value;row=y; }
                }
                if(row>=0)
                {
                    var (a,b)=Run(row);
                    points.Add(new(a,row));points.Add(new(b,row));
                }
                return row;
            }
            if(side)
            {
                if(Span(.19f,.32f,true)>=0 && Span(.34f,.41f,false)>=0)Span(.42f,.54f,true);
                return points.Count>=4?points.ToArray():[];
            }
            if(Span(.14f,.225f,true)<0 || Span(.32f,.41f,false)<0)return points.Count>=4?points.ToArray():[];
            int hip=Span(.42f,.54f,true);
            if(hip<0)return points.ToArray();
            // The thigh is measured only if we can distinguish the gap between the legs.
            for(int y=Row(.55f);y<=Row(.69f);y++)
            {
                var (a,b)=Run(y);
                if(b-a<Math.Max(3,h/40) || b-a>.16f*h || r[y]-l[y]<(b-a)*1.5f)continue;
                points.Add(new(a,y));points.Add(new(b,y));
                int ankle=Row(.95f);
                if(r[ankle]>=l[ankle])
                {
                    bool left=a+b<l[y]+r[y];
                    float x=(a+b)*.5f;
                    points.Add(new(x,hip));
                    points.Add(new(left?l[ankle]+h*.02f:r[ankle]-h*.02f,ankle));
                }
                break;
            }
            return points.ToArray();
        }

        // A side profile uses the bridge-to-chin axis. Select the nose by prominence
        // over adjacent rows on either side, so mirrored portraits work too.
        int sign=1,nose=-1;
        float prominence=0;
        int offset=Math.Max(3,h/11);
        int Edge(int y,int direction)=>direction>0?r[y]:-l[y];
        foreach(int direction in new[]{1,-1})
        for(int y=Row(.34f);y<=Row(.73f);y++)
        {
            float peak=Edge(y,direction);
            float outward=peak-Math.Max(Edge(y-offset,direction),Edge(y+offset,direction));
            if(outward>prominence){nose=y;sign=direction;prominence=outward;}
        }
        if(nose<0 || prominence<Math.Max(2,h*.016f))return [];
        int bridge=Math.Max(top,nose-(int)(h*.15f)),chin=Math.Min(bottom,nose+(int)(h*.26f));
        if(anchors.Length==2)
        {
            bridge=(int)MathF.Round(anchors[0].Y);chin=(int)MathF.Round(anchors[1].Y);
        }
        if(bridge<top || chin>bottom || bridge>=nose || chin<=nose+6 || chin-bridge<14)return [];
        Vector2 Point(int y)=>new(Edge(y,sign)*sign,y);
        var startPoint=anchors.Length==2?anchors[0]:Point(bridge);
        var endPoint=anchors.Length==2?anchors[1]:Point(chin);
        var marks=new List<Vector2>{startPoint,endPoint};
        float baseline=startPoint.X-sign*(chin-bridge)*.24f;
        if(baseline<0 || baseline>=width)return [];
        bool Pair(int row)
        {
            var pt=Point(row);
            if((pt.X-baseline)*sign<2)return false;
            marks.Add(new(baseline,row));marks.Add(pt);
            return true;
        }
        int Peak(float from,float to)
        {
            int a=nose+(int)((chin-nose)*from),b=nose+(int)((chin-nose)*to);
            return Enumerable.Range(a,b-a+1).MaxBy(y=>Edge(y,sign));
        }
        if(!Pair(nose))return [];
        if(Pair(Peak(.23f,.6f)))Pair(Peak(.72f,.96f));
        return marks.ToArray();
    }
}
