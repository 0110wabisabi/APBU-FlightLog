using System;
using System.Drawing;
using System.Windows.Forms;

namespace FlightLog {
internal sealed class FloatingLog : Form {
    readonly Timer reset = new Timer { Interval=3500 };
    readonly Form main;
    Point anchor, origin;
    bool dragging, moved, pinned;
    string message;
    public FloatingLog(Form mainWindow) {
        main=mainWindow;
        FormBorderStyle=FormBorderStyle.None;
        ShowInTaskbar=false;
        TopMost=true;
        DoubleBuffered=true;
        StartPosition=FormStartPosition.Manual;
        BackColor=Color.FromArgb(32,38,51);
        ForeColor=Color.White;
        Cursor=Cursors.Hand;
        Font=new Font("Microsoft YaHei UI",10,FontStyle.Bold);
        using(var g=CreateGraphics()){
            float scale=g.DpiX/96;
            ClientSize=new Size((int)(190*scale),(int)(58*scale));
        }
        using(var shape=Palette.Outline(ClientRectangle,Height*.28f))Region=new Region(shape);
        reset.Tick+=delegate{reset.Stop();message=null;UpdateVisibility();};
    }
    protected override bool ShowWithoutActivation {get{return true;}}
    protected override CreateParams CreateParams {
        get {var cp=base.CreateParams;cp.ExStyle|=0x08000000 | 0x80;return cp;}
    }
    public void Configure(bool enabled){
        pinned=enabled;
        message=null;
        reset.Stop();
        UpdateVisibility();
    }
    public void DisplayOn(Screen screen){
        if(dragging || (moved && Screen.FromControl(this).DeviceName==screen.DeviceName))return;
        var bounds=screen.WorkingArea;
        Location=new Point(bounds.Right-Width-20,bounds.Top+24);
    }
    void UpdateVisibility(){
        if(pinned || message!=null){
            if(!Visible)Show();
            Invalidate();
        }else Hide();
    }
    public void Status(string text){
        message=text;
        reset.Stop();reset.Start();
        UpdateVisibility();
    }
    protected override void OnPaint(PaintEventArgs e) {
        base.OnPaint(e);
        var g=e.Graphics;
        int unit=Math.Max(1,Height/14);
        g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        var accent=Color.FromArgb(141,199,255);
        Palette.Round(g,new Rectangle(2*unit,2*unit,9*unit,10*unit),unit*2,Palette.Blue);
        using(var pen=new Pen(Color.White,Math.Max(1,unit/2))){
            g.DrawLine(pen,5*unit,3*unit,5*unit,11*unit);
            for(int y=5;y<=8;y+=2)g.DrawLine(pen,6*unit,y*unit,9*unit,y*unit);
        }
        var flags=TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine;
        int left=12*unit;
        TextRenderer.DrawText(g,message??Ui.Pick("飞行日志","FlightLog"),Font,
            new Rectangle(left,unit,Width-left-unit,Height/2),message==null?ForeColor:accent,flags);
        using(var small=new Font(Font.FontFamily,8.5f))
            TextRenderer.DrawText(g,Ui.Pick("点击打开 · 拖动移位","Click to open · Drag"),small,
                new Rectangle(left,Height/2,Width-left-unit,Height/2-unit),Color.LightSteelBlue,flags);
    }
    protected override void OnMouseDown(MouseEventArgs e){
        base.OnMouseDown(e);
        if(e.Button!=MouseButtons.Left)return;
        anchor=Cursor.Position;origin=Location;dragging=false;Capture=true;
    }
    protected override void OnMouseMove(MouseEventArgs e){
        base.OnMouseMove(e);
        if(!Capture || e.Button!=MouseButtons.Left)return;
        Point pos=Cursor.Position;
        int dx=pos.X-anchor.X,dy=pos.Y-anchor.Y;
        if(!dragging && Math.Abs(dx)+Math.Abs(dy)<6)return;
        dragging=moved=true;
        Rectangle bounds=Screen.FromPoint(pos).WorkingArea;
        Location=new Point(Math.Max(bounds.Left,Math.Min(bounds.Right-Width,origin.X+dx)),
            Math.Max(bounds.Top,Math.Min(bounds.Bottom-Height,origin.Y+dy)));
    }
    protected override void OnMouseUp(MouseEventArgs e){
        base.OnMouseUp(e);
        if(e.Button!=MouseButtons.Left)return;
        Capture=false;
        if(!dragging){
            main.Show();main.WindowState=FormWindowState.Normal;main.Activate();
        }
        dragging=false;
    }
    protected override void Dispose(bool disposing){
        if(disposing)reset.Dispose();
        base.Dispose(disposing);
    }
}
}
