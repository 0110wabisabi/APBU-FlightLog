using System;
using System.IO;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Runtime.InteropServices;

[assembly: System.Reflection.AssemblyVersion("1.2.6.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.2.6.0")]
[assembly: System.Reflection.AssemblyInformationalVersion("1.2.6")]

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
    readonly SoftButton language;
    readonly TextBox saveKey=new TextBox(), linkKey=new TextBox();
    ChatNotice notice;
    bool syncing;
    DateTime lastAnnouncement;
    Label status,score,note,detail;
    SoftButton record,recover,join;
    Game game;
    Scene previous;
    LoadRequest pending;
    Label guide;
    Action updateLabels;
    Button launch;
    readonly ToolTip paths=new ToolTip();
    Task<Tuple<string,string>> installSearch;
    string installedBuild;
    string installDir;
    bool waitingForGame;
    DateTime nextSearch;
    FloatingLog floating;
    Preferences preferences;
    bool busy,keys;
    Career last;
    DateTime retry;
    DateTime bindingsChanged;
    static readonly Color navy=Palette.Ink,muted=Palette.Gray;
    [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr h,out int pid);
    [DllImport("user32.dll")]static extern bool SetProcessDPIAware();

    T Place<T>(T ctrl,int x,int y,int w,int h) where T:Control{
        ctrl.SetBounds(Px(x),Px(y),Px(w),Px(h)); Controls.Add(ctrl);return ctrl;
    }
    Label Caption(string text,int x,int y,int w,int h,float size,Color color,bool bold=false,bool paper=true){
        var label=new Label{Text=text,ForeColor=color,BackColor=paper?Palette.Paper:BackColor,
            TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true,UseMnemonic=false,
            Font=Typeface(size,bold)};
        return Place(label,x,y,w,h);
    }
    SoftButton Btn(int x,int y,int w,int h,bool primary,Action handler,Glyph symbol,bool paper=true){
        var button=Place(new SoftButton{Primary=primary,Symbol=symbol,BackColor=paper?Palette.Paper:BackColor,Font=Typeface(h<36?8.75f:9.5f,true)},x,y,w,h);
        button.Click+=delegate{Run(handler);};
        return button;
    }
    void Field(TextBox box,int x,int y,int w,int h){
        box.BorderStyle=BorderStyle.None;
        box.BackColor=Palette.Field;
        box.Enter+=delegate{Invalidate();};
        box.Leave+=delegate{Invalidate();};
        box.ForeColor=navy;
        Place(box,x,y,w,h);
    }
    static readonly string Trash=Path.Combine(Saves,"Trash");
    readonly System.Collections.Generic.List<SaveSlot> slots=new System.Collections.Generic.List<SaveSlot>();
    readonly TextBox search=new TextBox(),saveTitle=new TextBox();
    SoftButton duplicate,remove,trashButton;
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
    readonly Bitmap logo;
    readonly Font rowFont,smallFont;
    Label dayLabel,selectedTime,figures,editStatus,slotHint,crewHint,crewTitle,memoTitle;
    Label emptyTitle,emptyHint,emptyList,buildLabel;
    bool empty;
    SaveSlot editing;
    bool loading,dirty,refreshing;
    const int LayoutWidth=948,LayoutHeight=676,Perforation=318,RowHeight=59;
    readonly float scale;
    int Px(int value){return (int)Math.Round(scale*value);}
    Font Typeface(float size,bool bold=false){
        return new Font("Microsoft YaHei UI",size*scale*96f/72f,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);
    }
    void DrawField(Graphics g,TextBox box,int x,int y,int w,int h,bool dark=false){
        Palette.Round(g,new Rectangle(x,y,w,h),6,box.BackColor,
            box.Focused?Palette.Orange:dark?Palette.Edge:Palette.Line,box.Focused?1.8f:1);
    }
    protected override void OnPaint(PaintEventArgs e){
        base.OnPaint(e);
        var g=e.Graphics;
        g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.TranslateTransform(AutoScrollPosition.X,AutoScrollPosition.Y);
        if(logo!=null)Palette.DrawLogo(g,logo,new Rectangle(Px(22),Px(14),Px(48),Px(48)));
        g.ScaleTransform(scale,scale);
        Palette.Round(g,new Rectangle(210,16,86,22),5,Palette.Orange);
        Palette.Route(g,359,42,123,Palette.Edge,Palette.Pale);
        Palette.Round(g,new Rectangle(20,76,908,122),10,Palette.Panel,Palette.Edge);
        using(var dot=new SolidBrush(previous==null?Color.FromArgb(255,188,104):Palette.Mint))
            g.FillEllipse(dot,40,score!=null && score.Text.Length>0?88:96,10,10);
        using(var rule=new Pen(Palette.Edge)){
            g.DrawLine(rule,40,150,908,150);
            g.DrawLine(rule,288,162,288,185);
            g.DrawLine(rule,550,162,550,185);
        }
        foreach(var card in new[]{new Rectangle(20,210,352,364),new Rectangle(386,210,542,364)}){
            var shadow=card;shadow.Offset(0,3);
            Palette.Round(g,shadow,10,Color.FromArgb(6,14,34));
            Palette.Round(g,card,10,Palette.Paper);
        }
        DrawField(g,search,36,270,222,34);
        Palette.Symbol(g,Glyph.Search,53,287,15,muted);
        if(empty){
            Palette.Route(g,571,337,172,Color.FromArgb(149,161,184),Palette.Blue);
        }else{
            Palette.Symbol(g,Glyph.Plane,416,242,22,Palette.Blue);
            DrawField(g,saveTitle,542,225,366,34);
            var current=Current;
            if(current!=null){
                var c=current.C;
                double fraction=Math.Min(1,Math.Max(0,(double)c.Earned/c.Quota));
                Palette.Round(g,new Rectangle(406,290,502,4),2,Color.FromArgb(227,216,195));
                if(fraction>0)Palette.Round(g,new RectangleF(406,290,Math.Max(4,(float)fraction*502),4),2,Palette.Teal);
            }
            DrawField(g,friends,406,356,502,32);
            DrawField(g,memo,406,419,502,67);
        }
        using(var p=new Pen(Palette.Line,1.2f){DashPattern=new[]{4f,3f}}){
            g.DrawLine(p,36,Perforation,356,Perforation);
            if(!empty)g.DrawLine(p,398,Perforation,916,Perforation);
        }
        using(var hole=new SolidBrush(BackColor)){
            g.FillEllipse(hole,14,Perforation-6,12,12);g.FillEllipse(hole,366,Perforation-6,12,12);
            if(!empty){g.FillEllipse(hole,380,Perforation-6,12,12);g.FillEllipse(hole,922,Perforation-6,12,12);}
        }
        Palette.Round(g,new Rectangle(20,589,908,51),8,Palette.Panel,Palette.Edge);
        DrawField(g,saveKey,174,598,274,33,true);
        DrawField(g,linkKey,631,598,277,33,true);
    }
    void DrawSave(object sender,DrawItemEventArgs e){
        if(e.Index<0 || e.Index>=list.Items.Count)return;
        var s=(SaveSlot)list.Items[e.Index];
        var g=e.Graphics;
        g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        bool selected=(e.State&DrawItemState.Selected)!=0;
        var r=e.Bounds;
        using(var b=new SolidBrush(Palette.Paper))g.FillRectangle(b,r);
        r.Inflate(-Px(2),-Px(2));
        if(selected){
            Palette.Round(g,r,Px(7),Palette.Blue);
            Palette.Round(g,new Rectangle(r.Left+Px(5),r.Top+Px(10),Px(4),r.Height-Px(20)),Px(2),Palette.Orange);
        }else if(e.Index>0 && e.Index-1!=list.SelectedIndex){
            using(var rule=new Pen(Palette.Line))g.DrawLine(rule,r.Left+Px(14),r.Top,r.Right-Px(10),r.Top);
        }
        int x=r.X+Px(15),y=r.Top+Px(6),w=r.Width-Px(25);
        Palette.Text(g,s.Title,rowFont,new Rectangle(x,y,w-Px(114),Px(22)),selected?Color.White:navy);
        Palette.Text(g,s.Time.ToString("MM/dd  HH:mm:ss"),smallFont,new Rectangle(x+w-Px(112),y,Px(112),Px(22)),
            selected?Palette.Pale:muted,TextFormatFlags.Right);
        string summary=s.Info.Memo.Trim().Replace("\r","").Replace("\n"," ");
        if(summary.Length==0)summary=s.Info.Friends;
        if(summary.Length==0)summary=Ui.Pick("现金 ","Cash ")+"$"+s.C.Money.ToString("N0");
        var kind=new Rectangle(x,y+Px(25),Px(51),Px(19));
        Palette.Round(g,kind,Px(4),selected?Palette.Orange:Color.FromArgb(234,224,202));
        Palette.Text(g,s.Kind,smallFont,kind,navy,TextFormatFlags.HorizontalCenter);
        Palette.Text(g,(s.Title==s.Day?"":s.Day+"  ·  ")+summary,smallFont,
            new Rectangle(x+Px(60),y+Px(24),w-Px(60),Px(21)),selected?Color.White:muted);
    }
    void ShowEditor(bool show){
        empty=!show;
        foreach(Control c in new Control[]{dayLabel,saveTitle,figures,detail,selectedTime,crewTitle,crewHint,
            friends,memoTitle,editStatus,memo,slotHint,remove})c.Visible=show;
        emptyTitle.Visible=emptyHint.Visible=emptyList.Visible=!show;
        list.Visible=show;
        duplicate.Visible=show && !inTrash;
        Invalidate();
    }
    Panel(){
        preferences=new Preferences(Dir);
        Ui.English=preferences.Language=="en";
        SuspendLayout();
        DoubleBuffered=true;
        AutoScaleMode=AutoScaleMode.None;
        using(var graphics=Graphics.FromHwnd(IntPtr.Zero))scale=graphics.DpiX/96f;
        Font=Typeface(9.5f);
        rowFont=Typeface(10,true);
        smallFont=Typeface(8.75f);
        FormBorderStyle=FormBorderStyle.FixedSingle; MaximizeBox=false;
        ClientSize=new Size(Px(LayoutWidth),Px(LayoutHeight)); BackColor=Palette.Night;
        StartPosition=FormStartPosition.CenterScreen;
        Icon=new Icon(typeof(Panel),"FlightLog.ico");
        var windowIcon=Icon;
        logo=Palette.Logo();
        Disposed+=delegate{logo.Dispose();windowIcon.Dispose();rowFont.Dispose();smallFont.Dispose();};
        var title=Caption("",83,8,126,35,17,Color.White,true,false);
        var badge=Caption("MOD  v1.2.6",214,17,78,20,8,navy,true,false);
        badge.BackColor=Palette.Orange;
        badge.TextAlign=ContentAlignment.MiddleCenter;
        Caption("ALL PASSENGERS BUCKLE UP   /   DEMO",85,43,266,22,8.25f,Palette.Pale,true,false);
        join=Btn(510,18,150,40,false,Join,Glyph.Link,false);
        launch=Btn(670,18,138,40,true,delegate{
            if(game!=null && !game.Ended){Tell(Ui.Pick("游戏已启动，请切换到游戏。","Switch to the running game."));return;}
            Process.Start(new ProcessStartInfo("steam://rungameid/"+SteamInstall.AppId){UseShellExecute=true});
            retry=DateTime.MinValue;
            Tell(Ui.Pick("已请求 Steam 启动游戏。联机请创建好友房，可先组队再到机场手动读档。","Steam launch requested. Host a friends lobby, gather the crew and load manually at the airport."));
        },Glyph.Plane,false);
        language=Place(new SoftButton{BackColor=BackColor,Symbol=Glyph.Globe,Font=Typeface(9,true)},818,18,110,40);
        language.AccessibleName="切换语言 / Switch language";
        status=Caption("",59,86,678,30,12,Color.White,true);
        score=Caption("",40,114,700,29,10.5f,Color.White,true);
        guide=Caption("",40,116,700,26,9.5f,Palette.Pale);
        status.BackColor=score.BackColor=guide.BackColor=Palette.Panel;
        record=Btn(752,94,156,40,true,SaveNow,Glyph.Save);
        record.BackColor=Palette.Panel;
        auto.Checked=true;
        Place(auto,40,157,234,33);
        Place(pin,315,157,222,33);
        Place(chat,575,157,337,33);
        foreach(var box in new[]{auto,pin,chat})box.BackColor=Palette.Panel;
        local=Caption("",36,222,131,35,11,navy,true);
        var refresh=Btn(168,224,78,33,false,delegate{
            if(game==null)nextSearch=retry=DateTime.MinValue;
            RefreshList(Current==null?null:Current.Path);
        },Glyph.Refresh);
        var folder=Btn(253,224,103,33,false,delegate{Process.Start(inTrash?Trash:Saves);},Glyph.Folder);
        Field(search,67,278,181,21);
        search.AccessibleName="搜索存档 / Search saves";
        search.MaxLength=120;
        search.TextChanged+=delegate{
            if(!changingSearch)FilterList(Current==null?null:Current.Path);
        };
        trashButton=Btn(266,270,90,35,false,delegate{RefreshList(null,true,!inTrash);},Glyph.Trash);
        trashButton.Quiet=true;
        list.BackColor=Palette.Paper;
        list.BorderStyle=BorderStyle.None;
        list.IntegralHeight=false;
        list.DrawMode=DrawMode.OwnerDrawFixed;
        list.DrawItem+=DrawSave;
        list.ItemHeight=Px(RowHeight);
        Place(list,30,Perforation+8,332,4*RowHeight);
        list.Height=4*list.ItemHeight;
        list.SelectedIndexChanged+=delegate{if(!refreshing)ShowSlot();};
        list.DoubleClick+=delegate{if(!inTrash && Current!=null && pending==null)Run(Restore);};
        dayLabel=Caption("",437,221,102,40,13,navy,true);
        Field(saveTitle,553,232,343,22);
        saveTitle.AccessibleName="存档名称 / Save name";
        saveTitle.MaxLength=80;
        saveTitle.TextChanged+=EditChanged;
        saveTitle.KeyDown+=delegate(object source,KeyEventArgs e){
            if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;FlushEdits();}
        };
        selectedTime=Caption("",683,294,225,23,9,muted);
        selectedTime.TextAlign=ContentAlignment.MiddleRight;
        figures=Caption("",406,262,502,26,10.25f,navy,true);
        detail=Caption("",406,294,277,23,9,muted);
        crewTitle=Caption("",406,326,142,28,10,navy,true);
        crewHint=Caption("",556,327,352,26,9,muted);
        crewHint.TextAlign=ContentAlignment.MiddleRight;
        Field(friends,417,363,480,21);
        friends.MaxLength=8192;
        friends.AccessibleName="共玩好友 / Played with";
        memoTitle=Caption("",406,390,142,28,10,navy,true);
        editStatus=Caption("",556,391,352,27,9,muted);
        editStatus.TextAlign=ContentAlignment.MiddleRight;
        memo.Multiline=true;
        memo.AcceptsReturn=true;
        memo.ScrollBars=ScrollBars.Vertical;
        memo.MaxLength=4000;
        memo.AccessibleName="存档备注 / Notes";
        Field(memo,417,426,480,53);
        friends.TextChanged+=EditChanged;
        memo.TextChanged+=EditChanged;
        writeTimer.Tick+=delegate{FlushEdits();};
        slotHint=Caption("",406,489,502,25,8.75f,muted);
        duplicate=Btn(406,520,120,38,false,Duplicate,Glyph.Copy);
        remove=Btn(536,520,99,38,false,ManageTrash,Glyph.Trash);
        recover=Btn(734,520,174,38,true,Restore,Glyph.Load);
        emptyList=Caption("",45,387,302,48,10,muted);
        emptyTitle=Caption("",410,368,494,38,15,navy,true);
        emptyHint=Caption("",412,410,490,54,10,muted);
        emptyList.TextAlign=emptyTitle.TextAlign=emptyHint.TextAlign=ContentAlignment.MiddleCenter;
        ShowEditor(false);
        var saveLabel=Caption("",40,599,133,31,9.5f,Color.White,true);
        var linkLabel=Caption("",490,599,140,31,9.5f,Color.White,true);
        saveLabel.BackColor=linkLabel.BackColor=Palette.Panel;
        Field(saveKey,186,605,250,22);
        Field(linkKey,643,605,253,22);
        foreach(var box in new[]{saveKey,linkKey}){
            box.ReadOnly=true;
            box.BackColor=Palette.Night;
            box.ForeColor=Palette.Pale;
            box.TextAlign=HorizontalAlignment.Center;
            box.Font=Typeface(10,true);
            box.KeyDown+=CaptureShortcut;
        }
        note=Caption(Ui.Pick("快捷键在游戏前台生效。","Shortcuts work while the game has focus."),22,643,704,31,9,Palette.Pale,false,false);
        buildLabel=Caption("",727,643,199,31,8.5f,Palette.Pale,true,false);
        buildLabel.TextAlign=ContentAlignment.MiddleRight;
        floating=new FloatingLog(this);
        updateLabels=delegate {
            Text=Ui.Pick("飞行日志","FlightLog")+"  1.2.6   /   ALL PASSENGERS BUCKLE UP Demo";
            title.Text=Ui.Pick("飞行日志","FlightLog");
            crewTitle.Text=Ui.Pick("共玩好友","Played with");
            crewHint.Text=CrewHint();
            memoTitle.Text=Ui.Pick("存档备注","Notes");
            syncing=true;
            language.Text=Ui.Pick("English","简体中文");
            pin.Checked=preferences.Floating;
            chat.Checked=preferences.Chat;
            syncing=false;
            pin.Text=Ui.Pick("悬浮日志窗","Floating log");
            chat.Text=Ui.Pick("向机组聊天发送存读档提示","Send save notices to crew chat");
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
            folder.Text=Ui.Pick("打开目录", "Folder");
        };
        updateLabels();
        language.Click+=UpdateOptions;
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
            writeTimer.Dispose();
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
        // WinForms retains undo history when two saves have the same field value.
        if(editing!=null && (s==null || editing.Path!=s.Path)){
            saveTitle.ClearUndo();
            friends.ClearUndo();
            memo.ClearUndo();
        }
        editing=s;
        loading=true;
        bool readOnly=s==null || inTrash || s.Info.Damaged;
        trashButton.Text=inTrash?Ui.Pick("返回存档","Back"):Ui.Pick("回收站","Trash");
        crewHint.Text=CrewHint();
        duplicate.Enabled=!readOnly;
        remove.Text=inTrash?Ui.Pick("还原存档","Restore"):Ui.Pick("删除","Delete");
        remove.Danger=!inTrash;
        remove.Symbol=inTrash?Glyph.Back:Glyph.Trash;
        remove.Left=AutoScrollPosition.X+Px(inTrash?406:536);
        trashButton.Symbol=inTrash?Glyph.Back:Glyph.Trash;
        remove.Enabled=s!=null;
        ShowEditor(s!=null);
        if(empty)ShowEmptyHint();
        saveTitle.ReadOnly=friends.ReadOnly=memo.ReadOnly=readOnly;
        string name=s==null?"":s.Info.Title;
        if(saveTitle.Text!=name)saveTitle.Text=name;
        SetHints();
        string names=s==null?"":s.Info.Friends;
        string notes=s==null?"":s.Info.Memo;
        if(friends.Text!=names)friends.Text=names;
        if(memo.Text!=notes)memo.Text=notes;
        loading=false;
        dayLabel.Text=s==null?"":s.Day;
        selectedTime.Text=s==null?"":s.Kind+"    "+s.Time.ToString("yyyy/MM/dd  HH:mm:ss");
        figures.Text=s==null?"":String.Format(Ui.Pick("现金  ${0:N0}        配额  {1:N0} / {2:N0}        剩余  {3} 班",
            "Cash  ${0:N0}      Quota  {1:N0} / {2:N0}      Flights left  {3}"),s.C.Money,s.C.Earned,s.C.Quota,s.C.Left);
        slotHint.Text=s==null?"":inTrash?Ui.Pick("还原后可继续编辑和读取。","Restore this save to edit or load it."):
            s.C.AirportText+(s.Partial?Ui.Pick(" · 当班重飞"," · Replay flight"):"");
        detail.Text=s==null?"":s.C.Detail;
        editStatus.ForeColor=s!=null && s.Info.Damaged?Color.Firebrick:muted;
        editStatus.Text=s==null?"":s.Info.Damaged?Ui.Pick("备注文件读取失败","Could not read notes"):
            inTrash?Ui.Pick("只读","Read only"):Ui.Pick("编辑后自动保存","Edits save automatically");
        UpdateRequest();
    }
    void ShowEmptyHint(){
        if(!String.IsNullOrWhiteSpace(search.Text)){
            emptyList.Text=Ui.Pick("未找到记录","No results");
            emptyTitle.Text=Ui.Pick("没有匹配的存档","No matching saves");
            emptyHint.Text=Ui.Pick("在搜索框按 Esc 清空搜索，或换个关键词。","Press Esc in the search box or try a different keyword.");
        }else if(inTrash){
            emptyList.Text=Ui.Pick("暂无删除记录","No deleted saves");
            emptyTitle.Text=Ui.Pick("回收站为空","Trash is empty");
            emptyHint.Text=Ui.Pick("删除的存档会保存在这里，可随时还原。","Deleted saves appear here until you restore them.");
        }else{
            emptyList.Text=Ui.Pick("暂无本地存档","No local saves");
            emptyTitle.Text=Ui.Pick("准备首次执飞","Ready for your first flight");
            emptyHint.Text=String.Format(Ui.Pick("进入机场后点击「保存进度」，\n或在游戏中按 {0}。","At the airport, choose Save progress\nor press {0} in the game."),Preferences.Label(preferences.SaveKey));
        }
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
        recover.Visible=(!inTrash && Current!=null) || pending!=null;
        recover.Symbol=pending==null?Glyph.Load:Glyph.Cancel;
        recover.Enabled=pending!=null || (!inTrash && Current!=null);
        recover.Text=pending==null?Ui.Pick("读取选中存档", "Load selected"):Ui.Pick("取消预约读档", "Cancel restore");
        if(pending!=null){
            guide.Text=previous!=null && previous.Players>1?
                Ui.Pick("多人在场，预约不会执行。请取消预约，再在新局机场手动读档。","Crew present. Cancel the queue and load manually at the new airport."):
                String.Format(Ui.Pick("已预约第 {0} 天，等待独自进入新局机场。剩余 {1} 分钟，可随时取消。", "Day {0} queued. Enter the new airport alone within {1} min."),
                pending.Progress.Day,Math.Max(1,(int)Math.Ceiling((pending.Expires-DateTime.UtcNow).TotalMinutes)));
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
            local.Text=(inTrash?Ui.Pick("回收站","Trash"):Ui.Pick("本地存档","Saves"))+"  "+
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
        note.ForeColor=warn?Color.FromArgb(255,164,127):Palette.Mint;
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
        paths.SetToolTip(buildLabel,directory);
    }
    void CheckInstall(){
        // Disconnected libraries can be slow. Never block process detection on them.
        if(installSearch!=null && installSearch.IsCompleted){
            if(installSearch.IsFaulted)Debug.WriteLine(installSearch.Exception);
            var result=installSearch.Status==TaskStatus.RanToCompletion?installSearch.Result:null;
            installedBuild=result==null?null:result.Item2;
            ShowInstall(result==null?null:result.Item1);
            installSearch=null;
        }
        if(installSearch==null && DateTime.UtcNow>=nextSearch){
            nextSearch=DateTime.UtcNow.AddMinutes(1);
            installSearch=Task.Run(()=>{
                string dir=SteamInstall.Find();
                return Tuple.Create(dir,SteamInstall.InstalledBuild(dir));
            });
        }
        status.Text=installDir!=null?Ui.Pick("已找到 Demo · 启动后自动连接","Demo found · Auto-connect on launch"):
            installSearch!=null?Ui.Pick("正在查找 Steam 游戏库…","Checking Steam libraries…"):
            Ui.Pick("等待游戏启动 · 启动后自动识别","Waiting for the game to start");
        score.Text=pending!=null?pending.Progress.Caption:"";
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
            score.Text=pending!=null?pending.Progress.Caption:"";
        }finally{
            if(waitingForGame)CheckInstall();
            launch.Enabled=game==null && waitingForGame;
            UpdateRequest();
            bool hasScore=score.Text.Length>0;
            score.Visible=hasScore;
            int scroll=AutoScrollPosition.Y;
            status.SetBounds(status.Left,scroll+Px(hasScore?80:86),status.Width,Px(hasScore?26:30));
            score.SetBounds(score.Left,scroll+Px(105),score.Width,Px(22));
            guide.SetBounds(guide.Left,scroll+Px(hasScore?127:116),guide.Width,Px(hasScore?21:26));
            string build=game==null?installedBuild:game.Build;
            buildLabel.Text=build==null?"STEAM  /  DEMO":"DEMO   /   BUILD  "+build;
            Invalidate(new Rectangle(Px(38),Px(86)+scroll,Px(16),Px(30)));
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
        if(sender==language)next.Language=Ui.English?"zh":"en";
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
            if(empty)ShowEmptyHint();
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
