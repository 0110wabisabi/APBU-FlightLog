using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace FlightLog {
internal static class Palette {
    public static readonly Color Night=Color.FromArgb(16,27,55);
    public static readonly Color Panel=Color.FromArgb(30,49,92);
    public static readonly Color Edge=Color.FromArgb(60,84,132);
    public static readonly Color Pale=Color.FromArgb(191,208,236);
    public static readonly Color Orange=Color.FromArgb(255,112,78);
    public static readonly Color Mint=Color.FromArgb(81,221,179);
    public static readonly Color Paper=Color.FromArgb(255,246,226);
    public static readonly Color Ink=Color.FromArgb(23,37,70);
    public static readonly Color Gray=Color.FromArgb(83,92,111);
    public static readonly Color Line=Color.FromArgb(212,201,179);
    public static readonly Color Field=Color.FromArgb(255,253,247);
    public static readonly Color Blue=Color.FromArgb(35,58,111);
    public static readonly Color Teal=Color.FromArgb(0,114,103);
    public static readonly Color Danger=Color.FromArgb(168,52,38);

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
    public static void Round(Graphics g,RectangleF r,float radius,Color fill,Color? edge=null,float thickness=1){
        using(var path=Outline(r,radius)){
            using(var brush=new SolidBrush(fill))g.FillPath(brush,path);
            if(edge.HasValue)using(var pen=new Pen(edge.Value,thickness))g.DrawPath(pen,path);
        }
    }
    public static void Text(Graphics g,string text,Font font,Rectangle rect,Color color,TextFormatFlags align=TextFormatFlags.Left){
        TextRenderer.DrawText(g,text,font,rect,color,align|TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|
            TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding);
    }
    public static Bitmap Logo(){
        // .NET Framework's Icon.ToBitmap can misread the compressed ICO frames.
        // Decode the 128px PNG directly, independent of the title bar icon.
        using(var file=typeof(Palette).Assembly.GetManifestResourceStream(typeof(Palette),"FlightLog.ico"))
        using(var reader=new BinaryReader(file)){
            file.Position=4;
            int count=reader.ReadUInt16();
            for(int i=0;i<count;i++){
                file.Position=6+i*16;
                if(reader.ReadByte()!=128 || reader.ReadByte()!=128)continue;
                file.Position+=6;
                int bytes=reader.ReadInt32();
                file.Position=reader.ReadUInt32();
                using(var stream=new MemoryStream(reader.ReadBytes(bytes)))
                using(var decoded=new Bitmap(stream))return new Bitmap(decoded);
            }
        }
        using(var icon=new Icon(typeof(Palette),"FlightLog.ico"))
        using(var small=new Icon(icon,48,48))return small.ToBitmap();
    }
    public static void DrawLogo(Graphics g,Image image,Rectangle bounds){
        var state=g.Save();
        int side=Math.Min(bounds.Width,bounds.Height);
        var dest=new Rectangle(bounds.X+(bounds.Width-side)/2,bounds.Y+(bounds.Height-side)/2,side,side);
        g.InterpolationMode=InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode=PixelOffsetMode.HighQuality;
        g.DrawImage(image,dest,0,0,image.Width,image.Height,GraphicsUnit.Pixel);
        g.Restore(state);
    }
    public static void Route(Graphics g,float x,float y,float width,Color line,Color plane){
        var state=g.Save();
        g.TranslateTransform(x,y);
        using(var p=new Pen(line,1.5f)){
            g.DrawEllipse(p,0,-3,6,6);
            p.DashPattern=new[]{3f,3f};
            g.DrawBezier(p,9,0,width*.38f,-38,width*.48f,33,width-22,-7);
        }
        Symbol(g,Glyph.Plane,width-10,-13,24,plane);
        g.Restore(state);
    }
    // All glyphs share a 20-unit grid, with the origin at the centre.
    public static void Symbol(Graphics g,Glyph kind,float x,float y,float size,Color color){
        if(kind==Glyph.None)return;
        var state=g.Save();
        g.TranslateTransform(x,y);
        g.ScaleTransform(size/20,size/20);
        using(var b=new SolidBrush(color))
        using(var p=new Pen(color,1.9f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round}){
            switch(kind){
            case Glyph.Plane:
                g.RotateTransform(-32);
                g.FillPolygon(b,new[]{new Point(-9,-6),new Point(-7,-6),new Point(-4,-2),new Point(0,-2),
                    new Point(-4,-10),new Point(-1,-10),new Point(5,-2),new Point(9,-2),new Point(11,0),
                    new Point(9,2),new Point(5,2),new Point(-1,10),new Point(-4,10),new Point(0,2),
                    new Point(-4,2),new Point(-7,6),new Point(-9,6),new Point(-8,0)});
                break;
            case Glyph.Search:
                g.DrawEllipse(p,-8,-8,12,12);g.DrawLine(p,3,3,8,8);break;
            case Glyph.Save:
                g.DrawPolygon(p,new[]{new Point(-8,-8),new Point(4,-8),new Point(8,-4),new Point(8,8),new Point(-8,8)});
                g.DrawRectangle(p,-4,1,8,7);g.DrawLine(p,-3,-4,2,-4);break;
            case Glyph.Folder:
                g.DrawPolygon(p,new[]{new Point(-9,-7),new Point(-2,-7),new Point(1,-4),new Point(9,-4),
                    new Point(9,7),new Point(-9,7)});g.DrawLine(p,-9,-1,9,-1);break;
            case Glyph.Refresh:
                g.DrawArc(p,-7,-7,14,14,-37,286);g.DrawLines(p,new[]{new Point(6,-9),new Point(6,-4),new Point(1,-4)});break;
            case Glyph.Load:
                g.DrawLine(p,0,-8,0,3);g.DrawLines(p,new[]{new Point(-5,-2),new Point(0,3),new Point(5,-2)});
                g.DrawLines(p,new[]{new Point(-8,3),new Point(-8,8),new Point(8,8),new Point(8,3)});break;
            case Glyph.Copy:
                g.DrawRectangle(p,-4,-4,11,12);g.DrawLines(p,new[]{new Point(-8,4),new Point(-8,-8),new Point(3,-8)});break;
            case Glyph.Trash:
                g.DrawLine(p,-8,-5,8,-5);g.DrawLine(p,-3,-8,3,-8);
                g.DrawPolygon(p,new[]{new Point(-6,-5),new Point(-5,8),new Point(5,8),new Point(6,-5)});
                g.DrawLine(p,-2,-1,-2,4);g.DrawLine(p,2,-1,2,4);break;
            case Glyph.Link:
                g.RotateTransform(-43);
                g.DrawArc(p,-10,-4,8,8,90,180);g.DrawArc(p,2,-4,8,8,-90,180);
                foreach(int i in new[]{-4,4}){g.DrawLine(p,-6,i,-2,i);g.DrawLine(p,2,i,6,i);}
                g.DrawLine(p,-4,0,4,0);break;
            case Glyph.Globe:
                g.DrawEllipse(p,-8,-8,16,16);g.DrawEllipse(p,-3,-8,6,16);g.DrawLine(p,-8,0,8,0);break;
            case Glyph.Back:
                g.DrawLine(p,-7,0,8,0);g.DrawLines(p,new[]{new Point(-1,-6),new Point(-7,0),new Point(-1,6)});break;
            case Glyph.Cancel:
                g.DrawLine(p,-6,-6,6,6);g.DrawLine(p,-6,6,6,-6);break;
            }
        }
        g.Restore(state);
    }
}

internal enum Glyph {None,Plane,Search,Save,Folder,Refresh,Load,Copy,Trash,Link,Globe,Back,Cancel}

internal sealed class SoftButton : Button {
    public bool Primary {get;set;}
    public bool Danger {get;set;}
    public bool Quiet {get;set;}
    public Glyph Symbol {get;set;}
    bool hover,pressed;
    public SoftButton(){
        FlatStyle=FlatStyle.Flat;
        FlatAppearance.BorderSize=0;
        Cursor=Cursors.Hand;
        DoubleBuffered=true;
    }
    protected override void OnMouseEnter(EventArgs e){hover=true;Invalidate();base.OnMouseEnter(e);}
    protected override void OnMouseLeave(EventArgs e){hover=pressed=false;Invalidate();base.OnMouseLeave(e);}
    protected override void OnMouseDown(MouseEventArgs e){pressed=e.Button==MouseButtons.Left;Invalidate();base.OnMouseDown(e);}
    protected override void OnMouseUp(MouseEventArgs e){pressed=false;Invalidate();base.OnMouseUp(e);}
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.Clear(BackColor);
        bool warm=BackColor==Palette.Paper,active=hover || (Focused && ShowFocusCues);
        var fill=Primary?Palette.Orange:Palette.Blue;
        var edge=Primary?Color.FromArgb(255,151,116):Color.FromArgb(73,101,159);
        var shade=Primary?Color.FromArgb(172,57,38):Color.FromArgb(11,22,48);
        var ink=Primary?Palette.Night:Color.White;
        if(active)fill=Primary?Color.FromArgb(255,140,96):Color.FromArgb(48,78,142);
        if(Quiet || Danger){
            fill=active?Color.FromArgb(255,232,196):Palette.Field;
            edge=Palette.Line;ink=Danger?Palette.Danger:Palette.Ink;shade=Color.FromArgb(197,185,166);
        }
        if(!Enabled){
            fill=warm?Color.FromArgb(232,225,211):Color.FromArgb(39,56,94);
            ink=warm?Color.FromArgb(110,108,106):Color.FromArgb(157,173,201);
            edge=warm?Palette.Line:Palette.Edge;shade=edge;
        }
        float u=Height/36f,lift=Enabled?2.6f*u:0;
        float top=pressed && Enabled?lift:0;
        if(lift>0)Palette.Round(g,new RectangleF(0,lift,Width-1,Height-lift-1),7*u,shade);
        Palette.Round(g,new RectangleF(u,top+u,Width-2*u,Height-lift-2*u),6*u,fill,edge,u);
        var r=new Rectangle(0,(int)top,Width,Height-(int)lift);
        if(Symbol!=Glyph.None){
            int size=(int)(17*u),gap=(int)(6*u);
            int w=TextRenderer.MeasureText(g,Text,Font,Size.Empty,TextFormatFlags.NoPadding|TextFormatFlags.SingleLine).Width;
            int left=Math.Max((int)(4*u),(Width-w-size-gap)/2);
            Palette.Symbol(g,Symbol,left+size/2,r.Y+r.Height/2,size,Enabled && !Primary && !Danger && !Quiet?Palette.Orange:ink);
            r.X=left+size+gap;r.Width=Width-r.X-(int)(3*u);
        }
        Palette.Text(g,Text,Font,r,ink,Symbol==Glyph.None?TextFormatFlags.HorizontalCenter:TextFormatFlags.Left);
        if(Focused && ShowFocusCues)ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(ClientRectangle,-5,-5),ink,fill);
    }
}

internal sealed class Toggle : CheckBox {
    public Toggle(){DoubleBuffered=true;Cursor=Cursors.Hand;}
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        int h=(int)(Height*.6),w=(int)(h*1.8),top=(Height-h)/2,pad=Math.Max(2,h/7);
        Palette.Round(g,new Rectangle(0,top,w,h),h/2f,Checked?Palette.Mint:Color.FromArgb(87,106,145));
        using(var brush=new SolidBrush(Checked?Palette.Night:Color.White))
            g.FillEllipse(brush,Checked?w-h+pad:pad,top+pad,h-2*pad,h-2*pad);
        int x=w+h/2;
        Palette.Text(g,Text,Font,new Rectangle(x,0,Width-x,Height),Color.White);
        if(Focused && ShowFocusCues)ControlPaint.DrawFocusRectangle(g,ClientRectangle,Color.White,BackColor);
    }
}
}
