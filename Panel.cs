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
    static readonly string[] EnglishPhases={"Airport","Boarding","Takeoff","Cruise","Approach","Landed","Results","Finished"};
    readonly Timer timer=new Timer{Interval=850};
    readonly Timer focusTimer=new Timer{Interval=100};
    readonly ListBox list=new ListBox();
    readonly CheckBox auto=new CheckBox();
    readonly CheckBox chat=new CheckBox(), pin=new CheckBox();
    readonly ComboBox language=new ComboBox();
    readonly TextBox saveKey=new TextBox(), linkKey=new TextBox();
    ChatNotice notice;
    bool syncing;
    DateTime lastAnnouncement;
    Label status,score,note,detail;
    Button record,recover,join;
    Game game;
    Scene previous;
    LoadRequest pending;
    Label guide;
    Action updateLabels;
    Button launch;
    FloatingLog floating;
    Preferences preferences;
    bool busy,keys;
    byte[] last;
    DateTime retry;
    DateTime bindingsChanged;
    static Color navy=Color.FromArgb(21,43,65),teal=Color.FromArgb(0,111,106),muted=Color.FromArgb(69,90,106);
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
            string kind=Partial?Ui.Pick("途中", "Partial"):Path.EndsWith("-auto.tjs")?Ui.Pick("自动", "Auto"):Ui.Pick("手动", "Manual");
            return "  "+File.GetLastWriteTime(Path).ToString("MM-dd  HH:mm:ss")+"    "+kind+"     "+C.Caption;
        }
    }
    Slot Current {get{return list.SelectedItem as Slot;}}
    Panel(){
        preferences=new Preferences(Dir);
        Ui.English=preferences.Language=="en";
        SuspendLayout();
        Font=new Font("Microsoft YaHei UI",10.5f,FontStyle.Regular,GraphicsUnit.Point);
        AutoScaleMode=AutoScaleMode.Dpi; AutoScaleDimensions=new SizeF(96,96);
        FormBorderStyle=FormBorderStyle.FixedSingle; MaximizeBox=false;
        ClientSize=new Size(700,586); BackColor=Color.FromArgb(242,246,248);
        StartPosition=FormStartPosition.CenterScreen;
        var title=Line("",13,22,navy,38);
        title.Width=305;
        join=Btn("",345,12,181,navy,Join);
        language.DropDownStyle=ComboBoxStyle.DropDownList;
        language.Items.AddRange(new object[]{"简体中文","English"});
        Place(language,540,20,136,28);
        auto.Checked=true;
        Place(auto,24,239,169,34);
        Place(pin,209,239,146,34);
        Place(chat,370,239,306,34);
        foreach(var box in new[]{auto,pin,chat})box.ForeColor=teal;
        status=Line(Ui.Pick("正在检查游戏", "Checking game"),57,15,teal);
        score=Line(Ui.Pick("从 Steam 开局后可读取进度", "Start a game from Steam to restore progress"),86,17,navy,32);
        record=Btn("",24,132,206,teal,SaveNow);
        recover=Btn(Ui.Pick("读取选中存档", "Load selected"),240,132,174,navy,Restore);
        guide=Line(Ui.Pick("可提前选择存档，点击「读取选中存档」预约恢复。", "Choose a save to schedule a restore."),181,14,teal);
        var partial=Line("",206,14,muted);
        var local=Line("",288,17,navy);
        local.Width=180;
        launch=Btn(Ui.Pick("启动游戏", "Start game"),424,132,252,navy,delegate{
            if(game!=null && !game.Ended){Tell(Ui.Pick("游戏已启动，请切换到游戏。", "Switch to the running game."));return;}
            Process.Start(new ProcessStartInfo("steam://rungameid/5734740"){UseShellExecute=true});
            Tell(Ui.Pick("已请求 Steam 启动游戏。请选择单人或独自开房，再进入机场。", "Steam launch requested. Start alone and enter the airport."));
        });
        var refresh=Btn("",450,280,90,muted,delegate{RefreshList(null);});
        var folder=Btn("",550,280,126,muted,delegate{Process.Start(Saves);});
        list.BackColor=Color.White;list.ForeColor=navy;list.BorderStyle=BorderStyle.FixedSingle;
        list.IntegralHeight=false; list.HorizontalScrollbar=true;
        Place(list,24,330,652,103);
        detail=Line("",438,14,muted);
        list.SelectedIndexChanged+=delegate{ShowSlot();};
        list.DoubleClick+=delegate{if(Current!=null && pending==null)Run(Restore);};
        var saveLabel=Line("",481,14,muted);
        saveLabel.Width=120;
        var linkLabel=Place(new Label{TextAlign=ContentAlignment.MiddleLeft,ForeColor=muted},362,481,121,28);
        Place(saveKey,150,483,177,28);
        Place(linkKey,493,483,183,28);
        foreach(var box in new[]{saveKey,linkKey}){
            box.ReadOnly=true;
            box.BackColor=Color.White;
            box.KeyDown+=CaptureShortcut;
        }
        note=Line(Ui.Pick("请保持工具开启。快捷键仅在游戏前台时启用。", "Keep FlightLog open. Shortcuts work while the game has focus."),532,14,teal,44);
        floating=new FloatingLog(this);
        updateLabels=delegate {
            Text=Ui.Pick("飞行日志","FlightLog")+"  1.2.1   /   ALL PASSENGERS BUCKLE UP Demo   ·   "+Career.Build;
            title.Text=Ui.Pick("飞行日志    /    房主工具","FlightLog   /   Host tools");
            syncing=true;
            language.SelectedIndex=Ui.English?1:0;
            pin.Checked=preferences.Floating;
            chat.Checked=preferences.Chat;
            syncing=false;
            pin.Text=Ui.Pick("悬浮日志窗","Floating log");
            chat.Text=Ui.Pick("发送存档提示到游戏聊天（全队可见）","Send save notices to crew chat");
            auto.Text=Ui.Pick("在机场自动存档","Airport autosave");
            record.Text=Ui.Pick("保存进度","Save progress");
            join.Text=Ui.Pick("复制好友链接","Copy friend link");
            saveLabel.Text=Ui.Pick("存档快捷键","Save shortcut");
            linkLabel.Text=Ui.Pick("好友链接快捷键","Link shortcut");
            saveKey.Text=Preferences.Label(preferences.SaveKey);
            linkKey.Text=Preferences.Label(preferences.InviteKey);
            launch.Text=Ui.Pick("启动游戏","Start game");
            partial.Text=Ui.Pick("途中存档只保留经营数值。读档从机场重新选航班，无法恢复空中现场。", "Partial saves restore progress at the airport. You will fly the route again.");
            local.Text=Ui.Pick("本地存档", "Local saves");
            refresh.Text=Ui.Pick("刷新", "Refresh");
            folder.Text=Ui.Pick("打开文件夹", "Open folder");
        };
        updateLabels();
        language.SelectedIndexChanged+=UpdateOptions;
        pin.CheckedChanged+=UpdateOptions;
        chat.CheckedChanged+=UpdateOptions;
        record.Enabled=recover.Enabled=join.Enabled=false;
        ResumeLayout(true);
        timer.Tick+=delegate{Poll();};
        focusTimer.Tick+=delegate{
            HandleChat();
            SetKeys(!busy && previous!=null && InGame() && CanUseShortcuts());
        };
        Shown+=delegate{
            list.Height=detail.Top-list.Top-6;
            floating.DisplayOn(Screen.FromControl(this));
            floating.Configure(preferences.Floating);
            Run(delegate{RefreshList(null);});
            timer.Start();
            focusTimer.Start();
        };
        FormClosed+=delegate{
            timer.Dispose();
            focusTimer.Dispose();
            SetKeys(false);
            floating.Dispose();
            if(game!=null)game.Dispose();
        };
    }
    void ShowSlot(){
        var s=Current;
        detail.Text=s==null?Ui.Pick("暂无可用存档", "No valid saves"):s.C.Detail+"      "+(s.Partial?Ui.Pick("途中记录，读档须重飞当班", "Partial save · Replay flight"):Ui.Pick("机场记录", "Airport save"));
        UpdateRequest();
    }
    void UpdateRequest(){
        recover.Enabled=pending!=null || Current!=null;
        recover.Text=pending==null?Ui.Pick("读取选中存档", "Load selected"):Ui.Pick("取消预约读档", "Cancel restore");
        if(pending!=null){
            guide.Text=String.Format(Ui.Pick("已预约第 {0} 天，等待独自进入新局机场。剩余 {1} 分钟，可随时取消。", "Day {0} queued. Enter the new airport alone within {1} min."),
                pending.Progress.Day,Math.Max(1,(int)Math.Ceiling((pending.Expires-DateTime.UtcNow).TotalMinutes)));
        }else{
            guide.Text=previous==null?Ui.Pick("选好存档，点击「读取选中存档」可提前预约。再启动游戏，独自进入机场。", "Choose a save and click Load selected. Start a fresh run alone."):previous.LoadHint;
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
        if(invalid>0)Tell(Ui.Pick("跳过 ", "Skipped ")+invalid+Ui.Pick(" 份损坏或不兼容的存档。", " incompatible or damaged saves."),true);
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
        if(on)floating.DisplayOn(Screen.FromHandle(GetForegroundWindow()));
        if(on==keys)return;
        if(on){
            var bindings=new Bindings(Bindings.FilePath);
            bool a=!bindings.Blocked(preferences.SaveKey) && Shortcuts.Register(Handle,1,preferences.SaveKey);
            bool b=!bindings.Blocked(preferences.InviteKey) && Shortcuts.Register(Handle,2,preferences.InviteKey);
            if(!a || !b){
                string key=Preferences.Label(a?preferences.InviteKey:preferences.SaveKey);
                string warning=key+Ui.Pick(" 不可用，请检查主栏快捷键。"," unavailable. Check the shortcut fields.");
                Tell(warning,true);
                floating.Status(key+Ui.Pick(" 冲突"," conflict"));
            }
        }else{
            Shortcuts.UnregisterHotKey(Handle,1);
            Shortcuts.UnregisterHotKey(Handle,2);
        }
        keys=on;
    }
    bool InGame(){
        int pid;
        return game!=null && GetWindowThreadProcessId(GetForegroundWindow(),out pid)!=0 && pid==game.Pid;
    }
    protected override void WndProc(ref Message m){
        if(m.Msg==0x312 && keys && InGame()){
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
                ClearRequest();Tell(Ui.Pick("预约已过期，请重新选择存档。", "Restore expired. Choose a save again."),true);
            }
            if(game!=null && game.Ended){
                game.Dispose();game=null;last=null;previous=null;notice=null;
                if(pending!=null){ClearRequest();Tell(Ui.Pick("游戏已关闭，预约已取消。", "Game closed. Restore cancelled."));}
            }
            if(game==null){
                if(DateTime.UtcNow<retry){UpdateRequest();return;}
                retry=DateTime.UtcNow.AddSeconds(4);
                game=new Game(Path.GetFullPath(Path.Combine(Dir,"..")));
            }
            var s=game.Snapshot();
            DateTime modified=File.GetLastWriteTimeUtc(Bindings.FilePath);
            if(modified!=bindingsChanged){
                bindingsChanged=modified;
                SetKeys(false);
            }
            SetKeys(InGame() && previous!=null && CanUseShortcuts());
            int capacity=0;
            if(s.Online){try{game.Invite(out capacity);}catch(Exception){capacity=0;}}
            string seats=capacity>=s.Players?s.Players+"/"+capacity:s.Players.ToString();
            status.Text=(s.Online?Ui.Pick("联机房主", "Host"):Ui.Pick("单人", "Solo"))+"   /   "+(s.Staging?Ui.Pick("机组大厅", "Crew room"):(Ui.English?EnglishPhases:Phases)[s.Phase])+"   /   "+seats+Ui.Pick(" 人    ·    ", " players    ·    ")+
                (s.CanLoad?Ui.Pick("可以读档", "Ready to load"):s.AtDesk?Ui.Pick("机场存档点", "At airport"):s.CanSave?Ui.Pick("可保存经营数值", "Can save progress"):Ui.Pick("等待可存档阶段", "Waiting to save"));
            score.Text=s.Progress.Caption;
            record.Enabled=s.CanSave;join.Enabled=s.Online;
            if(pending!=null && pending.Ready(s,previous)){
                var request=pending;
                ClearRequest();
                previous=null;
                try{ApplySave(s,request);}
                catch(Exception ex){Tell(Ui.Pick("自动读档已停止。", "Auto restore stopped. ")+ex.Message,true);}
                return;
            }
            bool changed=last==null || !s.Progress.Data.SequenceEqual(last);
            if(auto.Checked && s.AtDesk && !s.Progress.Fresh && s.Same(previous) && changed){
                try{
                    var file=s.Progress.Save(Saves,true);
                    last=s.Progress.Data;
                    NotifyProgress(s,false,true);
                    RefreshList(file);Tell(Ui.Pick("已自动保存第 ", "Autosaved day ")+s.Progress.Day+Ui.Pick(" 天的机场进度。", " at the airport."));
                }catch(Exception e){auto.Checked=false;Tell(Ui.Pick("自动存档暂停。", "Autosave paused. ")+e.Message,true);}
            }
            previous=s;
        }catch(Exception e){
            SetKeys(false);previous=null;record.Enabled=join.Enabled=false;
            status.Text=e.Message;
            score.Text=pending!=null?pending.Progress.Caption:Ui.Pick("请独自进入新局机场，先不要选航班", "Enter the airport alone before selecting a flight.");
        }finally{
            launch.Enabled=game==null;
            UpdateRequest();
            if(pending!=null && previous!=null && !previous.CanLoad)score.Text=previous.LoadHint;
        }
    }
    void SaveNow(){
        var s=game.Stable();
        if(!s.CanSave)throw new InvalidOperationException(Ui.Pick("当前无法存档，请等候下一次进入机场", "Wait until the next airport to save"));
        string file=s.Progress.Save(Saves,false,!s.AtDesk);
        NotifyProgress(s,false);
        if(s.AtDesk)last=s.Progress.Data;
        RefreshList(file);
        Tell(s.AtDesk?Ui.Pick("已保存机场进度。", "Airport progress saved."):Ui.Pick("已保存经营数值。读档会回到机场，当前航班须重飞。", "Progress saved. Replay this flight from the airport when you load."));
    }
    void Restore(){
        if(pending!=null){ClearRequest();Tell(Ui.Pick("已取消预约，没有写入游戏。", "Scheduled restore cancelled."));return;}
        Slot slot=Current;
        if(slot==null)return;
        Scene s=null;
        if(game!=null && !game.Ended){
            try{s=game.Snapshot();}catch(InvalidOperationException){}
        }
        bool now=s!=null && s.CanLoad;
        var c=Career.Read(slot.Path);
        string msg=c.Caption+"\n"+c.Detail+"\n\n"+
            (slot.Partial?Ui.Pick("这是途中记录。当班将重飞，已入账的收益可能重复。\n", "Partial save. Replaying this flight may duplicate earnings.\n"):"")+
            Ui.Pick("只恢复经营数值，航线、乘客和道具沿用新局。\n\n", "Only career values are restored. Routes, passengers and items use the new run.\n\n")+
            (now?Ui.Pick("请勿在读档时切换房间或邀请好友。确认现在读取？", "Stay in this room and wait before inviting friends. Load now?"):
                (s==null?Ui.Pick("请从 Steam 启动游戏，选择单人或独自开房。", "Start the demo via Steam. Play solo or host alone."):s.LoadHint)+
                Ui.Pick("\n进入新局第 1 天的机场后，请暂时不要选航班。\n确认后 15 分钟内，工具会在满足条件时自动恢复一次。\n\n确认预约读档？", "\nWait at the day 1 airport before choosing a flight.\nRestore once within the next 15 minutes when ready?\n"));
        if(MessageBox.Show(this,msg,now?Ui.Pick("恢复经营进度", "Restore progress"):Ui.Pick("预约读档", "Schedule restore"),MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
        var request=new LoadRequest(slot.Path,c);
        if(now)ApplySave(s,request);
        else{
            pending=request;
            previous=null;
            Tell(Ui.Pick("已预约。进入机场后等待约 3 秒，确认天数和现金后再邀请好友。", "Queued. Wait 3 seconds at the airport and check progress before inviting friends."));
        }
    }
    void ApplySave(Scene s,LoadRequest request){
        Career c=request.Verify();
        game.Restore(s,c);last=c.Data;
        NotifyProgress(s,true);
        Tell(Ui.Pick("已读取并核对第 ", "Verified day ")+c.Day+Ui.Pick(" 天，现金 ", " with cash ")+c.Money.ToString("N0")+Ui.Pick("。现在可以邀请好友。", ". You can invite friends now."));
    }
    void Join(){
        int capacity;
        string uri=game.Invite(out capacity);
        if(capacity>0 && game.Snapshot().Players>=capacity)throw new InvalidOperationException(Ui.Pick("当前房间已满，请等有空位后再邀请。", "Lobby full. Wait for a free seat."));
        Clipboard.SetText(uri);
        Tell(Ui.Pick("已复制当前 Steam 房间链接，含房主 Steam ID。请私发给好友，用 Win+R 打开。", "Link copied with the host Steam ID. Share privately. Open with Win+R."));
    }
    bool CanUseShortcuts(){
        try {return game.ChatReady(previous,false);}
        catch(InvalidOperationException){return false;}
    }
    void HandleChat(){
        if(notice==null)return;
        try{
            if(!preferences.Chat || !notice.WaitForChat(game))notice=null;
        }catch(InvalidOperationException){notice=null;}
    }
    void NotifyProgress(Scene scene,bool imported,bool automatic=false){
        floating.Status(imported ? Ui.Pick("已导入","Imported") : Ui.Pick("已存档","Saved"));
        if(!preferences.Chat || (automatic && DateTime.UtcNow-lastAnnouncement<TimeSpan.FromSeconds(5)))return;
        if(notice!=null && !imported)return;
        notice=new ChatNotice(scene,imported);
        lastAnnouncement=DateTime.UtcNow;
    }
    void UpdateOptions(object sender,EventArgs args){
        if(syncing)return;
        var next=preferences.Copy();
        next.Language=language.SelectedIndex==1?"en":"zh";
        next.Floating=pin.Checked;
        next.Chat=chat.Checked;
        Run(delegate{
            try{next.Save();}
            catch{updateLabels();throw;}
            preferences=next;
            Ui.English=preferences.Language=="en";
            if(!preferences.Chat)notice=null;
            updateLabels();
            if(sender==pin || sender==language)floating.Configure(preferences.Floating);
            if(sender==language){
                RefreshList(Current==null?null:Current.Path);
                retry=DateTime.MinValue;
            }
            Tell(Ui.Pick("已保存。点击下方快捷键框，按下新组合即可改键。","Saved. Click a shortcut field and press the new keys to rebind."));
        });
    }
    void CaptureShortcut(object sender,KeyEventArgs e){
        if(e.KeyCode==Keys.Tab || e.KeyCode==Keys.Escape)return;
        e.SuppressKeyPress=true;
        if(!Preferences.Valid(e.KeyData))return;
        var key=e.KeyData;
        Run(delegate{
            SetKeys(false);
            var next=preferences.Copy();
            if(sender==saveKey)next.SaveKey=key;
            else next.InviteKey=key;
            if(next.SaveKey==next.InviteKey)
                throw new InvalidOperationException(Ui.Pick("两个快捷键不能相同。","Choose two different shortcuts."));
            var bindings=new Bindings(Bindings.FilePath);
            string actions=bindings.Conflict(key);
            if(bindings.Blocked(key))
                throw new InvalidOperationException(actions==null?Ui.Pick("未读到游戏键位，请使用组合键。","Game controls unavailable. Use modifiers."):
                    Ui.Pick("与游戏操作冲突，请换键或加入组合键。","Game conflict. Use another key or add a modifier. ")+actions);
            if(!Shortcuts.Register(Handle,10,key))
                throw new InvalidOperationException(Ui.Pick("快捷键已被系统或其他程序占用。","Shortcut is in use by another app."));
            Shortcuts.UnregisterHotKey(Handle,10);
            next.Save();
            preferences=next;
            updateLabels();
            Tell(actions==null?Ui.Pick("快捷键已保存。","Shortcut saved."):
                Ui.Pick("已保存组合键。主键也用于游戏操作 ","Saved. Base key also used by ")+actions,actions!=null);
        });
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
            else {
                Ui.English=new Preferences(Dir).Language=="en";
                MessageBox.Show(Ui.Pick("飞行日志已在运行，请从任务栏打开。", "FlightLog is running. Open it from the taskbar."));
            }
        }
    }
}
}
