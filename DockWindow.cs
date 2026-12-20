using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

// A drag is always computed from its starting rectangles, never from a snapped position.
class DockWindow:Form {
    protected float scale=1;
    protected int D(int x){return (int)Math.Round(x*scale);}
    protected DockWindow main;
    protected readonly List<DockWindow> panes=new List<DockWindow>();
    protected bool folded;
    const int L=1,R=2,T=4,B=8;
    int edges;
    Point start;
    Control captured;
    Rectangle original;
    internal int adjustments;
    Dictionary<DockWindow,Rectangle> group;
    internal DockWindow(){
        using(var g=CreateGraphics())scale=g.DpiX/96;
        FormBorderStyle=FormBorderStyle.None;
        AutoScaleMode=AutoScaleMode.None;
        BackColor=Color.FromArgb(35,38,47);
        DoubleBuffered=true;ResizeRedraw=true;
        main=this;
        BindFrame(this);
    }
    IEnumerable<DockWindow> Others(){
        if(main!=this && main.Visible)yield return main;
        foreach(var p in main.panes)if(p!=this && !p.IsDisposed && p.Visible)yield return p;
    }
    static bool Overlap(int a,int b,int c,int d){return Math.Min(b,d)>Math.Max(a,c);}
    static int Touch(Rectangle a,Rectangle b){
        if(Overlap(a.Top,a.Bottom,b.Top,b.Bottom)){
            if(a.Right==b.Left)return R;
            if(a.Left==b.Right)return L;
        }
        if(Overlap(a.Left,a.Right,b.Left,b.Right)){
            if(a.Bottom==b.Top)return B;
            if(a.Top==b.Bottom)return T;
        }
        return 0;
    }
    protected Dictionary<DockWindow,Rectangle> Cluster(){
        var boxes=new Dictionary<DockWindow,Rectangle>{{this,Bounds}};
        if(this==main){
            var todo=new Queue<DockWindow>();
            todo.Enqueue(this);
            while(todo.Count>0){
                var r=boxes[todo.Dequeue()];
                foreach(var w in Others())if(!boxes.ContainsKey(w) && Touch(r,w.Bounds)!=0){
                    boxes.Add(w,w.Bounds);todo.Enqueue(w);
                }
            }
        }
        return boxes;
    }
    int Edge(Point p){
        int grip=D(5);
        if(!folded && p.X>=Width-D(15) && p.Y>=Height-D(13))return R|B;
        int x=p.X<grip?L:p.X>=Width-grip?R:0;
        int y=folded?0:p.Y<grip?T:p.Y>=Height-grip?B:0;
        return x|y;
    }
    static Cursor Shape(int side){
        if(side==L || side==R)return Cursors.SizeWE;
        if(side==T || side==B)return Cursors.SizeNS;
        if(side==(R|B) || side==(L|T))return Cursors.SizeNWSE;
        return side!=0?Cursors.SizeNESW:Cursors.Default;
    }
    protected virtual void TitleDoubleClick(){}
    protected void BindFrame(Control surface){
        surface.MouseDown+=delegate(object o,MouseEventArgs e){
            if(e.Button!=MouseButtons.Left || SliderHit(surface,e.Location))return;
            Point screen=surface.PointToScreen(e.Location);
            int side=Edge(PointToClient(screen));
            if(e.Clicks==2 && side==0){TitleDoubleClick();return;}
            BeginDrag(screen,side);captured=surface;surface.Capture=true;
        };
        surface.MouseMove+=delegate(object o,MouseEventArgs e){
            Point screen=surface.PointToScreen(e.Location);
            if(captured==surface && surface.Capture)MoveDrag(screen,(ModifierKeys&Keys.Shift)!=0);
            else surface.Cursor=Shape(Edge(PointToClient(screen)));
        };
        surface.MouseUp+=delegate{if(captured==surface)surface.Capture=false;};
        surface.MouseCaptureChanged+=delegate{if(captured==surface && !surface.Capture){captured=null;group=null;}};
    }
    protected virtual bool SliderHit(Control surface,Point p){return false;}
    internal void BeginDrag(Point mouse,int handle){
        start=mouse;edges=handle;original=Bounds;
        group=Cluster();
    }
    static void Closer(ref int best,int delta){
        if(Math.Abs(delta)<Math.Abs(best))best=delta;
    }
    static void SnapTo(Rectangle a,Rectangle b,int handle,int margin,ref int dx,ref int dy){
        bool horizontal=a.Left<=b.Right+margin && a.Right>=b.Left-margin;
        bool vertical=a.Top<=b.Bottom+margin && a.Bottom>=b.Top-margin;
        if(!horizontal || !vertical)return;
        if(handle==0 || (handle&L)!=0){Closer(ref dx,b.Left-a.Left);Closer(ref dx,b.Right-a.Left);}
        if(handle==0 || (handle&R)!=0){Closer(ref dx,b.Left-a.Right);Closer(ref dx,b.Right-a.Right);}
        if(handle==0 || (handle&T)!=0){Closer(ref dy,b.Top-a.Top);Closer(ref dy,b.Bottom-a.Top);}
        if(handle==0 || (handle&B)!=0){Closer(ref dy,b.Top-a.Bottom);Closer(ref dy,b.Bottom-a.Bottom);}
    }
    internal void MoveDrag(Point mouse,bool free){
        if(group==null)return;
        int vx=mouse.X-start.X,vy=mouse.Y-start.Y;
        var r=original;
        if(edges==0)r.Offset(vx,vy);
        else r=ResizeEdges(original,vx,vy);
        int limit=D(12),dx=limit+1,dy=limit+1;
        if(!free){
            foreach(var pair in group){
                if(edges!=0 && pair.Key!=this)continue;
                Rectangle a=pair.Key==this?r:pair.Value;
                if(pair.Key!=this)a.Offset(vx,vy);
                SnapTo(a,Screen.FromRectangle(a).WorkingArea,edges,limit,ref dx,ref dy);
                foreach(var w in Others())if(!group.ContainsKey(w))SnapTo(a,w.Bounds,edges,limit,ref dx,ref dy);
            }
        }
        if(Math.Abs(dx)>limit)dx=0;
        if(Math.Abs(dy)>limit)dy=0;
        if(edges==0){
            r.Offset(dx,dy);
            var area=Screen.FromPoint(mouse).WorkingArea;
            r.Y=Math.Max(area.Top,Math.Min(area.Bottom-D(24),r.Y));
            r.X=Math.Max(area.Left-r.Width+D(80),Math.Min(area.Right-D(80),r.X));
            if(!free && group.Count>1 && Screen.AllScreens.Length==1){
                var span=group.Values.Aggregate(Rectangle.Union);
                if(span.Width<=area.Width)r.X=Math.Max(area.Left+original.Left-span.Left,Math.Min(area.Right+original.Left-span.Right,r.X));
                if(span.Height<=area.Height)r.Y=Math.Max(area.Top+original.Top-span.Top,Math.Min(area.Bottom+original.Top-span.Bottom,r.Y));
            }
        }else r=ResizeEdges(r,dx,dy);
        if(Bounds!=r)adjustments++;
        ApplyGroup(group,r);
    }
    Rectangle ResizeEdges(Rectangle from,int dx,int dy){
        int l=from.Left,t=from.Top,r=from.Right,b=from.Bottom;
        if((edges&L)!=0)l=Math.Min(r-MinimumSize.Width,l+dx);
        if((edges&T)!=0)t=Math.Min(b-MinimumSize.Height,t+dy);
        if((edges&R)!=0)r=Math.Max(l+MinimumSize.Width,r+dx);
        if((edges&B)!=0)b=Math.Max(t+MinimumSize.Height,b+dy);
        return Rectangle.FromLTRB(l,t,r,b);
    }
    protected void ResizeGroup(Dictionary<DockWindow,Rectangle> boxes,Rectangle target){ApplyGroup(boxes,target);}
    void ApplyGroup(Dictionary<DockWindow,Rectangle> boxes,Rectangle next){
        if(Bounds!=next)Bounds=next;
        var placed=new List<DockWindow>{this};
        for(int i=0;i<placed.Count;i++){
            var parent=placed[i];
            var old=boxes[parent];var now=parent.Bounds;
            foreach(var item in boxes){
                var child=item.Key;
                if(placed.Contains(child) || child.IsDisposed || !child.Visible)continue;
                var r=item.Value;
                int side=Touch(old,r);
                if(side==0)continue;
                r.Offset(now.X-old.X,now.Y-old.Y);
                if(side==R)r.X=now.Right;
                if(side==B)r.Y=now.Bottom;
                if(!Screen.AllScreens.Any(s=>s.WorkingArea.IntersectsWith(new Rectangle(r.X,r.Y,r.Width,D(22)))))
                    r=Fit(r,Screen.FromControl(this).WorkingArea);
                if(child.Bounds!=r)child.Bounds=r;
                placed.Add(child);
            }
        }
    }
    protected static Rectangle Fit(Rectangle r,Rectangle area){
        r.X=Math.Max(area.Left,Math.Min(area.Right-r.Width,r.X));
        r.Y=Math.Max(area.Top,Math.Min(area.Bottom-r.Height,r.Y));
        return r;
    }
    protected void Register(DockWindow child){
        child.main=this;panes.Add(child);
        child.FormClosed+=delegate{panes.Remove(child);};
    }
    protected void SetPinned(bool state){
        TopMost=state;
        foreach(var pane in panes)if(!pane.IsDisposed)pane.TopMost=state;
    }
    internal void Place(bool right){
        var area=Screen.FromControl(main).WorkingArea;
        var candidates=new List<Rectangle>();
        var others=Others().ToArray();
        foreach(var w in others){
            var below=new Rectangle(w.Left,w.Bottom,Width,Height);
            var beside=new Rectangle(w.Right,w.Top,Width,Height);
            candidates.Add(right?beside:below);candidates.Add(right?below:beside);
            candidates.Add(new Rectangle(w.Left-Width,w.Top,Width,Height));
            candidates.Add(new Rectangle(w.Left,w.Top-Height,Width,Height));
        }
        if(others.Length==0)return;
        // On a small monitor the site can fill the work area. Prefer corners
        // below the transport bar, and keep other panes unobscured.
        candidates.Add(new Rectangle(main.Right-Width,main.Top+D(166),Width,Height));
        candidates.Add(new Rectangle(main.Left,main.Top+D(166),Width,Height));
        candidates.Add(new Rectangle(main.Right-Width,main.Bottom-Height,Width,Height));
        candidates.Add(new Rectangle(main.Left,main.Bottom-Height,Width,Height));
        var choices=candidates.Select(r=>Fit(r,area)).Distinct();
        Bounds=choices.OrderBy(r=>others.Sum(w=>{
            var hit=Rectangle.Intersect(w.Bounds,r);
            long overlap=(long)hit.Width*hit.Height;
            if(w!=main)return overlap*5;
            return overlap+(overlap>0 && hit.Top<main.Top+D(166)?(long)Width*Height:0);
        })).ThenByDescending(r=>others.Any(w=>Touch(r,w.Bounds)!=0)).First();
    }
}
