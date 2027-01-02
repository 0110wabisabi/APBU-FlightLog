using System;
using System.Linq;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;
namespace FlightLog {
class Tests {
 static void Test(bool ok,string message){if(!ok) throw new Exception(message); Console.WriteLine("PASS "+message);}
 static void TestLogo(){
    using(var logo=Palette.Logo()){
        Test(logo.Width==128 && logo.Height==128,"embedded logo decoded at full resolution");
        foreach(int size in new[]{36,48,60,72,96}){
            using(var canvas=new Bitmap(size+24,size+8)){
                using(var g=Graphics.FromImage(canvas))Palette.DrawLogo(g,logo,new Rectangle(4,4,size+16,size));
                int x=canvas.Width/2,y=canvas.Height/2;
                Test(canvas.GetPixel(11,y).A<32 && canvas.GetPixel(x,3).A<32 &&
                    canvas.GetPixel(13,y).A>220 && canvas.GetPixel(x,5).A>220 &&
                    canvas.GetPixel(canvas.Width-14,y).A>220 && canvas.GetPixel(x,canvas.Height-6).A>220 &&
                    canvas.GetPixel(canvas.Width-12,y).A<32 && canvas.GetPixel(x,canvas.Height-4).A<32,
                    "square logo centred without clipping at "+size+"px");
            }
        }
    }
 }
 static Career Sample(){
    var b=new byte[Career.Size];
    int[] data={420,1,1500,650,2,0,2};
    Buffer.BlockCopy(data,0,b,0,b.Length);
    return new Career(b);
 }
 static void TestBuilds(string dir){
    var current=GameBuild.Identify("36F6CCD0096D16670A583C209E329642FBBAC1774858D26D51EEB43B1FAD5C0E");
    var legacy=GameBuild.Identify("02EFD8BA20A441A63B78250D552BBC270397A8C71C5A9C895247319E8D5F0406");
    Test(current.Id=="27809580" && legacy.Id=="27472029" && current.Engine!=legacy.Engine &&
        current.State!=legacy.State && current.Mode!=legacy.Mode && current.Hud!=legacy.Hud &&
        current.Online!=legacy.Online && current.Sessions!=legacy.Sessions,"distinct verified game builds");
    bool blocked=false;
    try{GameBuild.Identify(new string('0',64));}catch(InvalidOperationException){blocked=true;}
    Test(blocked,"unknown executable cannot select a layout");
    var airport=new Airport(19,1,5,new[]{2,3,4},new[]{0,1});
    foreach(var manifest in new[]{null,airport}){
        foreach(string build in new[]{legacy.Id,current.Id}){
            var c=new Career(Sample().Data,manifest,build);
            string path=c.Save(dir,false);
            var bytes=File.ReadAllBytes(path);
            var copy=Career.Read(new SaveSlot(path).Duplicate());
            Test(bytes.Length==(manifest==null?72:96) && copy.Build==build &&
                System.Text.Encoding.ASCII.GetString(bytes,4,8)==build &&
                copy.Same(new Career(c.Data,manifest,current.Id)),build+" original and duplicate "+bytes.Length+" bytes");
            // Re-sign a syntactically valid file to exercise the build whitelist itself.
            System.Text.Encoding.ASCII.GetBytes("99999999").CopyTo(bytes,4);
            using(var sha=System.Security.Cryptography.SHA256.Create())
                sha.ComputeHash(bytes,0,bytes.Length-32).CopyTo(bytes,bytes.Length-32);
            File.WriteAllBytes(path,bytes);
            blocked=false;
            try{Career.Read(path);}catch(InvalidDataException){blocked=true;}
            Test(blocked,"reject unknown save version with a valid checksum");
        }
    }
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
 static Lobby Room(int free,bool join=true,bool advertised=true,string link="A",int capacity=6){
    var data=new byte[0x118];
    BitConverter.GetBytes(capacity).CopyTo(data,0x30);
    BitConverter.GetBytes(free).CopyTo(data,0x114);
    data[0x38]=(byte)(advertised?1:0);
    data[0x39]=(byte)(join?1:0);
    return new Lobby(link,data);
 }
 static void TestLobby(Career fresh,LoadRequest pending){
    var host=BitConverter.GetBytes(1024L);
    var crew=host.Concat(BitConverter.GetBytes(2048L)).ToArray();
    Test(Game.ValidRoster(1024,crew) && !Game.ValidRoster(3072,crew) &&
        !Game.ValidRoster(1024,host.Concat(host).ToArray()) &&
        !Game.ValidRoster(1024,host.Concat(new byte[8]).ToArray()),"reject missing host, duplicate or empty player");
    var s=new Scene{Players=1,Plane=123,Progress=fresh,Selected=-1,Offers=3,Online=true,Roster=host};
    Test(!s.CanLoad && s.CanSave && s.InviteProblem.Length>0 && s.Seats.Contains("未知"),"unresolved room preserves saves without claiming seats");
    s.Room=Room(5);
    Test(s.CanLoad && pending.Ready(s,s) && s.InviteProblem=="" && s.Seats.Contains("1/6") && s.Room.Open==5,"solo host can restore and invite");
    s.Room=Room(4);
    Test(!s.CanLoad && !pending.Ready(s,s) && s.Seats.Contains("场内 1") && s.Seats.Contains("2/6") && s.Seats.Contains("空位 4"),"Steam member precedes in-game spawn");
    s.Room=Room(0);
    Test(s.InviteProblem.Contains("已满") && s.Seats.Contains("6/6") && s.Seats.Contains("空位 0"),"Steam full even when only host spawned");
    s.Room=Room(5,false);
    Test(s.InviteProblem.Contains("未开放") && s.CanLoad,"join disabled despite free seats");
    s.Room=Room(5,true,false);
    Test(s.InviteProblem.Contains("INVITE FRIENDS"),"invite-only lobby explains native invite");
    s.Players=2;s.Roster=crew;s.Room=Room(4);
    Test(s.CanLoad && !pending.Ready(s,s),"stable crew can load manually only");
    var other=new Scene{Players=2,Plane=123,Progress=fresh,Selected=-1,Offers=3,Online=true,Roster=(byte[])crew.Clone(),Room=Room(4)};
    Test(s.Same(other),"equal room snapshots");
    var target=Sample();
    Test(!s.VerifiedRestore(other,target),"unchanged progress fails verification");
    other.Progress=target;other.Passengers=5;
    Test(s.VerifiedRestore(other,target),"multiplayer restore verifies progress and crew");
    other.Roster[9]++;
    Test(!s.VerifiedRestore(other,target),"matching progress cannot mask a crew change");
    other.Progress=fresh;other.Passengers=0;
    Test(!s.Same(other),"same count with a different player cancels load");
    other.Roster=crew;other.Room=Room(4,true,true,"B");
    Test(!s.SameCrew(other),"new lobby cancels load");
    other.Room=Room(5);
    Test(!s.SameCrew(other) && !other.CanLoad && other.InviteProblem=="","departing player does not consume a released Steam slot");
    s.Staging=true;Test(!s.CanLoad,"multiplayer lobby blocked");s.Staging=false;
    s.Selected=0;Test(!s.CanLoad,"multiplayer flight selected");s.Selected=-1;
    s.Progress=Sample();Test(!s.CanLoad,"no multiplayer overwrite");
    s.Progress=fresh;s.Roster=null;Test(!s.CanLoad,"multiplayer roster required");
    s.Players=6;s.Room=Room(0);s.Roster=new byte[48];
    Buffer.BlockCopy(new long[]{1024,2048,3072,4096,5120,6144},0,s.Roster,0,48);
    Test(s.CanLoad && !pending.Ready(s,s) && s.InviteProblem.Length>0,"full crew may load manually but cannot invite");
    Ui.English=true;
    Test(s.Seats.Contains("Steam 6/6") && s.InviteProblem.Contains("full"),"English seat status and invite guidance");
    Ui.English=false;
    foreach(int free in new[]{-1,6,7,Int32.MaxValue}){
        bool blocked=false;
        try{Room(free);}catch(InvalidOperationException){blocked=true;}
        Test(blocked,"reject invalid free slot count "+free);
    }
 }
 static void TestAirport(string dir,Career fresh){
    Test(Enumerable.Range(1,8).Select(Airport.Count).SequenceEqual(new[]{3,5,7,9,11,12,12,12}),"airport passenger progression and cap");
    int[] routes={80037,3075,96850};
    int[] cargo={10,5,1,12};
    // Captured from two independent offline day 6 sessions on this build.
    var airport=new Airport(-1912931375,3,12,routes,cargo);
    Test(airport.Sky==7438 && Airport.StartSeed(391223176,7438,routes)==airport.Seed,"recover day 6 generation state");
    Test(Airport.StartSeed(1262724330,50859,new[]{44671,91529,28348})==18931,"recover day 1 generation state");
    Test(Airport.StartSeed(391223176,7438,new[]{80037,3075,96851})==null,"reject unrelated route list");
    var data=new byte[Career.Size];
    Buffer.BlockCopy(new[]{1400,1,6250,11287,1,1,6},0,data,0,data.Length);
    var target=new Career(data,airport);
    string path=target.Save(dir,true);
    Test(new FileInfo(path).Length==96 && Career.Read(path).Same(target),"airport round trip");
    Test(Career.Read(new SaveSlot(path).Duplicate()).Same(target),"duplicate preserves airport");
    var old=new Career(data);
    Test(new FileInfo(old.Save(dir,false)).Length==72 && !old.Same(target),"distinguish legacy and manifest saves");
    var current=Enumerable.Range(0,41).Select(i=>(byte)i).ToArray();
    var next=Game.AirportTransition(current,target);
    Test(next[5]==6 && BitConverter.ToSingle(next,0)>0 && BitConverter.ToInt32(next,36)==5 &&
        next[40]==3 && next[18]==18 && next[19]==19 && next[4]==4 && next[8]==8 &&
        BitConverter.ToInt32(next,28)==target.Left,"native rollover preserves padding and flights remaining");
    Test(Game.AirportTransition(current,old)[40]==40,"legacy rebuild keeps current airport");
    var start=new Scene{Players=1,Plane=1,Progress=fresh,Selected=-1,Offers=3,Passengers=3};
    var after=new Scene{Players=1,Plane=1,Progress=target,Selected=-1,Offers=3,Passengers=3};
    Test(!start.VerifiedRestore(after,target) && !start.VerifiedRestore(after,old),"day 1 passenger count cannot pass day 6 restore");
    after.Passengers=12;
    Test(start.VerifiedRestore(after,target) && start.VerifiedRestore(after,old),"correct day 6 airport");
    after.Transition=true;
    Test(!after.CanSave && !start.VerifiedRestore(after,target),"do not capture a transition");
    after.Transition=false;
    after.Progress=new Career(data,new Airport(airport.Seed,3,12,routes,new[]{10,5,1,11}));
    Test(!start.VerifiedRestore(after,target) && !after.Progress.Same(target),"same cargo count but different cargo rejected");
    var pending=new LoadRequest(path,target);
    File.Copy(after.Progress.Save(dir,false),path,true);
    bool rejected=false;
    try{pending.Verify();}catch(InvalidDataException){rejected=true;}
    Test(rejected,"queue detects replaced manifest");
    var bytes=File.ReadAllBytes(path);bytes[48]^=1;File.WriteAllBytes(path,bytes);
    rejected=false;
    try{Career.Read(path);}catch(InvalidDataException){rejected=true;}
    Test(rejected,"manifest corruption detected");

    // Fixed output of the released v1.2.5 writer for Sample() and the day 6
    // fixture above. A round trip with only the current encoder can miss drift.
    TestV125Save(dir,"TJC1",Sample(),
        "VEpDMTI3NDcyMDI5pAEAAAEAAADcBQAAigIAAAIAAAAAAAAAAgAAALumT3TxMRIh"+
        "UpvBxa8vhYjCLwExka9KpSabH9GOfEML");
    TestV125Save(dir,"TJC2",target,
        "VEpDMjI3NDcyMDI5eAUAAAEAAABqGAAAFywAAAEAAAABAAAABgAAANH7+o0DDAQA"+
        "CgUBDKU4AQADDAAAUnoBAAFVUbVUE/cs9Jgs/Pna8e9077xW+cDpIH4D/x3dplxT");
 }
 static void TestV125Save(string dir,string format,Career expected,string base64){
    var bytes=Convert.FromBase64String(base64);
    string folder=Path.Combine(dir,Path.GetRandomFileName());
    Directory.CreateDirectory(folder);
    string path=Path.Combine(folder,"v1.2.5-"+format+".tjs");
    File.WriteAllBytes(path,bytes);
    var loaded=Career.Read(path);
    Test(loaded.Same(expected),"read v1.2.5 "+format+" progress and manifest");
    var saved=loaded.Save(folder,false);
    Test(File.ReadAllBytes(saved).SequenceEqual(bytes),"preserve v1.2.5 "+format+" bytes");
 }
 static string FakeGame(string root){
    string image=Path.Combine(root,Game.ImageRelative);
    Directory.CreateDirectory(Path.GetDirectoryName(image));
    File.WriteAllText(Path.Combine(root,"TrashJet.exe"),"fixture");
    File.WriteAllText(image,"fixture");
    return root;
 }
 static void TestInstall(string dir){
    string area=Path.Combine(Path.GetDirectoryName(dir),Path.GetRandomFileName().Substring(0,6));
    string steam=Path.Combine(area,"s"),apps=Path.Combine(steam,"steamapps");
    string second=Path.Combine(area,"库 2"),secondApps=Path.Combine(second,"steamapps");
    string demo=FakeGame(Path.Combine(secondApps,"common","Demo"));
    string stale=Path.Combine(area,"old");
    var clients=new[]{null,steam.Replace('\\','/'),steam};
    var installs=new[]{stale,null};
    Test(SteamInstall.Locate(new[]{demo},new string[0])==demo,"registered game directory");
    Directory.CreateDirectory(apps);
    File.WriteAllText(Path.Combine(apps,"libraryfolders.vdf"),
        "\"libraryfolders\"\n{\n\"0\" { \"path\" \""+stale.Replace(@"\",@"\\")+"\" }\n"+
        "\"1\" { \"path\" \""+second.Replace(@"\",@"\\")+"\" }\n}");
    string manifest=Path.Combine(secondApps,"appmanifest_5734740.acf");
    string record="\"AppState\"\n{\n\t\"appid\" \"5734740\"\n\t\"installdir\" \"Demo\"\n}";
    File.WriteAllText(manifest,record);
    Test(SteamInstall.Locate(installs,clients)==demo,"secondary Steam library, escaped slashes, spaces, Unicode, stale registration");
    Test(SteamInstall.InstalledBuild(demo)==null,"missing build stays unknown");
    var realRecord=record.Replace("\"installdir\"","\"StateFlags\" \"4\"\n\"installdir\"").Replace("}",
        "\"SizeOnDisk\" \"1026994213\"\n\"buildid\" \"27809580\"\n\"TargetBuildID\" \"99999999\"\n}");
    File.WriteAllText(manifest,realRecord);
    Test(SteamInstall.Locate(installs,clients)==demo && SteamInstall.InstalledBuild(demo)=="27809580",
        "numeric Steam fields cannot hide the install folder or the active build");
    File.WriteAllText(manifest,realRecord.Replace("27809580","not-a-version"));
    Test(SteamInstall.InstalledBuild(demo)==null,"ignore malformed build number");
    File.WriteAllText(manifest,realRecord.Replace("Demo","Other"));
    Test(SteamInstall.InstalledBuild(demo)==null,"ignore mismatched install folder");
    File.WriteAllText(manifest,record.Replace("5734740","123"));
    Test(SteamInstall.Locate(installs,clients)==null,"ignore wrong Steam app");
    File.WriteAllText(manifest,record.Replace("Demo",@"..\common\Demo"));
    Test(SteamInstall.Locate(installs,clients)==null,"reject non-leaf installdir");
    File.WriteAllText(manifest,record);
    File.WriteAllText(Path.Combine(apps,"libraryfolders.vdf"),"incomplete");
    Directory.CreateDirectory(Path.Combine(steam,"config"));
    File.WriteAllText(Path.Combine(steam,"config","libraryfolders.vdf"),"\"1\" \""+second.Replace('\\','/')+"\"");
    Test(SteamInstall.Locate(installs,clients)==demo,"legacy library record under config");
    File.Delete(Path.Combine(demo,Game.ImageRelative));
    Test(SteamInstall.Locate(installs,clients)==null,"missing shipping image");
    string primary=FakeGame(Path.Combine(apps,"common","Demo"));
    File.WriteAllText(Path.Combine(apps,"appmanifest_5734740.acf"),record);
    Test(SteamInstall.Locate(installs,clients)==primary,"default library without library index");
    Test(SteamInstall.Locate(new[]{null,"",@".\Demo",@"\\invalid\share"},new string[0])==null,"missing or non-local installation");
 }
 static void TestLateStart(string dir){
    const string image=@"\TrashJet\Binaries\Win64\TrashJet-Win64-Shipping.exe";
    Test(Game.IsDemoPath(@"E:\SteamLibrary\steamapps\common\ALL PASSENGERS BUCKLE UP Demo"+image) &&
        Game.IsDemoPath(@"D:\游戏库\试玩"+image.ToLowerInvariant()),"running demo path independent of tool location");
    Test(!Game.IsDemoPath(@"C:\Downloads\TrashJet-Win64-Shipping.exe") &&
        !Game.IsDemoPath(@"D:\Other"+image.Substring(1)) && !Game.IsDemoPath(@"D:\Demo"+image+".old"),
        "reject unrelated image paths");
    var scene=new Scene{Plane=123,Players=2,Online=true,Selected=1,Progress=Sample()};
    for(int phase=0;phase<=5;phase++){
        scene.Phase=phase;
        Test(scene.CanSave && !scene.CanLoad && !scene.AtDesk && scene.SaveHint.Contains("途中档"),
            "mid-flight manual save without airport cache or lobby data, phase "+phase);
    }
    var slot=new SaveSlot(scene.Progress.Save(dir,false,!scene.AtDesk));
    Test(slot.Partial && slot.C.Manifest==null && slot.C.Same(scene.Progress),"cold start partial save round trip");
    scene.Phase=6;Test(!scene.CanSave,"results still blocked");
    scene.Phase=3;scene.Transition=true;Test(!scene.CanSave,"changing scenes still blocked");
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
        TestBuilds(dir);
        TestLogo();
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
        TestLobby(f,pending);
        TestAirport(dir,f);
        TestLateStart(dir);
        TestInstall(dir);
        Test(!pending.Ready(null,null) && !pending.Ready(s,null) && pending.Ready(s,s),"queue waits for stable scene");
        try {pending.Verify();return 5;}catch(InvalidDataException){Test(true,"queued file rechecked");}
        s.Staging=true;Test(!pending.Ready(s,s),"lobby blocked");s.Staging=false;
        s.Players=2;Test(!pending.Ready(s,s),"queue skips other players");
        Test(!s.CanLoad,"offline scene cannot have a second player");
        s.Players=1;s.Selected=1;Test(!s.CanLoad,"selected");
        s.Selected=-1;s.Phase=3;Test(!s.CanLoad,"cruise");
        s.Phase=0;s.Gate=true;Test(!s.CanLoad,"open gate");
        s.Gate=false;s.Progress=c;Test(!s.CanLoad,"nonempty career");
        Test(Game.Link(0x0186000000000001,0x0110000100000001)=="steam://joinlobby/5734740/109775240917155841/76561197960265729","Steam link format");
        if(args.Length==0)return 0;
        using(var g=new Game(int.Parse(args[0]))){
            if(g.Pid.ToString()!=args[0])throw new Exception("wrong pid");
            Scene start=g.Stable();
            Console.WriteLine("Fresh {0}, at desk {1}, online {2}, selected {3}, phase {4}, staging {5}, offers {6}",start.Progress.Fresh,start.AtDesk,start.Online,start.Selected,start.Phase,start.Staging,start.Offers);
            if(args.Length==2){
                Console.WriteLine(start.Progress.Caption);
                if(start.Online){
                    Console.WriteLine("{0} {1}",start.Seats,start.InviteProblem);
                    Test(start.Room!=null && start.Roster!=null,"resolved Steam lobby and host roster");
                    if(start.InviteProblem=="")Test(g.Invite().Length>35,"resolved active Steam lobby locally");
                }
                return 0;
            }
            Test(!start.Online && start.CanLoad,"isolated solo");
            try{g.Invite();return 3;}catch(InvalidOperationException){Test(true,"solo rejected invite");}
            var original=start.Progress.Save(dir,false);
            g.Restore(start,saved);
            Thread.Sleep(1800);
            Scene end=g.Stable();
            Test(end.Passengers==5 && end.Progress.Manifest!=null,"live day 2 rebuilt the airport");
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
