using System;
using System.Linq;
using System.IO;
using System.Threading;
using System.Windows.Forms;
namespace FlightLog {
class Tests {
 static void Test(bool ok,string message){if(!ok) throw new Exception(message); Console.WriteLine("PASS "+message);}
 static Career Sample(){
    var b=new byte[Career.Size];
    int[] data={420,1,1500,650,2,0,2};
    Buffer.BlockCopy(data,0,b,0,b.Length);
    return new Career(b);
 }
 static int Main(string[] args){
    try {
        string dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"TestProfile","TestSaves");
        Directory.CreateDirectory(dir);
        string config=Path.Combine(dir,"TJSettings.ini");
        File.WriteAllLines(config,new[]{"Key_Back_0=S","Key_Climb_1=s","Key_Emote1_0=One","Key_Jump_0=SpaceBar"});
        var bindings=new Bindings(config);
        Test(bindings.Blocked(Keys.S) && bindings.Blocked(Keys.D1) && !bindings.Blocked(Keys.F7),"game key conflicts");
        Test(!bindings.Blocked(Keys.Control|Keys.S) && bindings.Conflict(Keys.Control|Keys.S)=="Back, Climb","modified shortcut overlap");
        var missing=new Bindings(config+".missing");
        Test(missing.Blocked(Keys.F8) && !missing.Blocked(Keys.Control|Keys.F8),"missing config fallback");
        var prefs=new Preferences(dir){ SaveKey=Keys.Shift|Keys.F7, InviteKey=Keys.F8, Language="en", Floating=false };
        prefs.Save();
        var loaded=new Preferences(dir);
        Test(loaded.SaveKey==prefs.SaveKey && loaded.InviteKey==Keys.F8 && loaded.Language=="en" && !loaded.Floating,"shortcut and language persistence");
        var c=Sample();
        var path=c.Save(dir,false);var saved=Career.Read(path);
        Test(saved.Data.SequenceEqual(c.Data),"roundtrip");
        Ui.English=true;
        Test(saved.Caption.StartsWith("Day 2") && saved.Detail.StartsWith("Cycle 1"),"English save details");
        Ui.English=false;
        byte[] bad=File.ReadAllBytes(path);bad[20]^=1;
        File.WriteAllBytes(path,bad);
        try {Career.Read(path);return 2;}catch(InvalidDataException){Test(true,"corrupt file blocked");}
        var f=new Career(new byte[28]);
        Buffer.BlockCopy(new int[]{0,0,1500,0,3,0,1},0,f.Data,0,28);
        var s=new Scene{Players=1,Plane=123,Progress=f,Selected=-1,Offers=3};
        Test(s.CanLoad,"fresh desk");
        var pending=new LoadRequest(path,saved);
        Test(!pending.Ready(null,null) && !pending.Ready(s,null) && pending.Ready(s,s),"queue waits for stable scene");
        try {pending.Verify();return 5;}catch(InvalidDataException){Test(true,"queued file rechecked");}
        s.Staging=true;Test(!pending.Ready(s,s),"lobby blocked");s.Staging=false;
        s.Players=2;Test(!pending.Ready(s,s),"queue skips other players");
        s.Players=2;Test(!s.CanLoad,"other player");
        s.Players=1;s.Selected=1;Test(!s.CanLoad,"selected");
        s.Selected=-1;s.Phase=3;Test(!s.CanLoad,"cruise");
        s.Phase=0;s.Gate=true;Test(!s.CanLoad,"open gate");
        s.Gate=false;s.Progress=c;Test(!s.CanLoad,"nonempty career");
        Test(Game.Link(0x0186000000000001,0x0110000100000001)=="steam://joinlobby/5734740/109775240917155841/76561197960265729","Steam link format");
        if(args.Length==0)return 0;
        using(var g=new Game(Path.GetFullPath(".."),int.Parse(args[0]))){
            if(g.Pid.ToString()!=args[0])throw new Exception("wrong pid");
            Scene start=g.Stable();
            Console.WriteLine("Fresh {0}, at desk {1}, online {2}, selected {3}, phase {4}, staging {5}, offers {6}",start.Progress.Fresh,start.AtDesk,start.Online,start.Selected,start.Phase,start.Staging,start.Offers);
            if(args.Length==2){
                Console.WriteLine(start.Progress.Caption);
                if(start.Online)Test(g.Invite().Length>35,"resolved active Steam lobby locally");
                return 0;
            }
            Test(!start.Online && start.CanLoad,"isolated solo");
            try{g.Invite();return 3;}catch(InvalidOperationException){Test(true,"solo rejected invite");}
            var original=start.Progress.Save(dir,false);
            g.Restore(start,saved);
            Thread.Sleep(1800);
            Scene end=g.Stable();
            var path2=end.Progress.Save(dir,true);
            Test(Career.Read(path2).Data.SequenceEqual(saved.Data),"live Day 2, cash, earned, remaining and upgrades persisted");
            Console.WriteLine(end.Progress.Caption);
            try{g.Restore(end,Career.Read(original));return 4;}catch(InvalidOperationException){Test(true,"no overwrite");}
        }
        return 0;
    }catch(Exception e){Console.WriteLine(e);return 1;}
 }
}
}
