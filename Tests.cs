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
 static void TestCrew(){
    var memory=new byte[8192];
    Func<long,int,byte[]> read=(offset,count)=>memory.Skip((int)offset).Take(count).ToArray();
    int host=1024;
    string[] names={"阿澈","Milo","bad\nname"};
    byte[] roster=new byte[32];
    BitConverter.GetBytes((long)host).CopyTo(roster,8);
    for(int i=0;i<names.Length;i++){
        int player=2048+i*1024, text=6144+i*512;
        BitConverter.GetBytes((long)player).CopyTo(roster,i==0?0:(i+1)*8);
        BitConverter.GetBytes((long)text).CopyTo(memory,player+0x340);
        BitConverter.GetBytes(names[i].Length+1).CopyTo(memory,player+0x348);
        BitConverter.GetBytes(256).CopyTo(memory,player+0x34c);
        System.Text.Encoding.Unicode.GetBytes(names[i]).CopyTo(memory,text);
    }
    Test(Game.ReadCrew(host,roster,read)=="阿澈、Milo","roster excludes host and invalid name");
    Test(Game.ReadCrew(512,roster,read)=="","unconfirmed host ignored");
 }
 static void TestSaveSlots(string dir){
    string folder=Path.Combine(dir,Path.GetRandomFileName());
    string trash=Path.Combine(folder,"Trash");
    string path=Sample().Save(folder,false,true);
    var bytes=File.ReadAllBytes(path);
    File.WriteAllText(path+".txt","Milo、晴\r\n晚班\r\n第二行");
    var source=new SaveSlot(path);
    Test(source.Title==source.Day && source.Info.Friends=="Milo、晴" && source.Info.Memo=="晚班\r\n第二行","old untitled journal");
    source.Info.Title="巴黎 / 返航";
    source.Info.Write(path);
    source=new SaveSlot(path);
    Test(source.Matches(new[]{"巴黎","mILO","晚班","第2天","途中",source.Time.ToString("yyyy-MM-dd")})
        && !source.Matches(new[]{"巴黎","XYZ"}),"search title, crew, notes, day, kind and date");
    var copy=new SaveSlot(source.Duplicate());
    Test(copy.Path!=path && copy.Partial && copy.Info.Title.Contains("副本") && copy.Info.Memo==source.Info.Memo &&
        copy.Info.Friends==source.Info.Friends && File.ReadAllBytes(copy.Path).SequenceEqual(bytes),"independent partial copy");
    copy.Info.Title="改名";
    copy.Info.Write(copy.Path);
    Test(Journal.Read(path).Title=="巴黎 / 返航" && bytes.SequenceEqual(File.ReadAllBytes(path)),"rename leaves original intact");
    string moved=copy.MoveTo(trash);
    Test(!File.Exists(copy.Path) && !File.Exists(copy.Path+".txt") && File.Exists(moved) && Journal.Read(moved).Title=="改名","trash carries notes");
    var deleted=new SaveSlot(moved);
    File.WriteAllText(copy.Path+".txt","existing");
    bool blocked=false;
    try{deleted.MoveTo(folder);}catch(IOException){blocked=true;}
    Test(blocked && File.ReadAllText(copy.Path+".txt")=="existing" && File.Exists(moved),"restore collision blocked");
    File.Delete(copy.Path+".txt");
    var restored=new SaveSlot(deleted.MoveTo(folder));
    Test(restored.Info.Title=="改名" && restored.C.Data.SequenceEqual(source.C.Data),"restore progress and title");
    blocked=false;
    using(var locked=File.Open(restored.Path,FileMode.Open,FileAccess.Read,FileShare.Read)){
        try{restored.MoveTo(trash);}catch(IOException){blocked=true;}
    }
    Test(blocked && File.Exists(restored.Path) && Journal.Read(restored.Path).Title=="改名" && !File.Exists(moved+".txt"),"locked save rolls back notes");
    var bare=new SaveSlot(Sample().Save(folder,true));
    Test(new SaveSlot(bare.MoveTo(trash)).MoveTo(folder)==bare.Path,"trash and restore without notes");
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
        TestCrew();
        TestSaveSlots(dir);
        var originalFile=File.ReadAllBytes(path);
        var note=Journal.Read(path);
        Test(!note.Damaged && note.Friends=="" && note.Memo=="","old save without notes");
        note.Memo="晚班 ☁\r\nNext flight";note.Friends="阿澈、Milo";
        note.Write(path);
        var result=Journal.Read(path);
        Test(result.Memo==note.Memo && result.Friends==note.Friends,"UTF-8 crew and multiline notes");
        note.Memo="";note.Friends="";
        note.Write(path);
        Test(Journal.Read(path).Memo=="" && Journal.Read(path).Friends=="","clear existing notes");
        File.WriteAllBytes(path+".txt",new byte[]{0xc3,0x28});
        Test(Journal.Read(path).Damaged && originalFile.SequenceEqual(File.ReadAllBytes(path)),"invalid notes isolated from save");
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
