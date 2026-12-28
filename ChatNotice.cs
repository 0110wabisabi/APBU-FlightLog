using System;
using System.Runtime.InteropServices;
using System.Text;

namespace FlightLog {
internal sealed class ChatNotice {
    [StructLayout(LayoutKind.Sequential)]
    struct LastInput { public uint Size, Time; }

    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LastInput input);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out int pid);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern int GetClassName(IntPtr window,StringBuilder name,int length);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern bool PostMessage(IntPtr window,uint message,IntPtr key,IntPtr data);

    readonly Scene scene;
    readonly string text;
    DateTime deadline = DateTime.UtcNow.AddSeconds(20);
    IntPtr target;
    uint inputTime;
    public ChatNotice(Scene savedScene,bool imported) {
        scene=savedScene;
        text=imported ? Ui.Pick("存档已导入","Save loaded") : Ui.Pick("存档已保存","Progress saved");
    }
    static bool Enter(IntPtr window) {
        return PostMessage(window,0x100,(IntPtr)13,(IntPtr)0x1c0001) &&
            PostMessage(window,0x101,(IntPtr)13,(IntPtr)0xc01c0001L);
    }
    static bool ModifierDown() {
        foreach(int key in new[]{13,16,17,18,91,92})
            if(GetAsyncKeyState(key)<0)return true;
        return false;
    }
    // Stop if a draft is already open. Wait for a short pause in player input
    // before opening chat and recheck focus and input before submitting.
    public bool WaitForChat(Game game) {
        if(game==null || game.Ended || DateTime.UtcNow>=deadline)return false;
        IntPtr window=GetForegroundWindow();
        int pid;
        if(GetWindowThreadProcessId(window,out pid)==0 || pid!=game.Pid)return target==IntPtr.Zero;
        var name=new StringBuilder(64);
        GetClassName(window,name,name.Capacity);
        if(name.ToString()!="UnrealWindow")return false;
        var input=new LastInput{Size=8};
        if(!GetLastInputInfo(ref input))return false;
        if(target==IntPtr.Zero) {
            if(!game.ChatReady(scene,false))return false;
            if(ModifierDown() || unchecked((uint)Environment.TickCount-input.Time)<300)return true;
            target=window;
            inputTime=input.Time;
            deadline=DateTime.UtcNow.AddMilliseconds(1100);
            return Enter(target);
        }
        if(target!=window || ModifierDown() || input.Time!=inputTime)return false;
        if(!game.ChatReady(scene,true))return true;
        if(GetForegroundWindow()!=target || !GetLastInputInfo(ref input) || input.Time!=inputTime)return false;
        foreach(char ch in text) {
            if(!PostMessage(target,0x102,(IntPtr)(int)ch,(IntPtr)1))return false;
        }
        Enter(target);
        return false;
    }
}
}
