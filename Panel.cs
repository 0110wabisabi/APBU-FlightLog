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
    readonly CheckBox auto=new Toggle();
    readonly CheckBox chat=new Toggle(), pin=new Toggle();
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
    static Color navy=Palette.Ink,teal=Palette.Blue,muted=Palette.Gray;
    [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr h,out int pid);
    [DllImport("user32.dll")]static extern bool SetProcessDPIAware();

    T Place<T>(T ctrl,int x,int y,int w,int h) where T:Control{
        ctrl.SetBounds(x,y,w,h); Controls.Add(ctrl);return ctrl;
    }
    Label Caption(string text,int x,int y,int w,int h,float size,Color color,bool bold=false,bool paper=true){
        var label=new Label{Text=text,ForeColor=color,BackColor=paper?Color.White:BackColor,
            TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true,UseMnemonic=false,
            Font=new Font("Microsoft YaHei UI",size,bold?FontStyle.Bold:FontStyle.Regular)};
        return Place(label,x,y,w,h);
    }
    Button Btn(int x,int y,int w,int h,bool primary,Action handler,bool paper=true){
        var button=Place(new SoftButton{Primary=primary,BackColor=paper?Color.White:BackColor},x,y,w,h);
        button.Click+=delegate{Run(handler);};
        return button;
    }
    void Field(TextBox box,int x,int y,int w,int h){
        box.BorderStyle=BorderStyle.None;
        box.BackColor=Palette.Mist;
        box.ForeColor=navy;
        Place(box,x,y,w,h);
    }
    class Slot{
        public string Path;
        public Career C;
        public Journal Info;
        public DateTime Time;
        public bool Partial{get{return Path.EndsWith("-partial.tjs");}}
        public string Kind{get{return Partial?Ui.Pick("途中","Partial"):Path.EndsWith("-auto.tjs")?Ui.Pick("自动","Auto"):Ui.Pick("手动","Manual");}}
        public string Day{get{return String.Format(Ui.Pick("第 {0} 天","Day {0}"),C.Day);}}
        public override string ToString(){return Day+"  "+Time.ToString("MM-dd HH:mm:ss")+"  "+Kind;}
    }
    Slot Current {get{return list.SelectedItem as Slot;}}
    readonly TextBox friends=new TextBox(),memo=new TextBox();
    readonly Timer writeTimer=new Timer{Interval=550};
    readonly Font rowFont=new Font("Microsoft YaHei UI",10,FontStyle.Bold);
    readonly Font smallFont=new Font("Microsoft YaHei UI",9);
    Label dayLabel,selectedTime,figures,editStatus,slotHint;
    Slot editing;
    bool loading,dirty,refreshing;
    float scale=1;
    int Px(int value){return (int)Math.Round(scale*value);}
    protected override void OnPaint(PaintEventArgs e){
        base.OnPaint(e);
        var g=e.Graphics;
        g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.TranslateTransform(AutoScrollPosition.X,AutoScrollPosition.Y);
        g.ScaleTransform(scale,scale);
        Palette.Round(g,new Rectangle(22,76,868,117),18,Color.White);
        Palette.Round(g,new Rectangle(22,209,342,354),18,Color.White);
        Palette.Round(g,new Rectangle(380,209,510,354),18,Color.White);
        Palette.Round(g,new Rectangle(22,579,868,54),16,Color.White);
        foreach(var rect in new[]{new Rectangle(402,349,466,34),new Rectangle(402,418,466,72),
            new Rectangle(144,590,220,32),new Rectangle(626,590,242,32)})
            Palette.Round(g,rect,9,Palette.Mist);
        using(var pen=new Pen(Color.FromArgb(232,234,239))){
            g.DrawLine(pen,44,143,866,143);
            g.DrawLine(pen,401,313,868,313);
        }
    }
    void DrawSave(object sender,DrawItemEventArgs e){
        if(e.Index<0 || e.Index>=list.Items.Count)return;
        var s=(Slot)list.Items[e.Index];
        var g=e.Graphics;
        g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        bool selected=(e.State&DrawItemState.Selected)!=0;
        var r=e.Bounds;
        g.FillRectangle(Brushes.White,r);
        r.Inflate(-Px(2),-Px(2));
        if(selected)Palette.Round(g,r,Px(11),Palette.Selection);
        int x=r.X+Px(12),y=r.Top+Px(6),w=r.Width-Px(24);
        Palette.Text(g,s.Day,rowFont,new Rectangle(x,y,Px(95),Px(22)),selected?teal:navy);
        Palette.Text(g,s.Time.ToString("MM/dd  HH:mm:ss"),smallFont,new Rectangle(x+w-Px(112),y,Px(112),Px(22)),muted);
        string summary=s.Info.Memo.Trim().Replace("\r","").Replace("\n"," ");
        if(summary.Length==0)summary=s.Info.Friends;
        if(summary.Length==0)summary=Ui.Pick("现金 ","Cash ")+s.C.Money.ToString("N0");
        Palette.Text(g,s.Kind+"  ·  "+summary,smallFont,new Rectangle(x,y+Px(23),w,Px(21)),muted);
    }
    Panel(){
        preferences=new Preferences(Dir);
        Ui.English=preferences.Language=="en";
        SuspendLayout();
        DoubleBuffered=true;
        Font=new Font("Microsoft YaHei UI",9.5f);
        AutoScaleMode=AutoScaleMode.Dpi;
        AutoScaleDimensions=new SizeF(96,96);
        FormBorderStyle=FormBorderStyle.FixedSingle; MaximizeBox=false;
        ClientSize=new Size(912,676); BackColor=Color.FromArgb(245,246,249);
        StartPosition=FormStartPosition.CenterScreen;
        Place(new FlightMark(),24,16,43,43);
        var title=Caption("",78,9,340,33,15,navy,true,false);
        status=Caption("",79,41,400,22,9,muted,false,false);
        join=Btn(482,21,144,35,false,Join,false);
        language.DropDownStyle=ComboBoxStyle.DropDownList;
        language.Items.AddRange(new object[]{"简体中文","English"});
        language.FlatStyle=FlatStyle.Flat;
        language.ForeColor=navy;
        Place(language,772,25,117,28);
        launch=Btn(637,21,122,35,true,delegate{
            if(game!=null && !game.Ended){Tell(Ui.Pick("游戏已启动，请切换到游戏。","Switch to the running game."));return;}
            Process.Start(new ProcessStartInfo("steam://rungameid/5734740"){UseShellExecute=true});
            Tell(Ui.Pick("已请求 Steam 启动游戏。请选择单人或独自开房，再进入机场。","Steam launch requested. Start alone and enter the airport."));
        },false);
        score=Caption("",42,85,672,28,12,navy,true);
        guide=Caption("",42,113,682,22,9,muted);
        record=Btn(732,91,136,38,true,SaveNow);
        auto.Checked=true;
        Place(auto,46,151,217,33);
        Place(pin,284,151,202,33);
        Place(chat,510,151,358,33);
        foreach(var box in new[]{auto,pin,chat})box.BackColor=Color.White;
        var local=Caption("",39,223,123,31,11,navy,true);
        var refresh=Btn(168,222,70,30,false,delegate{RefreshList(Current==null?null:Current.Path);});
        var folder=Btn(245,222,104,30,false,delegate{Process.Start(Saves);});
        list.BackColor=Color.White;
        list.BorderStyle=BorderStyle.None;
        list.IntegralHeight=false;
        list.DrawMode=DrawMode.OwnerDrawFixed;
        list.DrawItem+=DrawSave;
        Place(list,32,262,322,289);
        list.SelectedIndexChanged+=delegate{if(!refreshing)ShowSlot();};
        list.DoubleClick+=delegate{if(Current!=null && pending==null)Run(Restore);};
        dayLabel=Caption("",400,220,175,38,16,navy,true);
        selectedTime=Caption("",576,228,293,25,9,muted);
        selectedTime.TextAlign=ContentAlignment.MiddleRight;
        figures=Caption("",401,260,468,25,10,navy);
        detail=Caption("",401,284,468,24,9,muted);
        var crewTitle=Caption("",401,319,140,27,10,navy,true);
        var crewHint=Caption("",547,320,320,25,9,muted);
        crewHint.TextAlign=ContentAlignment.MiddleRight;
        Field(friends,413,357,444,22);
        friends.MaxLength=8192;
        friends.AccessibleName="共玩好友 / Played with";
        var memoTitle=Caption("",401,387,140,27,10,navy,true);
        editStatus=Caption("",547,388,320,25,9,muted);
        editStatus.TextAlign=ContentAlignment.MiddleRight;
        memo.Multiline=true;
        memo.AcceptsReturn=true;
        memo.ScrollBars=ScrollBars.Vertical;
        memo.MaxLength=4000;
        memo.AccessibleName="存档备注 / Notes";
        Field(memo,413,425,444,58);
        friends.TextChanged+=EditChanged;
        memo.TextChanged+=EditChanged;
        writeTimer.Tick+=delegate{FlushEdits();};
        slotHint=Caption("",401,500,296,48,9,muted);
        recover=Btn(705,507,163,38,true,Restore);
        var saveLabel=Caption("",42,592,101,28,9,muted);
        var linkLabel=Caption("",488,592,137,28,9,muted);
        Field(saveKey,156,597,196,21);
        Field(linkKey,638,597,218,21);
        foreach(var box in new[]{saveKey,linkKey}){
            box.ReadOnly=true;
            box.KeyDown+=CaptureShortcut;
        }
        note=Caption(Ui.Pick("快捷键在游戏前台生效。","Shortcuts work while the game has focus."),25,636,864,33,9,muted,false,false);
        floating=new FloatingLog(this);
        updateLabels=delegate {
            Text=Ui.Pick("飞行日志","FlightLog")+"  1.3.0   /   ALL PASSENGERS BUCKLE UP Demo";
            title.Text=Ui.Pick("飞行日志","FlightLog");
            crewTitle.Text=Ui.Pick("共玩好友","Played with");
            crewHint.Text=Ui.Pick("联机存档时自动记录，可手动修改","Captured in multiplayer · Editable");
            memoTitle.Text=Ui.Pick("存档备注","Notes");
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
            scale=ClientSize.Width/912f;
            // Native controls can scale their heights twice when inherited fonts change.
            list.ItemHeight=Px(57);
            list.Height=5*list.ItemHeight;
            memo.Height=Px(58);
            var area=Screen.FromControl(this).WorkingArea;
            if(Height>area.Height || Width>area.Width){
                AutoScrollMinSize=ClientSize;
                AutoScroll=true;
                Size=new Size(Math.Min(area.Width,Width+SystemInformation.VerticalScrollBarWidth),Math.Min(area.Height,Height));
                CenterToScreen();
            }
            Invalidate();
            floating.DisplayOn(Screen.FromControl(this));
            floating.Configure(preferences.Floating);
            Run(delegate{RefreshList(null);});
            timer.Start();
            focusTimer.Start();
        };
        FormClosing+=delegate(object sender,FormClosingEventArgs args){
            if(!FlushEdits())args.Cancel=MessageBox.Show(this,
                Ui.Pick("好友或备注未能保存。要放弃本次编辑并退出吗？","Could not save your notes. Discard these edits and quit?"),
                Text,MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes;
        };
        FormClosed+=delegate{
            writeTimer.Dispose();rowFont.Dispose();smallFont.Dispose();
            timer.Dispose();
            focusTimer.Dispose();
            SetKeys(false);
            floating.Dispose();
            if(game!=null)game.Dispose();
        };
    }
    void EditChanged(object sender,EventArgs e){
        if(loading || editing==null)return;
        dirty=true;
        writeTimer.Stop();
        writeTimer.Start();
        editStatus.Text=Ui.Pick("正在保存…","Saving…");
    }
    bool FlushEdits(){
        writeTimer.Stop();
        if(!dirty || editing==null)return true;
        var info=new Journal{Friends=friends.Text,Memo=memo.Text};
        try {
            info.Write(editing.Path);
            editing.Info=info;
            dirty=false;
            editStatus.ForeColor=muted;
            editStatus.Text=Ui.Pick("已保存","Saved");
            list.Invalidate();
            return true;
        }catch(Exception ex){
            editStatus.ForeColor=Color.Firebrick;
            editStatus.Text=Ui.Pick("保存失败，请检查文件权限","Save failed. Check file permissions.");
            Tell(ex.Message,true);
            return false;
        }
    }
    void ShowSlot(){
        if(!FlushEdits()){
            refreshing=true;
            list.SelectedItem=editing;
            refreshing=false;
            return;
        }
        var s=Current;
        editing=s;
        loading=true;
        bool readOnly=s==null || s.Info.Damaged;
        friends.ReadOnly=memo.ReadOnly=readOnly;
        string names=s==null?"":s.Info.Friends;
        string notes=s==null?"":s.Info.Memo;
        if(friends.Text!=names)friends.Text=names;
        if(memo.Text!=notes)memo.Text=notes;
        loading=false;
        dayLabel.Text=s==null?Ui.Pick("暂无存档","No saves"):s.Day;
        selectedTime.Text=s==null?"":s.Kind+"    "+s.Time.ToString("yyyy/MM/dd  HH:mm:ss");
        figures.Text=s==null?"":String.Format(Ui.Pick("现金 {0:N0}      配额 {1:N0} / {2:N0}      剩余 {3} 班",
            "Cash {0:N0}    Quota {1:N0} / {2:N0}    Flights left {3}"),s.C.Money,s.C.Earned,s.C.Quota,s.C.Left);
        slotHint.Text=s==null?Ui.Pick("保存进度后即可添加备注。","Save progress to start a note."):
            s.Partial?Ui.Pick("途中存档从机场恢复，当班需重飞。","Partial save. Replay this flight from the airport."):
            Ui.Pick("机场存档 · 读档后再邀请好友","Airport save · Invite friends after loading");
        detail.Text=s==null?"":s.C.Detail;
        editStatus.ForeColor=readOnly?Color.Firebrick:muted;
        editStatus.Text=s==null?"":readOnly?Ui.Pick("备注文件读取失败","Could not read notes"):
            Ui.Pick("编辑后自动保存","Edits save automatically");
        UpdateRequest();
    }
    void SaveProgress(Scene scene,bool automatic){
        bool incomplete=false;
        string file=scene.Progress.Save(Saves,automatic,!scene.AtDesk);
        try {
            string names=game.Crew(scene);
            if(names.Length>0)new Journal{Friends=names}.Write(file);
            incomplete=scene.Online && scene.Players>1 && names.Length==0;
        }catch(Exception){incomplete=true;}
        if(scene.AtDesk)last=scene.Progress.Data;
        NotifyProgress(scene,false,automatic);
        RefreshList((memo.Focused || friends.Focused) && Current!=null ? Current.Path : file);
        if(incomplete)Tell(Ui.Pick("进度已保存，未能记录队友，请手动补填。","Progress saved. Please enter crew names manually."),true);
        else if(automatic)Tell(Ui.Pick("已自动保存第 ", "Autosaved day ")+scene.Progress.Day+Ui.Pick(" 天的机场进度。", " at the airport."));
        else Tell(scene.AtDesk?Ui.Pick("已保存机场进度。", "Airport progress saved."):Ui.Pick("已保存经营数值。读档会回到机场，当前航班须重飞。", "Progress saved. Replay this flight from the airport when you load."));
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
        if(!FlushEdits())return;
        Directory.CreateDirectory(Saves);
        refreshing=true;
        int invalid=0;list.BeginUpdate();
        try{
            list.Items.Clear();
            foreach(string path in Directory.GetFiles(Saves,"*.tjs").OrderByDescending(x=>x)){
                try{
                    var s=new Slot{Path=path,C=Career.Read(path),Time=File.GetLastWriteTime(path),Info=Journal.Read(path)};
                    list.Items.Add(s);
                    if(path==focus)list.SelectedItem=s;
                }catch(IOException){invalid++;}catch(InvalidDataException){invalid++;}
            }
            if(Current==null && list.Items.Count>0)list.SelectedIndex=0;
            ShowSlot();
        }finally{refreshing=false;list.EndUpdate();}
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
                    SaveProgress(s,true);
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
        SaveProgress(s,false);
    }
    void Restore(){
        if(pending!=null){ClearRequest();Tell(Ui.Pick("已取消预约，没有写入游戏。", "Scheduled restore cancelled."));return;}
        if(!FlushEdits())return;
        Slot slot=Current;
        if(slot==null)return;
        Scene s=null;
        if(game!=null && !game.Ended){
            try{s=game.Snapshot();}catch(InvalidOperationException){}
        }
        bool now=s!=null && s.CanLoad;
        var c=Career.Read(slot.Path);
        string msg=(slot.Info.Friends.Length==0?"":Ui.Pick("共玩好友 ","Played with ")+
            slot.Info.Friends.Substring(0,Math.Min(100,slot.Info.Friends.Length))+"\n")+c.Caption+"\n"+c.Detail+"\n\n"+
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
