using System;
using System.Drawing;
using System.Windows.Forms;
using System.Runtime.InteropServices;

namespace FlightLog {
internal sealed class SettingsDialog : Form {
    readonly TextBox saveBox = new TextBox(), inviteBox = new TextBox();
    readonly ComboBox language = new ComboBox();
    readonly CheckBox floating = new CheckBox();
    readonly Label hint = new Label();
    readonly Button ok = new Button();
    public readonly Preferences Choice;

    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr window,int id,uint mods,uint key);
    [DllImport("user32.dll")] internal static extern bool UnregisterHotKey(IntPtr window,int id);
    internal static bool Register(IntPtr window,int id,Keys key) {
        uint mods = 0x4000;
        if ((key & Keys.Control)!=0) mods |= 2;
        if ((key & Keys.Alt)!=0) mods |= 1;
        if ((key & Keys.Shift)!=0) mods |= 4;
        return RegisterHotKey(window,id,mods,(uint)(key & Keys.KeyCode));
    }
    public SettingsDialog(Preferences current) {
        SuspendLayout();
        Choice=current.Copy();
        Text=Ui.Pick("快捷键与语言", "Shortcuts and language");
        Font=new Font("Microsoft YaHei UI",10);
        AutoScaleMode=AutoScaleMode.Dpi;
        AutoScaleDimensions=new SizeF(96,96);
        FormBorderStyle=FormBorderStyle.FixedDialog;
        MaximizeBox=MinimizeBox=false;
        StartPosition=FormStartPosition.CenterParent;
        ClientSize=new Size(480,370);
        Add(new Label{Text=Ui.Pick("点击输入框后按下新快捷键，可用字母、数字、F1–F12。","Click a field and press A–Z, 0–9 or F1–F12 with optional modifiers.")},18,15,445,44);
        Add(new Label{Text=Ui.Pick("保存进度","Save progress")},18,64,172,28);
        Add(new Label{Text=Ui.Pick("复制加入链接","Copy join link")},18,108,172,28);
        Add(new Label{Text=Ui.Pick("界面语言","Language")},18,152,172,28);
        Add(saveBox,194,59,266,30);
        Add(inviteBox,194,103,266,30);
        foreach(var box in new[]{saveBox,inviteBox}) {
            box.ReadOnly=true;
            box.BackColor=Color.White;
            box.KeyDown+=CaptureKey;
        }
        language.DropDownStyle=ComboBoxStyle.DropDownList;
        language.Items.AddRange(new object[]{"简体中文","English"});
        language.SelectedIndex=Ui.English?1:0;
        Add(language,194,147,266,30);
        floating.Text=Ui.Pick("显示悬浮日志窗","Show floating log");
        floating.Checked=current.Floating;
        Add(floating,18,188,444,30);
        Add(hint,18,225,445,86);
        var cancel=new Button{Text=Ui.Pick("取消","Cancel"),DialogResult=DialogResult.Cancel};
        Add(cancel,222,315,112,38);
        CancelButton=cancel;
        ok.Text=Ui.Pick("保存设置","Save");
        ok.Click+=AcceptSettings;
        Add(ok,344,315,116,38);
        ValidateKeys();
        ResumeLayout(true);
    }
    void Add(Control c,int x,int y,int w,int h) {
        c.SetBounds(x,y,w,h);
        Controls.Add(c);
    }
    void CaptureKey(object sender,KeyEventArgs e) {
        if(e.KeyCode==Keys.Tab || e.KeyCode==Keys.Escape)return;
        e.SuppressKeyPress=true;
        if(!Preferences.Valid(e.KeyData))return;
        if(sender==saveBox) Choice.SaveKey=e.KeyData;
        else Choice.InviteKey=e.KeyData;
        ValidateKeys();
    }
    void ValidateKeys() {
        saveBox.Text=Preferences.Label(Choice.SaveKey);
        inviteBox.Text=Preferences.Label(Choice.InviteKey);
        var gameKeys=new Bindings(Bindings.FilePath);
        bool duplicate=Choice.SaveKey==Choice.InviteKey;
        ok.Enabled=!duplicate && !gameKeys.Blocked(Choice.SaveKey) && !gameKeys.Blocked(Choice.InviteKey);
        hint.ForeColor=ok.Enabled?Color.FromArgb(0,100,93):Color.Firebrick;
        if(duplicate) hint.Text=Ui.Pick("两个快捷键不能相同。","Choose two different shortcuts.");
        else if(!gameKeys.Available) hint.Text=Ui.Pick("未读到游戏键位，请使用组合键。","Game controls unavailable. Use modifier keys.");
        else {
            string matches="";
            foreach(Keys key in new[]{Choice.SaveKey,Choice.InviteKey}) {
                string actions=gameKeys.Conflict(key);
                if(actions!=null)matches+=Preferences.Label(key)+"  ·  "+actions+"\n";
            }
            if(matches=="")hint.Text=Ui.Pick("与已保存的游戏按键无重叠。","No overlap with saved game bindings.");
            else {
                hint.ForeColor=ok.Enabled?Color.DarkGoldenrod:Color.Firebrick;
                hint.Text=matches+(ok.Enabled?Ui.Pick("主键与游戏重叠，组合键仍可保存。","Shared base key. You can keep the combination."):
                    Ui.Pick("单键冲突，请换键或加入 Ctrl、Alt 或 Shift。","Binding in use. Add Ctrl, Alt or Shift, or choose another key."));
            }
        }
    }
    void AcceptSettings(object sender,EventArgs args) {
        ValidateKeys();
        if(!ok.Enabled)return;
        foreach(Keys shortcut in new[]{Choice.SaveKey,Choice.InviteKey}){
            if(!Register(Handle,10,shortcut)) {
                hint.ForeColor=Color.Firebrick;
                hint.Text=Preferences.Label(shortcut)+Ui.Pick(" 已被系统或其他程序占用。"," is reserved or used by another app.");
                return;
            }
            UnregisterHotKey(Handle,10);
        }
        Choice.Language=language.SelectedIndex==1?"en":"zh";
        Choice.Floating=floating.Checked;
        try { Choice.Save(); }
        catch(Exception error) {hint.Text=error.Message;return;}
        DialogResult=DialogResult.OK;
    }
}
}
