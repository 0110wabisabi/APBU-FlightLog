using System;
using System.IO;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using System.Runtime.InteropServices;

namespace FlightLog {
class Panel : Form {
    static readonly string Dir=AppDomain.CurrentDomain.BaseDirectory;
    static readonly string Saves=Path.Combine(Dir,"Saves");
    static readonly string[] Phases={"机场","登机","起飞","巡航","进近","已降落","结算","结束"};
    readonly Timer timer=new Timer{Interval=850};
    readonly ListBox list=new ListBox();
    readonly CheckBox auto=new CheckBox();
    Label status,score,note,detail;
    Button record,recover,join;
    Game game;
    Scene previous;
    LoadRequest pending;
    Label guide;
    Button launch;
    bool busy,keys;
    byte[] last;
    DateTime retry;
    static Color navy=Color.FromArgb(21,43,65),teal=Color.FromArgb(0,111,106),muted=Color.FromArgb(69,90,106);
    [DllImport("user32.dll")]static extern bool RegisterHotKey(IntPtr h,int id,uint mods,uint key);
    [DllImport("user32.dll")]static extern bool UnregisterHotKey(IntPtr h,int id);
    [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr h,out int pid);
    [DllImport("user32.dll")]static extern bool SetProcessDPIAware();

    T Place<T>(T ctrl,int x,int y,int w,int h) where T:Control{
        ctrl.SetBounds(x,y,w,h); Controls.Add(ctrl);return ctrl;
    }
    Label Line(string text,int y,int size,Color color,int h=28){
        return Place(new Label{Text=text,ForeColor=color,TextAlign=ContentAlignment.MiddleLeft,
            Font=new Font("Microsoft YaHei UI",size*0.75f,FontStyle.Regular,GraphicsUnit.Point)},24,y,652,h);
    }
    Button Btn(string text,int x,int y,int width,Color color,Action handler){
        var b=Place(new Button{Text=text,FlatStyle=FlatStyle.Flat,BackColor=color,ForeColor=Color.White,Cursor=Cursors.Hand},x,y,width,40);
        b.FlatAppearance.BorderSize=0;
        b.EnabledChanged+=delegate{ b.BackColor=b.Enabled?color:Color.FromArgb(214,224,230); };
        b.Click+=delegate{Run(handler);};return b;
    }
    class Slot{
        public string Path;
        public Career C;
        public bool Partial{get{return Path.EndsWith("-partial.tjs");}}
        public override string ToString(){
            string kind=Partial?"途中":Path.EndsWith("-auto.tjs")?"自动":"手动";
            return "  "+File.GetLastWriteTime(Path).ToString("MM-dd  HH:mm:ss")+"    "+kind+"     "+C.Caption;
        }
    }
    Slot Current {get{return list.SelectedItem as Slot;}}
    Panel(){
        SuspendLayout();
        Text="航班日志  1.1   /   ALL PASSENGERS BUCKLE UP Demo   ·   "+Career.Build;
        Font=new Font("Microsoft YaHei UI",10.5f,FontStyle.Regular,GraphicsUnit.Point);
        AutoScaleMode=AutoScaleMode.Dpi; AutoScaleDimensions=new SizeF(96,96);
        FormBorderStyle=FormBorderStyle.FixedSingle; MaximizeBox=false;
        ClientSize=new Size(700,586); BackColor=Color.FromArgb(242,246,248);
        StartPosition=FormStartPosition.CenterScreen;
        Line("航班日志    /    房主工具",13,22,navy,38);
        auto.Text="在机场自动存档"; auto.Checked=true; auto.ForeColor=teal;
        Place(auto,509,18,168,30);
        status=Line("正在检查游戏",57,15,teal);
        score=Line("从 Steam 开局后可读取进度",86,17,navy,32);
        record=Btn("保存进度   Ctrl+Alt+S",24,132,206,teal,SaveNow);
        recover=Btn("读取选中存档",240,132,174,navy,Restore);
        join=Btn("复制加入链接   Ctrl+Alt+J",424,132,252,navy,Join);
        guide=Line("可提前选择存档，点击「读取选中存档」预约恢复。",181,14,teal);
        Line("途中存档只保留经营数值。读档从机场重新选航班，无法恢复空中现场。",206,14,muted);
        Line("本地存档",245,17,navy);
        launch=Btn("启动游戏",322,238,128,teal,delegate{
            if(game!=null && !game.Ended){Tell("游戏已启动，请切换到游戏。");return;}
            Process.Start(new ProcessStartInfo("steam://rungameid/5734740"){UseShellExecute=true});
            Tell("已请求 Steam 启动游戏。请选择单人或独自开房，再进入机场。");
        });
        Btn("刷新",460,238,80,muted,delegate{RefreshList(null);});
        Btn("打开文件夹",550,238,126,muted,delegate{Process.Start(Saves);});
        list.BackColor=Color.White;list.ForeColor=navy;list.BorderStyle=BorderStyle.FixedSingle;
        list.IntegralHeight=false; list.HorizontalScrollbar=true;
        Place(list,24,290,652,138);
        detail=Line("",433,14,muted);
        list.SelectedIndexChanged+=delegate{ShowSlot();};
        list.DoubleClick+=delegate{if(Current!=null && pending==null)Run(Restore);};
        Line("中途加入  /  仅分享给好友。若链接不可用，按 Esc → INVITE FRIENDS。",470,14,muted);
        Line("房间需有空位并允许加入。好友掉线后可尝试 REJOIN LAST FLIGHT。",495,14,muted);
        note=Line("请保持工具开启。快捷键仅在游戏前台时启用。",532,14,teal,44);
        record.Enabled=recover.Enabled=join.Enabled=false;
        ResumeLayout(true);
        timer.Tick+=delegate{Poll();};
        Shown+=delegate{list.Height=detail.Top-list.Top-6;Run(delegate{RefreshList(null);});Poll();timer.Start();};
        FormClosed+=delegate{timer.Stop();SetKeys(false);if(game!=null)game.Dispose();};
    }
    void ShowSlot(){
        var s=Current;
        detail.Text=s==null?"暂无可用存档":s.C.Detail+"      "+(s.Partial?"途中记录，读档须重飞当班":"机场记录");
        UpdateRequest();
    }
    void UpdateRequest(){
        recover.Enabled=pending!=null || Current!=null;
        recover.Text=pending==null?"读取选中存档":"取消预约读档";
        if(pending!=null){
            guide.Text=String.Format("已预约第 {0} 天，等待独自进入新局机场。剩余 {1} 分钟，可随时取消。",
                pending.Progress.Day,Math.Max(1,(int)Math.Ceiling((pending.Expires-DateTime.UtcNow).TotalMinutes)));
        }else{
            guide.Text=previous==null?"选好存档，点击「读取选中存档」可提前预约。再启动游戏，独自进入机场。":previous.LoadHint;
        }
    }
    void ClearRequest(){
        pending=null;
        UpdateRequest();
    }
    void RefreshList(string focus){
        Directory.CreateDirectory(Saves);
        int invalid=0;list.BeginUpdate();
        try{
            list.Items.Clear();
            foreach(string path in Directory.GetFiles(Saves,"*.tjs").OrderByDescending(x=>x)){
                try{
                    var s=new Slot{Path=path,C=Career.Read(path)};
                    list.Items.Add(s);
                    if(path==focus)list.SelectedItem=s;
                }catch(IOException){invalid++;}catch(InvalidDataException){invalid++;}
            }
            if(Current==null && list.Items.Count>0)list.SelectedIndex=0;
            ShowSlot();
        }finally{list.EndUpdate();}
        if(invalid>0)Tell("跳过 "+invalid+" 份损坏或不兼容的存档。",true);
    }
    void Tell(string message,bool warn=false){
        note.ForeColor=warn?Color.FromArgb(158,61,29):teal;
        note.Text=DateTime.Now.ToString("HH:mm:ss")+"   "+message;
    }
    void Run(Action action){
        if(busy)return;
        busy=true;
        try{action();}catch(Exception e){Tell(e.Message,true);}
        finally{busy=false;Poll();}
    }
    void SetKeys(bool on){
        if(on==keys)return;
        if(on){
            bool a=RegisterHotKey(Handle,1,0x4003,(uint)Keys.S);
            bool b=RegisterHotKey(Handle,2,0x4003,(uint)Keys.J);
            if(!a || !b) Tell("部分快捷键已被占用，请切到工具窗口点击按钮。",true);
        }else{
            UnregisterHotKey(Handle,1);UnregisterHotKey(Handle,2);
        }
        keys=on;
    }
    bool InGame(){
        int pid;
        return game!=null && GetWindowThreadProcessId(GetForegroundWindow(),out pid)!=0 && pid==game.Pid;
    }
    protected override void WndProc(ref Message m){
        if(m.Msg==0x312 && InGame()){
            if(m.WParam.ToInt32()==1)Run(SaveNow);
            if(m.WParam.ToInt32()==2)Run(Join);
            return;
        }
        base.WndProc(ref m);
    }
    void Poll(){
        if(busy)return;
        try{
            if(pending!=null && DateTime.UtcNow>=pending.Expires){
                ClearRequest();Tell("预约已过期，请重新选择存档。",true);
            }
            if(game!=null && game.Ended){
                game.Dispose();game=null;last=null;previous=null;
                if(pending!=null){ClearRequest();Tell("游戏已关闭，预约已取消。");}
            }
            if(game==null){
                if(DateTime.UtcNow<retry){UpdateRequest();return;}
                retry=DateTime.UtcNow.AddSeconds(4);
                game=new Game(Path.GetFullPath(Path.Combine(Dir,"..")));
            }
            var s=game.Snapshot();
            SetKeys(InGame());
            int capacity=0;
            if(s.Online){try{game.Invite(out capacity);}catch(Exception){capacity=0;}}
            string seats=capacity>=s.Players?s.Players+"/"+capacity:s.Players.ToString();
            status.Text=(s.Online?"联机房主":"单人")+"   /   "+(s.Staging?"机组大厅":Phases[s.Phase])+"   /   "+seats+" 人    ·    "+
                (s.CanLoad?"可以读档":s.AtDesk?"机场存档点":s.CanSave?"可保存经营数值":"等待可存档阶段");
            score.Text=s.Progress.Caption;
            record.Enabled=s.CanSave;join.Enabled=s.Online;
            if(pending!=null && pending.Ready(s,previous)){
                var request=pending;
                ClearRequest();
                previous=null;
                try{ApplySave(s,request);}
                catch(Exception ex){Tell("自动读档已停止。"+ex.Message,true);}
                return;
            }
            bool changed=last==null || !s.Progress.Data.SequenceEqual(last);
            if(auto.Checked && s.AtDesk && !s.Progress.Fresh && s.Same(previous) && changed){
                try{
                    var file=s.Progress.Save(Saves,true);
                    last=s.Progress.Data;RefreshList(file);Tell("已自动保存第 "+s.Progress.Day+" 天的机场进度。");
                }catch(Exception e){auto.Checked=false;Tell("自动存档暂停。"+e.Message,true);}
            }
            previous=s;
        }catch(Exception e){
            SetKeys(false);previous=null;record.Enabled=join.Enabled=false;
            status.Text=e.Message;
            score.Text=pending!=null?pending.Progress.Caption:"请独自进入新局机场，先不要选航班";
        }finally{
            launch.Enabled=game==null;
            UpdateRequest();
            if(pending!=null && previous!=null && !previous.CanLoad)score.Text=previous.LoadHint;
        }
    }
    void SaveNow(){
        var s=game.Stable();
        if(!s.CanSave)throw new InvalidOperationException("当前无法存档，请等候下一次进入机场");
        string file=s.Progress.Save(Saves,false,!s.AtDesk);
        if(s.AtDesk)last=s.Progress.Data;
        RefreshList(file);
        Tell(s.AtDesk?"已保存机场进度。":"已保存经营数值。读档会回到机场，当前航班须重飞。");
    }
    void Restore(){
        if(pending!=null){ClearRequest();Tell("已取消预约，没有写入游戏。");return;}
        Slot slot=Current;
        if(slot==null)return;
        Scene s=null;
        if(game!=null && !game.Ended){
            try{s=game.Snapshot();}catch(InvalidOperationException){}
        }
        bool now=s!=null && s.CanLoad;
        var c=Career.Read(slot.Path);
        string msg=c.Caption+"\n"+c.Detail+"\n\n"+
            (slot.Partial?"这是途中记录。当班将重飞，已入账的收益可能重复。\n":"")+
            "只恢复经营数值，航线、乘客和道具沿用新局。\n\n"+
            (now?"请勿在读档时切换房间或邀请好友。确认现在读取？":
                (s==null?"请从 Steam 启动游戏，选择单人或独自开房。":s.LoadHint)+
                "\n进入新局第 1 天的机场后，请暂时不要选航班。\n确认后 15 分钟内，工具会在满足条件时自动恢复一次。\n\n确认预约读档？");
        if(MessageBox.Show(this,msg,now?"恢复经营进度":"预约读档",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
        var request=new LoadRequest(slot.Path,c);
        if(now)ApplySave(s,request);
        else{
            pending=request;
            previous=null;
            Tell("已预约。进入机场后等待约 3 秒，确认天数和现金后再邀请好友。");
        }
    }
    void ApplySave(Scene s,LoadRequest request){
        Career c=request.Verify();
        game.Restore(s,c);last=c.Data;
        Tell("已读取并核对第 "+c.Day+" 天，现金 "+c.Money.ToString("N0")+"。现在可以邀请好友。");
    }
    void Join(){
        int capacity;
        string uri=game.Invite(out capacity);
        if(capacity>0 && game.Snapshot().Players>=capacity)throw new InvalidOperationException("当前房间已满，请等有空位后再邀请。");
        Clipboard.SetText(uri);
        Tell("已复制当前 Steam 房间链接，含房主 Steam ID。请私发给好友，用 Win+R 打开。");
    }
    [STAThread] static void Main(string[] args){
        SetProcessDPIAware();
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        bool first;
        using(var mutex=new System.Threading.Mutex(true,@"Local\TrashJetFlightLog27472029",out first)){
            if(first){
                var panel=new Panel();
                if(args.Contains("--minimized"))panel.WindowState=FormWindowState.Minimized;
                Application.Run(panel);
            }
            else MessageBox.Show("航班日志已在运行，请从任务栏打开。");
        }
    }
}
}
