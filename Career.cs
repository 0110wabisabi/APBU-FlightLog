using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Globalization;
using Microsoft.Win32.SafeHandles;

namespace FlightLog {
// The game generates offers, passengers and cargo in one airport pass.
// Store generation inputs and observable results, never actor addresses.
internal sealed class Airport {
    public const int Size=24;
    public readonly int Seed,Map,Passengers;
    readonly int[] Routes,Cargo;
    public int CargoCount {get{return Cargo.Length;}}
    public static int Count(int day){return Math.Min(12,2*day+1);}
    public Airport(int seed,int map,int passengers,int[] routes,int[] cargo){
        if(map<0 || map>6 || passengers<3 || passengers>12 || routes.Length!=3 ||
            routes.Any(x=>x<1 || x>100000) || cargo.Length>4 || cargo.Any(x=>x<0 || x>=15))
            throw new InvalidDataException(Ui.Pick("机场清单无效","Invalid airport manifest"));
        Seed=seed;Map=map;Passengers=passengers;
        Routes=(int[])routes.Clone();Cargo=(int[])cargo.Clone();
    }
    public byte[] Encode(){
        byte[] bytes=new byte[Size];
        BitConverter.GetBytes(Seed).CopyTo(bytes,0);
        bytes[4]=(byte)Map;bytes[5]=(byte)Passengers;bytes[6]=(byte)Cargo.Length;
        for(int i=0;i<Cargo.Length;i++)bytes[8+i]=(byte)Cargo[i];
        Buffer.BlockCopy(Routes,0,bytes,12,12);
        return bytes;
    }
    public static Airport Decode(byte[] file,int offset){
        int[] routes=new int[3];
        Buffer.BlockCopy(file,offset+12,routes,0,12);
        return new Airport(BitConverter.ToInt32(file,offset),file[offset+4],file[offset+5],routes,
            file.Skip(offset+8).Take(file[offset+6]).Select(x=>(int)x).ToArray());
    }
    public bool Same(Airport other){
        return other!=null && Seed==other.Seed && Map==other.Map && Passengers==other.Passengers &&
            Routes.SequenceEqual(other.Routes) && Cargo.SequenceEqual(other.Cargo);
    }
    // UE FRandomStream. At the desk the stream has already advanced. Match
    // the first sky draw AND all three ordered flight seeds before using it.
    static uint Next(uint x){return unchecked(x*196314165u+907633515u);}
    static int Roll(uint x){return 1+(int)((float)(x>>9)*(99999f/8388608f));}
    public int Sky {get{return Roll(Next((uint)Seed));}}
    public static int? StartSeed(int stream,int sky,int[] routes){
        if(routes.Length!=3 || sky<1 || sky>100000)return null;
        uint x=(uint)stream;
        for(int i=0;i<4096;i++){
            uint prior=unchecked((x-907633515u)*0x2356ae1du);
            if(Roll(x)==sky){
                uint step=x;
                int found=0;
                for(int j=0;j<Math.Min(i,512);j++){
                    step=Next(step);
                    if(Roll(step)!=routes[found])continue;
                    found++;
                    if(found==routes.Length)return (int)prior;
                }
            }
            x=prior;
        }
        return null;
    }
}
internal class Career {
    // This tag is part of the TJC1/TJC2 file checksum, independent of the running build.
    const string SaveTag = "27472029";
    public const int Size = 28;
    public readonly byte[] Data;
    public readonly Airport Manifest;
    public bool Same(Career other){
        return Data.SequenceEqual(other.Data) && (Manifest==null?other.Manifest==null:Manifest.Same(other.Manifest));
    }
    public string AirportText {
        get {
            return Manifest==null?String.Format(Ui.Pick("无机场清单 · 按天数重建 {0} 名乘客，货物可能不同。","No manifest · Rebuild {0} passengers. Cargo may differ."),Airport.Count(Day)):
                String.Format(Ui.Pick("机场清单 · 乘客 {0} 人 · 货运委托 {1} 单","Airport · {0} passengers · {1} cargo jobs"),Manifest.Passengers,Manifest.CargoCount);
        }
    }
    public int Int(int off) { return BitConverter.ToInt32(Data,off); }
    public int Day { get { return Int(24); } }
    public int Money { get { return Int(0); } }
    public int Rank { get { return Int(20); } }
    public int Quota { get { return Int(8); } }
    public int Earned { get { return Int(12); } }
    public int Left { get { return Int(16); } }
    public bool Fresh { get { return Day==1 && Money==0 && Rank==0 && Earned==0 && Left==3 && Data[4]==0 && Data[5]==0 && Quota==1500; } }
    public bool Valid {
        get {
            return Day>=1 && Day<=100000 && Rank>=0 && Rank<Day && Left>=1 && Left<=3 &&
                   Quota>=1 && Quota<1000000000 && Math.Abs((long)Money)<1000000000 && Math.Abs((long)Earned)<1000000000;
        }
    }
    public Career(byte[] bytes,Airport manifest=null) {
        if (bytes.Length!=Size) throw new InvalidDataException(Ui.Pick("进度长度错误", "Invalid save length"));
        Data=(byte[])bytes.Clone();
        Data[6]=Data[7]=0; // compiler padding is never taken from a save
        Manifest=manifest;
        if(manifest!=null && manifest.Passengers!=Airport.Count(Day))
            throw new InvalidDataException(Ui.Pick("乘客人数与天数不符","Passenger count does not match the day"));
    }
    public string Caption {
        get {return String.Format(Ui.Pick("第 {0} 天    现金 {1:N0}    配额 {2:N0} / {3:N0}    余 {4} 班", "Day {0}    Cash {1:N0}    Quota {2:N0} / {3:N0}    Flights left {4}"),Day,Money,Earned,Quota,Left);}
    }
    public string Detail {
        get {return String.Format(Ui.Pick("周期 {0}    升级标记 {1}    救援绳 {2}", "Cycle {0}    Upgrades {1}    Rescue lines {2}"),Rank+1,Data[4],Data[5]);}
    }
    byte[] Encode() {
        byte[] body = System.Text.Encoding.ASCII.GetBytes((Manifest==null?"TJC1":"TJC2")+SaveTag).Concat(Data)
            .Concat(Manifest==null?new byte[0]:Manifest.Encode()).ToArray();
        using(var sha=SHA256.Create()) return body.Concat(sha.ComputeHash(body)).ToArray();
    }
    public static Career Read(string path) {
        long length=new FileInfo(path).Length;
        if(length!=72 && length!=72+Airport.Size) throw new InvalidDataException(Ui.Pick("文件大小不符", "Unexpected file size"));
        byte[] file=File.ReadAllBytes(path);
        if(file.Length!=length)throw new InvalidDataException();
        var c=new Career(file.Skip(12).Take(Size).ToArray(),length==72?null:Airport.Decode(file,40));
        if(!c.Valid || !file.SequenceEqual(c.Encode())) throw new InvalidDataException(Ui.Pick("文件损坏或版本不匹配", "Damaged or incompatible save"));
        return c;
    }
    public string Save(string dir,bool auto,bool partial=false) {
        if(!Valid) throw new InvalidDataException(Ui.Pick("这份进度尚未稳定", "Progress is still changing"));
        Directory.CreateDirectory(dir);
        string name=DateTime.Now.ToString("yyyyMMdd-HHmmss-fff",CultureInfo.InvariantCulture)+(partial?"-partial":auto?"-auto":"-manual")+".tjs";
        string path=Path.Combine(dir,name);
        // Keep the suffix that indicates a partial save, even on timestamp collisions.
        if(File.Exists(path) || File.Exists(path+".txt") || File.Exists(path+".tmp"))
            path=Path.Combine(dir,name.Insert(name.LastIndexOf('-'),"-"+Guid.NewGuid().ToString("N").Substring(0,8)));
        string temp=path+".tmp";
        using(var f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
            byte[] bytes=Encode();
            f.Write(bytes,0,bytes.Length); f.Flush(true);
        }
        Read(temp);
        File.Move(temp,path);
        return path;
    }
}
// The Steam lobby can already contain a member whose PlayerState is not in the
// world yet. Never derive Steam availability from the in-world PlayerArray.
internal sealed class Lobby {
    public readonly string Link;
    public readonly int Capacity,Open;
    public readonly bool JoinAllowed,InviteOnly;
    public int Members {get{return Capacity-Open;}}
    // Read from the beginning of FNamedOnlineSession.
    // The Steam callback sets NumOpenPublicConnections to lobby limit minus
    // members (including the host). This demo creates public slots only.
    public Lobby(string link,byte[] room){
        Link=link;
        int total=BitConverter.ToInt32(room,0x30),reserved=BitConverter.ToInt32(room,0x34);
        int open=BitConverter.ToInt32(room,0x114),privateOpen=BitConverter.ToInt32(room,0x110);
        if(total<1 || total>128 || reserved!=0 || privateOpen!=0 || open<0 || open>=total ||
            room[0x38]>1 || room[0x39]>1)
            throw new InvalidOperationException(Ui.Pick("等待 Steam 房间更新。","Waiting for Steam lobby data."));
        Capacity=total;
        Open=open;
        InviteOnly=room[0x38]==0;
        JoinAllowed=room[0x39]!=0;
    }
    public bool Same(Lobby b){
        return b!=null && Link==b.Link && Capacity==b.Capacity && Open==b.Open &&
            JoinAllowed==b.JoinAllowed && InviteOnly==b.InviteOnly;
    }
    public string Problem {
        get {
            if(Open==0)return Ui.Pick("Steam 房间已满，请等好友离开并释放空位。","Steam lobby full. Wait for a free slot.");
            if(!JoinAllowed)return Ui.Pick("房间未开放中途加入。请先在机组大厅组队，再到机场手动读档。","Joining disabled. Gather the crew before starting, then load manually.");
            if(InviteOnly)return Ui.Pick("房间仅限邀请。请用游戏内 INVITE FRIENDS，或在 WHO CAN JOIN 选 FRIENDS ONLY。","Invite only. Use INVITE FRIENDS or select FRIENDS ONLY under WHO CAN JOIN.");
            return "";
        }
    }
}
internal class Scene {
    public long State,World,Plane,Mode;
    public bool Transition,AwaitingAirport;
    public int Passengers;
    public int Players,Phase,Selected,Offers;
    public bool Staging,Fired,Gate,Online;
    public Career Progress;
    public Lobby Room;
    public byte[] Roster;
    public string Seats {
        get {
            if(!Online)return Ui.Pick("单人","Solo");
            string count=Ui.Pick("场内 ","In game ")+Players;
            if(Room==null)return count+Ui.Pick(" · Steam 空位未知"," · Steam slots unknown");
            string seats=(Players==Room.Members?"":count+" · ")+"Steam "+Room.Members+"/"+Room.Capacity+
                Ui.Pick(" · 空位 "," · Free ")+Room.Open;
            if(!Room.JoinAllowed)return seats+Ui.Pick(" · 未开放"," · Closed");
            if(Room.InviteOnly)return seats+Ui.Pick(" · 仅邀请"," · Invite only");
            return seats;
        }
    }
    public string InviteProblem {
        get {
            if(!Online)return Ui.Pick("单人局不能邀请好友，请新建联机房。","Solo session. Host an online game to invite friends.");
            if(Room==null)return Ui.Pick("未能核实 Steam 房间或空位，请稍后重试或用游戏内邀请。","Cannot verify Steam lobby slots. Retry or use the in-game invite.");
            return Room.Problem;
        }
    }
    public bool CrewReady {
        get {return !Online ? Players==1 : Room!=null && Room.Members==Players && Roster!=null && Roster.Length==Players*8;}
    }
    public bool AtDesk { get {return !Transition && Phase==0 && !Staging && !Fired && !Gate && Selected==-1 && Offers>0 && Offers<=12 && Plane!=0 && Players>0 && Progress.Valid;} }
    public bool CanSave {get{return !Transition && !Staging && !Fired && Phase<=5 && Plane!=0 && Players>0 && Progress.Valid;}}
    public bool CanLoad { get {return AtDesk && CrewReady && Progress.Fresh && !AwaitingAirport;} }
    public string SaveHint {
        get {
            if(Staging)return Ui.Pick("请先点击 START FLIGHT 进入机场。","Click START FLIGHT to enter the airport.");
            if(Fired || Phase==7)return Ui.Pick("本局已结束，无法保存。","This run has ended. Saving is unavailable.");
            if(Transition || Phase==6)return Ui.Pick("正在结算或换日，请等机场加载完成。","Wait for results or the airport transition to finish.");
            if(!CanSave)return Ui.Pick("已连接，等待飞机和经营数据就绪。","Connected. Waiting for the plane and progress data.");
            if(!AtDesk)return Ui.Pick("可直接点「保存进度」保存途中档。读档时将从机场重飞本班。","Save progress now. Loading this partial save replays the flight from the airport.");
            return Ui.Pick("可以保存当前机场进度。","Ready to save airport progress.");
        }
    }
    public string LoadHint {
        get {
            if(Staging)return Ui.Pick("可在大厅先邀请好友，点 START FLIGHT 进入机场后由房主手动读档。", "Invite friends here, then START FLIGHT and load manually at the airport.");
            if(!CrewReady)return Ui.Pick("等待 Steam 房间与场内成员同步，先别选航班。", "Waiting for Steam and the game roster to sync. Do not pick a flight.");
            if(Fired || Phase!=0 || Gate || Selected!=-1)return Ui.Pick("请重新开局，在机场选航班之前恢复。", "Start a fresh run and load before selecting a flight.");
            if(!AtDesk)return Ui.Pick("请等待机场和航班列表加载完成。", "Waiting for the airport and flight list.");
            if(!Progress.Fresh)return Ui.Pick("当前已有进度，请另开第 1 天新局再恢复。", "Progress already exists. Start a fresh day 1 run.");
            if(AwaitingAirport)return Ui.Pick("等待核实新局机场和航班列表。","Waiting to verify the new airport and flight list.");
            return Players>1?Ui.Pick("全员请暂停操作，由房主手动读档。","Have everyone pause while the host loads manually."):
                Ui.Pick("可以读档，请先别选航班或邀请好友。", "Ready to load. Wait before picking a flight or inviting friends.");
        }
    }
    public bool SameCrew(Scene b) {
        return b!=null && World==b.World && State==b.State && Mode==b.Mode && Players==b.Players && Online==b.Online &&
            (Room==null?b.Room==null:Room.Same(b.Room)) &&
            (Roster==null?b.Roster==null:b.Roster!=null && Roster.SequenceEqual(b.Roster));
    }
    public bool Same(Scene b) {
        return SameCrew(b) && Plane==b.Plane && Phase==b.Phase &&
            Selected==b.Selected && Staging==b.Staging && Gate==b.Gate && Fired==b.Fired && Offers==b.Offers &&
            Transition==b.Transition && AwaitingAirport==b.AwaitingAirport && Passengers==b.Passengers && Progress.Same(b.Progress);
    }
    public bool VerifiedRestore(Scene after,Career target){
        return SameCrew(after) && Plane==after.Plane && after.AtDesk && after.Passengers==Airport.Count(target.Day) &&
            after.Progress.Data.SequenceEqual(target.Data) && (target.Manifest==null || target.Manifest.Same(after.Progress.Manifest));
    }
}
// A request is held in memory only, for a single confirmed save and a limited time.
internal sealed class LoadRequest {
    public readonly string Path;
    public readonly Career Progress;
    public readonly DateTime Expires;
    public LoadRequest(string path,Career progress) {
        Path=path;Progress=progress;Expires=DateTime.UtcNow.AddMinutes(15);
    }
    public bool Ready(Scene s,Scene previous){
        return DateTime.UtcNow<Expires && s!=null && s.Players==1 && s.CanLoad && s.Same(previous);
    }
    public Career Verify(){
        var c=Career.Read(Path);
        if(!c.Same(Progress))throw new InvalidDataException(Ui.Pick("存档已变更，请重新选择", "Save changed. Select it again."));
        return c;
    }
}
internal sealed class GameNotRunningException : InvalidOperationException {
    public GameNotRunningException():base(Ui.Pick("等待从 Steam 启动 Demo", "Waiting for Steam to launch the demo")){}
}
// Select all image-relative addresses together, before opening a process handle.
// Both builds share the same serialized career and airport layouts.
internal sealed class DemoBuild {
    public readonly string Id,Hash;
    public readonly int Engine,GameState,GameMode,Hud,OnlineSubsystem,Steam,Sessions,SteamId,SessionInfo,Plane;
    DemoBuild(string id,string hash,int engine,int gameState,int gameMode,int hud,
              int onlineSubsystem,int steam,int sessions,int steamId,int sessionInfo,int plane){
        Id=id;Hash=hash;
        Engine=engine;GameState=gameState;GameMode=gameMode;Hud=hud;
        OnlineSubsystem=onlineSubsystem;Steam=steam;Sessions=sessions;SteamId=steamId;SessionInfo=sessionInfo;Plane=plane;
    }
    static readonly DemoBuild[] Supported={
        new DemoBuild("27472029","02EFD8BA20A441A63B78250D552BBC270397A8C71C5A9C895247319E8D5F0406",
            0x9b81b08,0x85f2c68,0x85ee6d8,0x8612820,
            0x9cb9208,0x859c8f0,0x859da00,0x859cd28,0x859cd98,0),
        new DemoBuild("27809580","36F6CCD0096D16670A583C209E329642FBBAC1774858D26D51EEB43B1FAD5C0E",
            0x9b9cb08,0x8608928,0x8604178,0x862a980,
            0x9cd4208,0x85b22b0,0x85b33c0,0x85b26e8,0x85b2758,0x8610cc8)
    };
    public static DemoBuild FromHash(string hash){
        var match=Supported.SingleOrDefault(b=>b.Hash==hash);
        if(match==null)throw new InvalidOperationException(
            Ui.Pick("游戏版本有变化，已停用读写。支持的 Build 为 ", "Incompatible game version. Supported builds ")+
            String.Join(", ",Supported.Select(b=>b.Id)));
        return match;
    }
}
internal sealed class Game : IDisposable {
    // Only the local Steam demo build, never Steam.exe or a network peer.
    readonly DemoBuild build;
    const string Name="TrashJet-Win64-Shipping";
    internal const string ImageRelative=@"TrashJet\Binaries\Win64\"+Name+".exe";
    public readonly string InstallDirectory;
    const int ReadAccess=0x1010, WriteAccess=0x28;
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern SafeProcessHandle OpenProcess(int access,bool inherit,int id);
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool ReadProcessMemory(SafeProcessHandle h,IntPtr at,byte[] b,IntPtr n,out IntPtr read);
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool WriteProcessMemory(SafeProcessHandle h,IntPtr at,byte[] b,IntPtr n,out IntPtr written);
    readonly Process process;
    readonly SafeProcessHandle reader;
    readonly long image;
    public bool Ended {get{return process.HasExited;}}
    public int Pid {get{return process.Id;}}
    public void Dispose(){if(reader!=null)reader.Dispose();process.Dispose();}
    // The extracted tool may be anywhere. Verify the running image, never a
    // different copy located relative to FlightLog.exe.
    internal static bool IsDemoPath(string path){
        return path!=null && path.EndsWith(@"\"+ImageRelative,StringComparison.OrdinalIgnoreCase);
    }
    public Game(int onlyPid=0) {
        var candidates=Process.GetProcessesByName(Name);
        try {
            var matches=candidates.Where(p=>onlyPid==0 || p.Id==onlyPid).ToArray();
            if(matches.Length==0)throw new GameNotRunningException();
            if(matches.Length!=1)throw new InvalidOperationException(Ui.Pick("请只保留一个游戏实例", "Please keep only one game instance open."));
            process=matches[0];
        } finally {
            foreach(var p in candidates)if(p!=process)p.Dispose();
        }
        try {
            var module=process.MainModule;
            if(module==null || !IsDemoPath(module.FileName))
                throw new InvalidOperationException(Ui.Pick("发现同名进程，但游戏目录结构不符","Unexpected game executable location"));
            InstallDirectory=new FileInfo(module.FileName).Directory.Parent.Parent.Parent.FullName;
            using(var f=File.OpenRead(module.FileName))
            using(var sha=SHA256.Create())
                build=DemoBuild.FromHash(BitConverter.ToString(sha.ComputeHash(f)).Replace("-",""));
            image=module.BaseAddress.ToInt64();
            reader=OpenProcess(ReadAccess,false,Pid);
            if(reader.IsInvalid || Ended) throw new InvalidOperationException(Ui.Pick("已找到游戏，无法读取进程，请检查运行权限", "Game found. Check process permissions."));
        } catch(System.ComponentModel.Win32Exception error){
            Dispose();
            throw new InvalidOperationException(Ui.Pick("已找到游戏，无法访问进程。Windows 错误 ", "Game found. Windows access error ")+error.NativeErrorCode,error);
        } catch {Dispose();throw;}
    }
    byte[] Bytes(long at,int n) {
        IntPtr count;
        byte[] b=new byte[n];
        if(at<65536 || at>0x7fffffffffffL-n || !ReadProcessMemory(reader,(IntPtr)at,b,(IntPtr)n,out count) || count.ToInt64()!=n)
            throw new InvalidOperationException(Ui.Pick("等待场景加载完成", "Waiting for the scene to load"));
        return b;
    }
    long Ptr(long a){return BitConverter.ToInt64(Bytes(a,8),0);}
    int Num(long a){return BitConverter.ToInt32(Bytes(a,4),0);}
    long World(){return Ptr(Ptr(Ptr(image+build.Engine)+0xd78)+0x78);}
    internal static bool ValidRoster(long host,byte[] roster){
        if(host==0 || roster.Length%8!=0)return false;
        var seen=new System.Collections.Generic.HashSet<long>();
        for(int i=0;i<roster.Length;i+=8){
            long player=BitConverter.ToInt64(roster,i);
            if(player==0 || !seen.Add(player))return false;
        }
        return seen.Contains(host);
    }
    long LocalPlayerState(long world){
        long local=Ptr(Ptr(Ptr(world+0x228)+0x38));
        return Ptr(Ptr(local+0x30)+0x2b0);
    }
    byte[] ReadRoster(Scene scene){
        long host=LocalPlayerState(scene.World),array=Ptr(scene.State+0x2c0);
        byte[] players=Bytes(array,8*scene.Players);
        if(!ValidRoster(host,players) || Ptr(scene.State+0x2c0)!=array ||
            Num(scene.State+0x2c8)!=scene.Players || LocalPlayerState(scene.World)!=host)return null;
        return players;
    }
    // Read the current roster only, and exclude the local controller's PlayerState.
    public string Crew(Scene scene){
        if(!scene.Online || scene.Players<=1 || scene.Players>128)return "";
        if(World()!=scene.World || Ptr(scene.World+0x1b0)!=scene.State)return "";
        long host=LocalPlayerState(scene.World);
        long array=Ptr(scene.State+0x2c0);
        if(host==0 || Num(scene.State+0x2c8)!=scene.Players)return "";
        byte[] players=Bytes(array,8*scene.Players);
        if(scene.Roster!=null && !scene.Roster.SequenceEqual(players))return "";
        string crew=ReadCrew(host,players,Bytes);
        if(World()!=scene.World || Ptr(scene.World+0x1b0)!=scene.State || Ptr(scene.State+0x2c0)!=array ||
            Num(scene.State+0x2c8)!=scene.Players || !Bytes(array,players.Length).SequenceEqual(players))return "";
        return crew;
    }
    internal static string ReadCrew(long host,byte[] players,Func<long,int,byte[]> read){
        var names=new System.Collections.Generic.List<string>();
        bool foundHost=false;
        var type=read(host,8);
        for(int i=0;i<players.Length;i+=8){
            long player=BitConverter.ToInt64(players,i);
            if(player==host){foundHost=true;continue;}
            if(player==0 || !read(player,8).SequenceEqual(type))continue;
            byte[] field=read(player+0x340,16);
            int length=BitConverter.ToInt32(field,8);
            if(length<2 || length>256 || length>BitConverter.ToInt32(field,12))continue;
            byte[] value=read(BitConverter.ToInt64(field,0),length*2);
            if(value[value.Length-1]!=0 || value[value.Length-2]!=0)continue;
            string name=System.Text.Encoding.Unicode.GetString(value,0,value.Length-2).Trim();
            if(name.Length>0 && !name.Any(char.IsControl))names.Add(name);
        }
        return foundHost?String.Join("、",names):"";
    }
    // The exact build is checked above. Only inspect the local player's HUD.
    public bool ChatReady(Scene scene, bool open){
        if(scene==null || scene.World!=World() || Ptr(scene.World+0x1b0)!=scene.State)return false;
        long instance=Ptr(scene.World+0x228);
        long local=Ptr(Ptr(instance+0x38));
        long controller=Ptr(local+0x30);
        long hud=Ptr(controller+0x358);
        if(Ptr(hud)!=image+build.Hud || Ptr(hud+0x2a8)!=controller)return false;
        return Bytes(hud+0x5e0,1)[0]==(open?1:0) && (Ptr(hud+0x610)!=0)==open &&
            Bytes(hud+0x6bc,1)[0]==0 && Bytes(hud+0x688,1)[0]==0;
    }
    Airport lastAirport;
    long airportState;
    int airportDay;
    Airport ReadAirport(Scene s,byte[] state){
        int sky=BitConverter.ToInt32(state,0x38);
        if(!s.AtDesk){
            return lastAirport!=null && s.State==airportState && s.Progress.Day==airportDay &&
                lastAirport.Sky==sky?lastAirport:null;
        }
        if(s.Offers!=3 || s.Passengers!=Airport.Count(s.Progress.Day))return null;
        long offers=BitConverter.ToInt64(state,0x40);
        var routes=new int[3];
        for(int i=0;i<3;i++)routes[i]=Num(offers+i*72+16);
        int? seed=Airport.StartSeed(Num(s.Mode+0x3c4),sky,routes);
        int jobs=Num(s.Mode+0x3a8);
        if(!seed.HasValue || jobs<0 || jobs>4)return null;
        long list=Ptr(s.Mode+0x3a0);
        var cargo=new int[jobs];
        for(int i=0;i<jobs;i++)cargo[i]=Num(list+i*40);
        if(Ptr(s.State+0x340)!=offers || Ptr(s.Mode+0x3a0)!=list || Num(s.Mode+0x3a8)!=jobs)return null;
        return new Airport(seed.Value,state[0x34],s.Passengers,routes,cargo);
    }
    public Scene Snapshot(){
        long world=World(), mode=Ptr(world+0x1a8), state=Ptr(world+0x1b0);
        if(state==0 || Ptr(state)!=image+build.GameState) throw new InvalidOperationException(Ui.Pick("等待进入单人或房主房间", "Waiting for a solo or hosted session"));
        if(mode==0 || Ptr(mode)!=image+build.GameMode || Ptr(mode+0x308)!=state || Ptr(state+0x2b0)!=mode || Bytes(state+0x168,1)[0]!=3)
            throw new InvalidOperationException(Ui.Pick("联机请由房主运行工具保存或读档","Only the host can save or load online"));
        byte[] b=Bytes(state+0x300,0x108);
        int phase=b[0x11],players=Num(state+0x2c8);
        if(phase>7 || players<1 || players>128 || world!=World() || Ptr(world+0x1b0)!=state)
            throw new InvalidOperationException(Ui.Pick("游戏场景切换中", "Changing scenes"));
        var scene=new Scene{State=state,World=world,Mode=mode,Plane=BitConverter.ToInt64(b,0x100),
            Transition=Bytes(mode+0x340,1)[0]!=0 || BitConverter.ToInt32(b,12)!=0,Passengers=Num(mode+0x3b8),
            Progress=new Career(b.Skip(0x18).Take(Career.Size).ToArray()),Players=players,
            Staging=b[4]!=0,Phase=phase,Fired=b[0xc9]!=0,Gate=b[0xe4]!=0 || b[0xe5]!=0,
            Offers=BitConverter.ToInt32(b,0x48),Selected=BitConverter.ToInt32(b,0x50),Online=Ptr(world+0x38)!=0};
        if(scene.CanSave){
            var airport=ReadAirport(scene,b);
            if(scene.AtDesk){
                lastAirport=airport;airportState=state;airportDay=scene.Progress.Day;
            }
            if(airport!=null)scene.Progress=new Career(scene.Progress.Data,airport);
        }
        // On the new build, wait for the day-one plane and generation inputs
        // before consuming a queued load. The target save may still be TJC1.
        if(build.Plane!=0 && scene.AtDesk && scene.Progress.Fresh)
            scene.AwaitingAirport=scene.Progress.Manifest==null || Ptr(scene.Plane)!=image+build.Plane;
        if(scene.Online){
            // A missing lobby must not disable manual progress saves.
            try{scene.Roster=ReadRoster(scene);}catch(InvalidOperationException){}
            try{scene.Room=ReadLobby();}catch(InvalidOperationException){}catch(InvalidDataException){}
            if(world!=World() || Ptr(world+0x1b0)!=state || Num(state+0x2c8)!=players || Ptr(world+0x38)==0)
                throw new InvalidOperationException(Ui.Pick("房间切换中","Changing rooms"));
        }
        return scene;
    }
    public Scene Stable(){
        Scene a=Snapshot();
        Thread.Sleep(120);
        if(!a.Same(Snapshot()))throw new InvalidOperationException(Ui.Pick("进度正在变化，请稍后再试", "Progress is changing. Try again shortly."));
        return a;
    }
    static void Write(SafeProcessHandle writer,long at,byte[] target){
        IntPtr done;
        if(!WriteProcessMemory(writer,(IntPtr)at,target,(IntPtr)target.Length,out done) || done.ToInt64()!=target.Length)
            throw new InvalidOperationException(Ui.Pick("进度写入失败，请退出本局重新开房", "Restore failed. Please restart the session."));
    }
    // The normal end-of-day timer advances the day once, clears the previous
    // airport and generates the new one on the game's own thread. Left > 0
    // skips quota settlement. Preserve unrelated fields and compiler padding.
    internal static byte[] AirportTransition(byte[] current,Career c){
        var next=(byte[])current.Clone();
        BitConverter.GetBytes(0.001f).CopyTo(next,0);
        next[5]=6;
        c.Data.CopyTo(next,12);
        next[18]=current[18];next[19]=current[19];
        BitConverter.GetBytes(c.Day-1).CopyTo(next,36);
        if(c.Manifest!=null)next[40]=(byte)c.Manifest.Map;
        return next;
    }
    public Scene Restore(Scene before,Career c){
        if(!before.CanLoad || !c.Valid || Ended)throw new InvalidOperationException(Ui.Pick("需在新局第 1 天机场，等待成员稳定且尚未选航班", "Wait for a stable crew at a fresh day 1 airport before picking a flight."));
        using(var writer=OpenProcess(WriteAccess,false,Pid)){
            if(writer.IsInvalid)throw new InvalidOperationException(Ui.Pick("游戏拒绝写入", "Game denied the restore"));
            long at=before.State+0x30c;
            if(Ended || !before.Same(Stable())) throw new InvalidOperationException(Ui.Pick("房间、成员或进度已变更，已取消读档", "Room, crew or progress changed. Restore cancelled."));
            byte[] old=Bytes(at,41);
            if(old[5]!=0 || BitConverter.ToInt32(old,0)!=0 || !new Career(old.Skip(12).Take(Career.Size).ToArray()).Fresh)
                throw new InvalidOperationException(Ui.Pick("机场已变化，已取消读档","Airport changed. Restore cancelled."));
            var target=AirportTransition(old,c);
            if(c.Manifest!=null)Write(writer,before.Mode+0x3c4,BitConverter.GetBytes(c.Manifest.Seed));
            Write(writer,at,target);
        }
        var wait=Stopwatch.StartNew();
        Scene previous=null;
        while(wait.ElapsedMilliseconds<8000 && !Ended){
            Thread.Sleep(120);
            Scene after;
            try{after=Snapshot();}
            catch(InvalidOperationException){previous=null;continue;}
            if(!before.SameCrew(after))break;
            if(before.VerifiedRestore(after,c) && after.Same(previous))return after;
            previous=after;
        }
        throw new InvalidOperationException(Ui.Pick("已写入，但未能核对机场、乘客、货物和进度，请退出本局并重开", "Airport, passengers, cargo or progress could not be verified. Restart the session."));
    }
    static void Check(long actual,long expected) {
        if(actual!=expected) throw new InvalidOperationException(Ui.Pick("尚未识别 Steam 房间，请用原版邀请", "Lobby unavailable. Use the in-game invite."));
    }
    public static string Link(long lobby,long owner){
        if((lobby>>32)!=0x01860000 || (uint)lobby==0 || (owner>>32)!=0x01100001 || (uint)owner==0)
            throw new InvalidDataException(Ui.Pick("未识别有效的房间号或房主", "Invalid lobby or host ID"));
        return "steam://joinlobby/5734740/"+lobby+"/"+owner;
    }
    long SteamID(long id){Check(Ptr(id),image+build.SteamId);return Ptr(id+0x10);}
    Lobby ReadLobby(){
        long oss=Ptr(image+build.OnlineSubsystem);
        Check(Ptr(oss),image+build.Steam);
        long sessions=Ptr(oss+0xf8);
        Check(Ptr(sessions),image+build.Sessions);
        Check(Num(sessions+0x2b8),1);
        long room=Ptr(sessions+0x2b0), info=Ptr(room+0x100);
        Check(Ptr(info),image+build.SessionInfo);
        Check(Num(info+8),1);
        long owner=SteamID(Ptr(room+8)),lobby=SteamID(Ptr(info+0x30));
        Check(SteamID(Ptr(room+0x128)),owner);
        var result=new Lobby(Link(lobby,owner),Bytes(room,0x118));
        Check(Num(sessions+0x2b8),1);
        Check(Ptr(sessions+0x2b0),room);
        Check(Ptr(room+0x100),info);
        Check(SteamID(Ptr(info+0x30)),lobby);
        Check(SteamID(Ptr(room+8)),owner);
        return result;
    }
    public string Invite(){
        Scene s=Snapshot();
        if(s.InviteProblem.Length>0)throw new InvalidOperationException(s.InviteProblem);
        if(!s.SameCrew(Snapshot()))throw new InvalidOperationException(Ui.Pick("房间或成员正在变更，请重新复制。","Room or crew changing. Copy again."));
        return s.Room.Link;
    }
}
}
