using System;
using System.Windows.Forms;
using System.Runtime.InteropServices;

namespace FlightLog {
internal static class Shortcuts {
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr window,int id,uint mods,uint key);
    [DllImport("user32.dll")] internal static extern bool UnregisterHotKey(IntPtr window,int id);
    internal static bool Register(IntPtr window,int id,Keys key) {
        uint mods = 0x4000;
        if ((key & Keys.Control)!=0) mods |= 2;
        if ((key & Keys.Alt)!=0) mods |= 1;
        if ((key & Keys.Shift)!=0) mods |= 4;
        return RegisterHotKey(window,id,mods,(uint)(key & Keys.KeyCode));
    }
}
}
