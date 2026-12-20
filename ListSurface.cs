using System;
using System.Drawing;
using System.Windows.Forms;

partial class Player {
    // Keep ListBox keyboard, wheel and selection semantics. Only the scrollbar is skinned.
    sealed class ListSurface:Panel {
        readonly QueueList list;
        readonly Panel clip=new Panel{BackColor=Color.Black};
        readonly Surface rail;
        internal Control Slider {get{return rail;}}
        readonly int thickness;
        int grab;
        int VisibleRows {get{return Math.Max(1,Height/Math.Max(1,list.ItemHeight));}}
        int Last {get{return Math.Max(0,list.Items.Count-VisibleRows);}}
        Rectangle Thumb {
            get {
                int h=Math.Min(Height,Math.Max(thickness*2,Height*VisibleRows/Math.Max(1,list.Items.Count)));
                return new Rectangle(1,Math.Max(0,(Height-h)*list.TopIndex/Math.Max(1,Last)),thickness-2,h);
            }
        }
        internal ListSurface(QueueList source,int size){
            list=source;thickness=size;
            BackColor=Color.Black;
            rail=new Surface{BackColor=Color.FromArgb(25,27,40)};
            clip.Controls.Add(list);
            Controls.Add(clip);Controls.Add(rail);
            list.scrollChanged=LayoutRail;
            Resize+=delegate{LayoutRail();};
            rail.Paint+=(o,e)=>{
                var g=e.Graphics;var thumb=Thumb;
                ControlPaint.DrawBorder3D(g,rail.ClientRectangle,Border3DStyle.SunkenOuter);
                if(thumb.Height<=0)return;
                g.FillRectangle(Brushes.Goldenrod,thumb);
                ControlPaint.DrawBorder3D(g,thumb,Border3DStyle.Raised);
                int y=thumb.Top+thumb.Height/2;
                for(int i=-3;i<=3;i+=3)g.DrawLine(Pens.SaddleBrown,4,y+i,thickness-5,y+i);
            };
            rail.MouseDown+=(o,e)=>{
                if(e.Button!=MouseButtons.Left)return;
                list.Focus();
                var t=Thumb;
                grab=t.Contains(e.Location)?e.Y-t.Top:t.Height/2;
                rail.Capture=true;ScrollTo(e.Y);
            };
            rail.MouseMove+=(o,e)=>{if(rail.Capture)ScrollTo(e.Y);};
            rail.MouseUp+=delegate{rail.Capture=false;};
            rail.MouseWheel+=(o,e)=>SetTop(list.TopIndex-3*Math.Sign(e.Delta));
        }
        void LayoutRail(){
            if(IsDisposed || list.IsDisposed || rail.IsDisposed)return;
            bool needed=Last>0;
            rail.Visible=needed;
            rail.SetBounds(Width-thickness,0,thickness,Height);
            // The native scroll area stays outside the exposed part of the list.
            clip.SetBounds(0,0,Math.Max(1,Width-(needed?thickness:0)),Height);
            list.SetBounds(0,0,clip.Width+(needed?SystemInformation.VerticalScrollBarWidth:0),Height);
            rail.Invalidate();
        }
        void ScrollTo(int y){
            int span=Height-Thumb.Height;
            if(span>0)SetTop((int)Math.Round((y-grab)*(double)Last/span));
        }
        void SetTop(int top){
            list.TopIndex=Math.Max(0,Math.Min(Last,top));
            rail.Invalidate();
        }
    }
}
