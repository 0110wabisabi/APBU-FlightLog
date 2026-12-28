using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace FlightLog {
internal static class Palette {
    public static readonly Color Ink=Color.FromArgb(28,30,36);
    public static readonly Color Blue=Color.FromArgb(0,107,224);
    public static readonly Color Gray=Color.FromArgb(90,99,114);
    public static readonly Color Mist=Color.FromArgb(241,244,248);
    public static readonly Color Selection=Color.FromArgb(226,239,255);

    public static GraphicsPath Outline(RectangleF r,float radius){
        float d=Math.Min(Math.Min(r.Width,r.Height),2*radius);
        var path=new GraphicsPath();
        path.AddArc(r.X,r.Y,d,d,180,90);
        path.AddArc(r.Right-d,r.Y,d,d,270,90);
        path.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);
        path.AddArc(r.X,r.Bottom-d,d,d,90,90);
        path.CloseFigure();
        return path;
    }
    public static void Round(Graphics g,RectangleF r,float radius,Color fill){
        using(var path=Outline(r,radius))
        using(var brush=new SolidBrush(fill))g.FillPath(brush,path);
    }
    public static void Text(Graphics g,string text,Font font,Rectangle rect,Color color){
        TextRenderer.DrawText(g,text,font,rect,color,TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|
            TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding);
    }
}

internal sealed class SoftButton : Button {
    public bool Primary,Danger;
    bool hover;
    public SoftButton(){
        FlatStyle=FlatStyle.Flat;
        FlatAppearance.BorderSize=0;
        Cursor=Cursors.Hand;
        DoubleBuffered=true;
    }
    protected override void OnMouseEnter(EventArgs e){hover=true;Invalidate();base.OnMouseEnter(e);}
    protected override void OnMouseLeave(EventArgs e){hover=false;Invalidate();base.OnMouseLeave(e);}
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.Clear(BackColor);
        Color fill=Primary?Palette.Blue:Palette.Mist;
        Color text=Primary?Color.White:Danger?Color.FromArgb(192,43,48):Palette.Blue;
        if(!Enabled){fill=Color.FromArgb(236,239,243);text=Color.FromArgb(125,132,145);}
        else if(hover || Focused)fill=Primary?Color.FromArgb(0,83,191):Palette.Selection;
        if(Enabled && Danger)fill=hover?Color.FromArgb(255,221,221):Color.FromArgb(255,241,241);
        Palette.Round(g,new RectangleF(0,0,Width-1,Height-1),Height*.30f,fill);
        TextRenderer.DrawText(g,Text,Font,ClientRectangle,text,TextFormatFlags.HorizontalCenter|
            TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine);
        if(Focused && ShowFocusCues)ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(ClientRectangle,-5,-5));
    }
}

internal sealed class Toggle : CheckBox {
    public Toggle(){DoubleBuffered=true;Cursor=Cursors.Hand;}
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        int h=(int)(Height*.62),w=(int)(h*1.75),top=(Height-h)/2,pad=Math.Max(2,h/10);
        Palette.Round(g,new Rectangle(0,top,w,h),h/2f,Checked?Palette.Blue:Color.FromArgb(188,195,206));
        g.FillEllipse(Brushes.White,Checked?w-h+pad:pad,top+pad,h-2*pad,h-2*pad);
        int x=w+h/2;
        Palette.Text(g,Text,Font,new Rectangle(x,0,Width-x,Height),Palette.Ink);
        if(Focused && ShowFocusCues)ControlPaint.DrawFocusRectangle(g,ClientRectangle);
    }
}

internal sealed class FlightMark : Control {
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.ScaleTransform(Width/44f,Height/44f);
        Palette.Round(g,new RectangleF(0,0,43,43),13,Palette.Blue);
        using(var plane=new GraphicsPath()){
            plane.AddPolygon(new PointF[]{new PointF(20,8),new PointF(19,17),new PointF(7,25),
                new PointF(7,28),new PointF(19,24),new PointF(20,31),new PointF(16,34),
                new PointF(16,36),new PointF(22,34),new PointF(28,36),new PointF(28,34),
                new PointF(24,31),new PointF(25,24),new PointF(37,28),new PointF(37,25),
                new PointF(25,17),new PointF(24,8),new PointF(22,6)});
            g.TranslateTransform(22,22);
            g.RotateTransform(38);
            g.TranslateTransform(-22,-22);
            g.FillPath(Brushes.White,plane);
        }
    }
}
}
