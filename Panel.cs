using System;
using System.IO;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Runtime.InteropServices;

[assembly: System.Reflection.AssemblyVersion("1.2.5.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.2.5.0")]
[assembly: System.Reflection.AssemblyInformationalVersion("1.2.5")]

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
    readonly ToolTip paths=new ToolTip();
    Task<string> installSearch;
    string installDir;
    bool waitingForGame;
    DateTime nextSearch;
    FloatingLog floating;
    Preferences preferences;
    bool busy,keys;
    Career last;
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
    static readonly string Trash=Path.Combine(Saves,"Trash");
    readonly System.Collections.Generic.List<SaveSlot> slots=new System.Collections.Generic.List<SaveSlot>();
    readonly TextBox search=new TextBox(),saveTitle=new TextBox();
    Button duplicate,remove,trashButton;
    Label local;
    bool inTrash,changingSearch;
    SaveSlot Current {get{return list.SelectedItem as SaveSlot;}}
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern IntPtr SendMessage(IntPtr hwnd,int msg,IntPtr wparam,string value);
    void SetHints(){
        SendMessage(search.Handle,0x1501,(IntPtr)1,Ui.Pick("搜索名称、好友、备注、日期","Name, crew, notes, date"));
        SendMessage(saveTitle.Handle,0x1501,(IntPtr)1,Current==null?"":inTrash?Ui.Pick("未命名","Untitled"):Ui.Pick("输入存档名称","Enter a save name"));
    }
    protected override bool ProcessCmdKey(ref Message message,Keys key){
        if(key==(Keys.Control|Keys.F) && !saveKey.Focused && !linkKey.Focused){search.Focus();search.SelectAll();return true;}
        if(key==Keys.Escape && search.Focused){search.Clear();return true;}
        if(key==Keys.Delete && list.Focused && !inTrash){Run(ManageTrash);return true;}
        return base.ProcessCmdKey(ref message,key);
    }
    readonly TextBox friends=new TextBox(),memo=new TextBox();
    readonly Timer writeTimer=new Timer{Interval=550};
    readonly Font rowFont=new Font("Microsoft YaHei UI",10,FontStyle.Bold);
    readonly Font smallFont=new Font("Microsoft YaHei UI",9);
    Label dayLabel,selectedTime,figures,editStatus,slotHint,crewHint;
    SaveSlot editing;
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
        foreach(var rect in new[]{new Rectangle(39,263,208,34),new Rectangle(519,222,349,34),
            new Rectangle(402,349,466,34),new Rectangle(402,418,466,72),
            new Rectangle(144,590,220,32),new Rectangle(626,590,242,32)})
            Palette.Round(g,rect,9,Palette.Mist);
        using(var pen=new Pen(Color.FromArgb(232,234,239))){
            g.DrawLine(pen,44,143,866,143);
            g.DrawLine(pen,401,313,868,313);
        }
    }
    void DrawSave(object sender,DrawItemEventArgs e){
        if(e.Index<0 || e.Index>=list.Items.Count)return;
        var s=(SaveSlot)list.Items[e.Index];
        var g=e.Graphics;
        g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        bool selected=(e.State&DrawItemState.Selected)!=0;
        var r=e.Bounds;
        g.FillRectangle(Brushes.White,r);
        r.Inflate(-Px(2),-Px(2));
        if(selected)Palette.Round(g,r,Px(11),Palette.Selection);
        int x=r.X+Px(12),y=r.Top+Px(6),w=r.Width-Px(24);
        Palette.Text(g,s.Title,rowFont,new Rectangle(x,y,w-Px(116),Px(22)),selected?teal:navy);
        Palette.Text(g,s.Time.ToString("MM/dd  HH:mm:ss"),smallFont,new Rectangle(x+w-Px(112),y,Px(112),Px(22)),muted);
        string summary=s.Info.Memo.Trim().Replace("\r","").Replace("\n"," ");
        if(summary.Length==0)summary=s.Info.Friends;
        if(summary.Length==0)summary=Ui.Pick("现金 ","Cash ")+s.C.Money.ToString("N0");
        Palette.Text(g,(s.Title==s.Day?"":s.Day+"  ·  ")+s.Kind+"  ·  "+summary,smallFont,new Rectangle(x,y+Px(23),w,Px(21)),muted);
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
        Icon=new Icon(typeof(Panel),"FlightLog.ico");
        var mark=Place(new PictureBox{SizeMode=PictureBoxSizeMode.Zoom},24,16,43,43);
        using(var logo=new Icon(Icon,48,48))mark.Image=logo.ToBitmap();
        var windowIcon=Icon;
        var markImage=mark.Image;
        Disposed+=delegate{markImage.Dispose();windowIcon.Dispose();};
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
            Process.Start(new ProcessStartInfo("steam://rungameid/"+SteamInstall.AppId){UseShellExecute=true});
            retry=DateTime.MinValue;
            Tell(Ui.Pick("已请求 Steam 启动游戏。联机请创建好友房，可先组队再到机场手动读档。","Steam launch requested. Host a friends lobby, gather the crew and load manually at the airport."));
        },false);
        score=Caption("",42,85,672,28,12,navy,true);
        guide=Caption("",42,113,682,22,9,muted);
        record=Btn(732,91,136,38,true,SaveNow);
        auto.Checked=true;
        Place(auto,46,151,217,33);
        Place(pin,284,151,202,33);
        Place(chat,510,151,358,33);
        foreach(var box in new[]{auto,pin,chat})box.BackColor=Color.White;
        local=Caption("",39,223,127,31,11,navy,true);
        var refresh=Btn(168,222,70,30,false,delegate{
            if(game==null)nextSearch=retry=DateTime.MinValue;
            RefreshList(Current==null?null:Current.Path);
        });
        var folder=Btn(245,222,104,30,false,delegate{Process.Start(inTrash?Trash:Saves);});
        Field(search,50,271,186,22);
        search.AccessibleName="搜索存档 / Search saves";
        search.MaxLength=120;
        search.TextChanged+=delegate{
            if(!changingSearch)FilterList(Current==null?null:Current.Path);
        };
        trashButton=Btn(254,263,95,34,false,delegate{RefreshList(null,true,!inTrash);});
        list.BackColor=Color.White;
        list.BorderStyle=BorderStyle.None;
        list.IntegralHeight=false;
        list.DrawMode=DrawMode.OwnerDrawFixed;
        list.DrawItem+=DrawSave;
        Place(list,32,306,322,240);
        list.SelectedIndexChanged+=delegate{if(!refreshing)ShowSlot();};
        list.DoubleClick+=delegate{if(!inTrash && Current!=null && pending==null)Run(Restore);};
        dayLabel=Caption("",400,220,118,38,13,navy,true);
        Field(saveTitle,530,230,327,22);
        saveTitle.AccessibleName="存档名称 / Save name";
        saveTitle.MaxLength=80;
        saveTitle.TextChanged+=EditChanged;
        saveTitle.KeyDown+=delegate(object source,KeyEventArgs e){
            if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;FlushEdits();}
        };
        selectedTime=Caption("",640,284,229,24,9,muted);
        selectedTime.TextAlign=ContentAlignment.MiddleRight;
        figures=Caption("",401,260,468,25,10,navy);
        detail=Caption("",401,284,238,24,9,muted);
        var crewTitle=Caption("",401,319,140,27,10,navy,true);
        crewHint=Caption("",547,320,320,25,9,muted);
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
        slotHint=Caption("",401,490,468,22,8.5f,muted);
        duplicate=Btn(402,513,119,36,false,Duplicate);
        remove=Btn(530,513,112,36,false,ManageTrash);
        recover=Btn(705,513,163,36,true,Restore);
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
            Text=Ui.Pick("飞行日志","FlightLog")+"  1.2.5   /   ALL PASSENGERS BUCKLE UP Demo";
            title.Text=Ui.Pick("飞行日志","FlightLog");
            crewTitle.Text=Ui.Pick("共玩好友","Played with");
            crewHint.Text=CrewHint();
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
            duplicate.Text=Ui.Pick("创建副本","Duplicate");
            refresh.Text=Ui.Pick("刷新", "Refresh");
            folder.Text=Ui.Pick("打开文件夹", "Open folder");
        };
        updateLabels();
        language.SelectedIndexChanged+=UpdateOptions;
        pin.CheckedChanged+=UpdateOptions;
        chat.CheckedChanged+=UpdateOptions;
        record.Enabled=recover.Enabled=join.Enabled=duplicate.Enabled=remove.Enabled=false;
        ResumeLayout(true);
        timer.Tick+=delegate{Poll();};
        focusTimer.Tick+=delegate{
            HandleChat();
            SetKeys(!busy && previous!=null && InGame() && CanUseShortcuts());
        };
        Shown+=delegate{
            scale=ClientSize.Width/912f;
            // Native controls can scale their heights twice when inherited fonts change.
            list.ItemHeight=Px(60);
            list.Height=4*list.ItemHeight;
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
                Ui.Pick("存档信息未能保存。要放弃本次编辑并退出吗？","Could not save your notes. Discard these edits and quit?"),
                Text,MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes;
        };
        FormClosed+=delegate{
            paths.Dispose();
            writeTimer.Dispose();rowFont.Dispose();smallFont.Dispose();
            timer.Dispose();
            focusTimer.Dispose();
            SetKeys(false);
            floating.Dispose();
            if(game!=null)game.Dispose();
        };
    }
    void EditChanged(object sender,EventArgs e){
        if(loading || editing==null || inTrash || editing.Info.Damaged)return;
        dirty=true;
        writeTimer.Stop();
        writeTimer.Start();
        editStatus.Text=Ui.Pick("正在保存…","Saving…");
    }
    bool FlushEdits(){
        writeTimer.Stop();
        if(!dirty || editing==null)return true;
        var info=new Journal{Title=saveTitle.Text,Friends=friends.Text,Memo=memo.Text};
        try {
            editing.Verify();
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
    string CrewHint(){
        return inTrash?"":Ui.Pick("联机存档时自动记录，可手动修改","Captured in multiplayer · Editable");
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
        bool readOnly=s==null || inTrash || s.Info.Damaged;
        trashButton.Text=inTrash?Ui.Pick("返回存档","Back"):Ui.Pick("回收站","Trash");
        crewHint.Text=CrewHint();
        duplicate.Enabled=!readOnly;
        remove.Text=inTrash?Ui.Pick("还原存档","Restore"):Ui.Pick("删除","Delete");
        ((SoftButton)remove).Danger=!inTrash;
        remove.Enabled=s!=null;
        duplicate.Visible=!inTrash;
        saveTitle.ReadOnly=friends.ReadOnly=memo.ReadOnly=readOnly;
        string name=s==null?"":s.Info.Title;
        if(saveTitle.Text!=name)saveTitle.Text=name;
        SetHints();
        string names=s==null?"":s.Info.Friends;
        string notes=s==null?"":s.Info.Memo;
        if(friends.Text!=names)friends.Text=names;
        if(memo.Text!=notes)memo.Text=notes;
        loading=false;
        dayLabel.Text=s!=null?s.Day:search.Text.Trim().Length!=0?Ui.Pick("无匹配","No match"):
            inTrash?Ui.Pick("暂无记录","Empty"):Ui.Pick("暂无存档","No saves");
        selectedTime.Text=s==null?"":s.Kind+"    "+s.Time.ToString("yyyy/MM/dd  HH:mm:ss");
        figures.Text=s==null?"":String.Format(Ui.Pick("现金 {0:N0}      配额 {1:N0} / {2:N0}      剩余 {3} 班",
            "Cash {0:N0}    Quota {1:N0} / {2:N0}    Flights left {3}"),s.C.Money,s.C.Earned,s.C.Quota,s.C.Left);
        slotHint.Text=s==null?(search.Text.Trim().Length>0?Ui.Pick("清空搜索框可查看全部记录。","Clear the search to see all saves."):
            inTrash?Ui.Pick("回收站为空。","Trash is empty."):Ui.Pick("在游戏中保存进度即可新增存档。","Save progress in the game to create a save.")):
            inTrash?Ui.Pick("还原后可继续编辑和读取。","Restore this save to edit or load it."):
            s.C.AirportText+(s.Partial?Ui.Pick(" · 当班重飞"," · Replay flight"):"");
        detail.Text=s==null?"":s.C.Detail;
        editStatus.ForeColor=s!=null && s.Info.Damaged?Color.Firebrick:muted;
        editStatus.Text=s==null?"":s.Info.Damaged?Ui.Pick("备注文件读取失败","Could not read notes"):
            inTrash?Ui.Pick("只读","Read only"):Ui.Pick("编辑后自动保存","Edits save automatically");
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
        if(scene.AtDesk)last=scene.Progress;
        NotifyProgress(scene,false,automatic);
        bool keep=automatic && (inTrash || search.Text.Length>0 || memo.Focused || friends.Focused || saveTitle.Focused);
        if(!keep)RefreshList(file,true,false);
        else if(!inTrash)RefreshList(Current==null?null:Current.Path);
        if(scene.Progress.Manifest==null)Tell(Ui.Pick("已保存经营进度，未捕获机场清单，读档时货物可能不同。","Progress saved without an airport manifest. Cargo may differ."),true);
        else if(incomplete)Tell(Ui.Pick("进度已保存，未能记录队友，请手动补填。","Progress saved. Please enter crew names manually."),true);
        else if(automatic)Tell(Ui.Pick("已自动保存第 ", "Autosaved day ")+scene.Progress.Day+Ui.Pick(" 天的机场进度。", " at the airport."));
        else Tell(scene.AtDesk?Ui.Pick("已保存机场进度。", "Airport progress saved."):Ui.Pick("已保存经营数值。读档会回到机场，当前航班须重飞。", "Progress saved. Replay this flight from the airport when you load."));
    }
    void UpdateRequest(){
        recover.Visible=!inTrash || pending!=null;
        recover.Enabled=pending!=null || (!inTrash && Current!=null);
        recover.Text=pending==null?Ui.Pick("读取选中存档", "Load selected"):Ui.Pick("取消预约读档", "Cancel restore");
        if(pending!=null){
            guide.Text=previous!=null && previous.Players>1?
                Ui.Pick("多人在场，预约不会执行。请取消预约，再在新局机场手动读档。","Crew present. Cancel the queue and load manually at the new airport."):
                String.Format(Ui.Pick("已预约第 {0} 天，等待独自进入新局机场。剩余 {1} 分钟，可随时取消。", "Day {0} queued. Enter the new airport alone within {1} min."),
                pending.Progress.Day,Math.Max(1,(int)Math.Ceiling((pending.Expires-DateTime.UtcNow).TotalMinutes)));
        }else if(waitingForGame && installDir!=null){
            guide.Text=Ui.Pick("游戏目录  ","Game folder  ")+installDir;
        }else if(previous==null){
            guide.Text=Ui.Pick("单人可预约读档。联机可先在大厅组队，进第 1 天机场后由房主手动读档。", "Queue a solo load or gather your crew and load manually at the day 1 airport.");
        }else if(!previous.AtDesk && !previous.Staging){
            guide.Text=previous.SaveHint;
        }else if(previous.Online && !previous.Progress.Fresh && previous.InviteProblem.Length>0){
            guide.Text=previous.InviteProblem;
        }else guide.Text=previous.AtDesk && !previous.Progress.Fresh?previous.SaveHint:previous.LoadHint;
    }
    void ClearRequest(){
        pending=null;
        UpdateRequest();
    }
    void FilterList(string focus){
        if(!FlushEdits())return;
        string[] terms=search.Text.Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
        refreshing=true;
        list.BeginUpdate();
        try{
            list.Items.Clear();
            foreach(var slot in slots){
                if(!slot.Matches(terms))continue;
                list.Items.Add(slot);
                if(slot.Path==focus)list.SelectedItem=slot;
            }
            if(Current==null && list.Items.Count>0)list.SelectedIndex=0;
            local.Text=(inTrash?Ui.Pick("回收站","Trash"):Ui.Pick("存档","Saves"))+"  "+
                list.Items.Count+(terms.Length==0?"":" / "+slots.Count);
            ShowSlot();
        }finally{refreshing=false;list.EndUpdate();}
    }
    void RefreshList(string focus,bool clearSearch=false,bool? trash=null){
        if(!FlushEdits())return;
        bool next=trash??inTrash;
        string folder=next?Trash:Saves;
        Directory.CreateDirectory(folder);
        string[] paths=Directory.GetFiles(folder,"*.tjs");
        int invalid=0;
        var found=new System.Collections.Generic.List<SaveSlot>();
        foreach(string path in paths.OrderByDescending(x=>x)){
            try{found.Add(new SaveSlot(path));}
            catch(IOException){invalid++;}
            catch(InvalidDataException){invalid++;}
            catch(UnauthorizedAccessException){invalid++;}
        }
        slots.Clear();
        slots.AddRange(found);
        inTrash=next;
        if(clearSearch){
            changingSearch=true;
            try{search.Clear();}finally{changingSearch=false;}
        }
        FilterList(focus);
        if(invalid>0)Tell(Ui.Pick("跳过 ", "Skipped ")+invalid+Ui.Pick(" 份损坏、不可读或不兼容的存档。", " unreadable or incompatible saves."),true);
    }
    void Duplicate(){
        if(Current==null || inTrash || !FlushEdits())return;
        string path=Current.Duplicate();
        RefreshList(path,true);
        saveTitle.Focus();
        saveTitle.SelectAll();
        Tell(Ui.Pick("已创建独立副本，可以直接输入新名称。","Copy created. Type a name for this save."));
    }
    void ManageTrash(){
        var s=Current;
        if(s==null || !FlushEdits())return;
        if(inTrash){
            string restored=s.MoveTo(Saves);
            RefreshList(restored,true,false);
            Tell(Ui.Pick("已还原存档、好友和备注。","Save and notes restored."));
            return;
        }
        if(pending!=null && pending.Path==s.Path){
            Tell(Ui.Pick("这份存档已预约读取，请先取消预约。","Cancel the queued restore before deleting this save."),true);
            return;
        }
        string prompt=s.ToString()+"\n"+s.C.Caption+"\n\n"+
            Ui.Pick("将这份存档及其好友和备注移到回收站？可以随时还原。","Move this save and its notes to Trash? You can restore it later.");
        if(MessageBox.Show(this,prompt,Ui.Pick("删除存档","Delete save"),MessageBoxButtons.YesNo,
            MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
        s.MoveTo(Trash);
        RefreshList(null);
        Tell(Ui.Pick("已移到回收站，点击「回收站」可以还原。","Moved to Trash. Open Trash to restore it."));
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
    void ShowInstall(string directory){
        if(installDir==directory)return;
        installDir=directory;
        paths.SetToolTip(launch,directory);
        paths.SetToolTip(status,directory);
    }
    void CheckInstall(){
        // Disconnected libraries can be slow. Never block process detection on them.
        if(installSearch!=null && installSearch.IsCompleted){
            if(installSearch.IsFaulted)Debug.WriteLine(installSearch.Exception);
            ShowInstall(installSearch.Status==TaskStatus.RanToCompletion?installSearch.Result:null);
            installSearch=null;
        }
        if(installSearch==null && DateTime.UtcNow>=nextSearch){
            nextSearch=DateTime.UtcNow.AddMinutes(1);
            installSearch=Task.Run(()=>SteamInstall.Find());
        }
        status.Text=installDir!=null?Ui.Pick("已找到 Demo · 启动后自动连接","Demo found · Auto-connect on launch"):
            installSearch!=null?Ui.Pick("正在查找 Steam 游戏库…","Checking Steam libraries…"):
            Ui.Pick("等待游戏启动 · 启动后自动识别","Waiting for the game to start");
        score.Text=pending!=null?pending.Progress.Caption:Ui.Pick("点击「启动游戏」或从 Steam 启动，无需设置路径","Start the game here or via Steam. No setup needed.");
    }
    void Poll(){
        if(busy)return;
        try{
            if(pending!=null && DateTime.UtcNow>=pending.Expires){
                ClearRequest();Tell(Ui.Pick("预约已过期，请重新选择存档。", "Restore expired. Choose a save again."),true);
            }
            if(game!=null && game.Ended){
                game.Dispose();game=null;last=null;previous=null;notice=null;
                nextSearch=retry=DateTime.MinValue;
                if(pending!=null){ClearRequest();Tell(Ui.Pick("游戏已关闭，预约已取消。", "Game closed. Restore cancelled."));}
            }
            if(game==null){
                if(DateTime.UtcNow<retry)return;
                waitingForGame=false;
                retry=DateTime.UtcNow.AddSeconds(2);
                game=new Game();
                ShowInstall(game.InstallDirectory);
            }
            var s=game.Snapshot();
            DateTime modified=File.GetLastWriteTimeUtc(Bindings.FilePath);
            if(modified!=bindingsChanged){
                bindingsChanged=modified;
                SetKeys(false);
            }
            SetKeys(InGame() && previous!=null && CanUseShortcuts());
            string phase=s.Staging?Ui.Pick("机组大厅","Crew room"):(Ui.English?EnglishPhases:Phases)[s.Phase];
            string state=s.CanLoad?Ui.Pick(" · 可读档"," · Ready"):
                s.AtDesk?Ui.Pick(" · 机场存档点"," · At airport"):
                s.CanSave?Ui.Pick(" · 可保存"," · Can save"):Ui.Pick(" · 等待可存档阶段"," · Waiting to save");
            status.Text=(s.Online?Ui.Pick("房主 / ","Host / "):"")+phase+" / "+s.Seats+
                (s.Online && (!s.CrewReady || s.InviteProblem.Length>0)?"":state);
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
            bool changed=last==null || !s.Progress.Same(last);
            if(auto.Checked && s.AtDesk && !s.Progress.Fresh && s.Same(previous) && changed){
                try{
                    SaveProgress(s,true);
                }catch(Exception e){auto.Checked=false;Tell(Ui.Pick("自动存档暂停。", "Autosave paused. ")+e.Message,true);}
            }
            previous=s;
        }catch(GameNotRunningException){
            waitingForGame=true;
            SetKeys(false);previous=null;record.Enabled=join.Enabled=false;
        }catch(Exception e){
            SetKeys(false);previous=null;record.Enabled=join.Enabled=false;
            status.Text=e.Message;
            score.Text=pending!=null?pending.Progress.Caption:Ui.Pick("可在游戏中途打开工具，联机请由房主保存。", "Open during a flight. Only the host can save online.");
        }finally{
            if(waitingForGame)CheckInstall();
            launch.Enabled=game==null && waitingForGame;
            UpdateRequest();
            if(pending!=null && previous!=null && !previous.CanLoad)score.Text=previous.LoadHint;
        }
    }
    void SaveNow(){
        var s=game.Stable();
        if(!s.CanSave)throw new InvalidOperationException(s.SaveHint);
        SaveProgress(s,false);
    }
    static string RestorePrompt(Scene s,bool now){
        if(!now)return (s==null?Ui.Pick("请从 Steam 启动游戏。", "Start the demo via Steam."):s.LoadHint)+
            Ui.Pick("\n预约仅在独自进入新局第 1 天机场、未选航班时执行一次。\n多人请先在大厅组队，进入机场后手动读取。\n\n确认预约读档（15 分钟内有效）？", "\nAuto-load only when alone at a fresh airport before choosing a flight.\nWith friends, gather in the lobby and load manually at the airport.\n\nQueue for 15 minutes?");
        if(s.Players>1)return String.Format(Ui.Pick("当前共 {0} 人。读档会改变全队进度，请所有人暂停操作。\n工具仅核对房主端，队友可能不同步。确认现在读取？","This changes progress for all {0} players. Have everyone pause.\nOnly the host is verified. Clients may desync. Load now?"),s.Players);
        return (s.InviteProblem.Length>0?s.InviteProblem+"\n":"")+Ui.Pick("请勿在读档时切换房间或邀请好友。确认现在读取？", "Stay in this room without inviting friends. Load now?");
    }
    void Restore(){
        if(pending!=null){ClearRequest();Tell(Ui.Pick("已取消预约，没有写入游戏。", "Scheduled restore cancelled."));return;}
        if(!FlushEdits())return;
        if(inTrash)return;
        SaveSlot slot=Current;
        if(slot==null)return;
        Scene s=null;
        if(game!=null && !game.Ended){
            try{s=game.Snapshot();}catch(InvalidOperationException){}
        }
        bool now=s!=null && s.CanLoad;
        if(!now && s!=null && s.Players>1){
            Tell(s.LoadHint,true);
            return;
        }
        var c=Career.Read(slot.Path);
        string msg=(slot.Title==slot.Day?"":slot.Title+"\n")+(slot.Info.Friends.Length==0?"":Ui.Pick("共玩好友 ","Played with ")+
            slot.Info.Friends.Substring(0,Math.Min(100,slot.Info.Friends.Length))+"\n")+c.Caption+"\n"+c.Detail+"\n\n"+
            (slot.Partial?Ui.Pick("这是途中记录。当班将重飞，已入账的收益可能重复。\n", "Partial save. Replaying this flight may duplicate earnings.\n"):"")+
            c.AirportText+"\n"+Ui.Pick("读档将重建机场。请保持游戏运行，不要打开暂停菜单。\n\n", "Loading rebuilds the airport. Keep the game unpaused.\n\n")+
            RestorePrompt(s,now);
        if(MessageBox.Show(this,msg,now?Ui.Pick("恢复经营进度", "Restore progress"):Ui.Pick("预约读档", "Schedule restore"),MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
        var request=new LoadRequest(slot.Path,c);
        if(now)ApplySave(s,request);
        else{
            pending=request;
            previous=null;
            Tell(Ui.Pick("已预约。请独自进入新局机场等待约 3 秒。多人手动读档前请先取消预约。", "Queued. Wait alone at the new airport for 3 seconds. Cancel before loading with friends."));
        }
    }
    void ApplySave(Scene s,LoadRequest request){
        Career c=request.Verify();
        Tell(Ui.Pick("正在重建机场并核对乘客、货物，请保持游戏运行。","Rebuilding the airport and checking passengers and cargo. Keep the game unpaused."));
        note.Refresh();
        Scene after=game.Restore(s,c);
        last=after.Progress;
        NotifyProgress(after,true);
        string next=s.Players>1?Ui.Pick("请队友核对天数和现金。","Ask the crew to check day and cash."):
            !s.Online?Ui.Pick("当前为单人局，无法邀请好友。","Solo session. Invites unavailable."):
            s.InviteProblem.Length>0?s.InviteProblem:Ui.Pick("可复制好友链接，加入仍需游戏许可。","Copy the link. Game permissions still apply.");
        string result=c.Manifest==null?Ui.Pick("已按天数重建，建议另存以固定货物。","Rebuilt by day. Save again to keep this cargo."):
            Ui.Pick("已核对机场清单。","Manifest verified.");
        Tell(String.Format(Ui.Pick("第 {0} 天 · 乘客 {1} 人 · 现金 {2:N0}。","Day {0} · {1} passengers · Cash {2:N0}. "),c.Day,after.Passengers,c.Money)+result+" "+next);
    }
    void Join(){
        string uri=game.Invite();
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
