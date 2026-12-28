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
internal class Career {
    public const string Build = "27472029";
    public const int Size = 28;
    public readonly byte[] Data;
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
    public Career(byte[] bytes) {
        if (bytes.Length!=Size) throw new InvalidDataException(Ui.Pick("进度长度错误", "Invalid save length"));
        Data=(byte[])bytes.Clone();
        Data[6]=Data[7]=0; // compiler padding is never taken from a save
    }
    public string Caption {
        get {return String.Format(Ui.Pick("第 {0} 天    现金 {1:N0}    配额 {2:N0} / {3:N0}    余 {4} 班", "Day {0}    Cash {1:N0}    Quota {2:N0} / {3:N0}    Flights left {4}"),Day,Money,Earned,Quota,Left);}
    }
    public string Detail {
        get {return String.Format(Ui.Pick("周期 {0}    升级标记 {1}    救援绳 {2}", "Cycle {0}    Upgrades {1}    Rescue lines {2}"),Rank+1,Data[4],Data[5]);}
    }
    static byte[] Encode(byte[] b) {
        byte[] body = System.Text.Encoding.ASCII.GetBytes("TJC1"+Build).Concat(b).ToArray();
        using(var sha=SHA256.Create()) return body.Concat(sha.ComputeHash(body)).ToArray();
    }
    public static Career Read(string path) {
        if(new FileInfo(path).Length!=72) throw new InvalidDataException(Ui.Pick("文件大小不符", "Unexpected file size"));
        byte[] file=File.ReadAllBytes(path);
        var c=new Career(file.Skip(12).Take(Size).ToArray());
        if(!c.Valid || !file.SequenceEqual(Encode(c.Data))) throw new InvalidDataException(Ui.Pick("文件损坏或版本不匹配", "Damaged or incompatible save"));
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
            byte[] bytes=Encode(Data);
            f.Write(bytes,0,bytes.Length); f.Flush(true);
        }
        Read(temp);
        File.Move(temp,path);
        return path;
    }
}
internal class Scene {
    public long State,World,Plane;
    public int Players,Phase,Selected,Offers;
    public bool Staging,Fired,Gate,Online;
    public Career Progress;
    public bool AtDesk { get {return Phase==0 && !Staging && !Fired && !Gate && Selected==-1 && Offers>0 && Offers<=12 && Plane!=0 && Players>0 && Progress.Valid;} }
    public bool CanSave {get{return AtDesk || (!Staging && !Fired && Phase<=5 && Plane!=0 && Players>0 && Progress.Valid);}}
    public bool CanLoad { get {return AtDesk && Players==1 && Progress.Fresh;} }
    public string LoadHint {
        get {
            if(Players>1)return Ui.Pick("请先独自开房，读档成功后再邀请好友。", "Start alone. Invite friends after loading.");
            if(Staging)return Ui.Pick("请点击 START FLIGHT 独自进入机场，先别选航班。", "Click START FLIGHT alone, then wait at the airport.");
            if(Fired || Phase!=0 || Gate || Selected!=-1)return Ui.Pick("请重新开局，在机场选航班之前恢复。", "Start a fresh run and load before selecting a flight.");
            if(!AtDesk)return Ui.Pick("请等待机场和航班列表加载完成。", "Waiting for the airport and flight list.");
            if(!Progress.Fresh)return Ui.Pick("当前已有进度，请另开第 1 天新局再恢复。", "Progress already exists. Start a fresh day 1 run.");
            return Ui.Pick("可以读档，请先别选航班或邀请好友。", "Ready to load. Wait before picking a flight or inviting friends.");
        }
    }
    public bool Same(Scene b) {
        return b!=null && World==b.World && State==b.State && Plane==b.Plane && Players==b.Players && Phase==b.Phase &&
            Selected==b.Selected && Staging==b.Staging && Gate==b.Gate && Fired==b.Fired && Offers==b.Offers &&
            Online==b.Online && Progress.Data.SequenceEqual(b.Progress.Data);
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
        return DateTime.UtcNow<Expires && s!=null && s.CanLoad && s.Same(previous);
    }
    public Career Verify(){
        var c=Career.Read(Path);
        if(!c.Data.SequenceEqual(Progress.Data))throw new InvalidDataException(Ui.Pick("存档已变更，请重新选择", "Save changed. Select it again."));
        return c;
    }
}
internal sealed class Game : IDisposable {
    // Only the local Steam demo build, never Steam.exe or a network peer.
    const string Hash="02EFD8BA20A441A63B78250D552BBC270397A8C71C5A9C895247319E8D5F0406";
    const string Name="TrashJet-Win64-Shipping";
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
    public Game(string root,int onlyPid=0) {
        string wanted=Path.GetFullPath(Path.Combine(root,@"TrashJet\Binaries\Win64\"+Name+".exe"));
        foreach(Process p in Process.GetProcessesByName(Name)){
            try {
                if(onlyPid!=0 && p.Id!=onlyPid) continue;
                if(!String.Equals(p.MainModule.FileName,wanted,StringComparison.OrdinalIgnoreCase)) continue;
                if(process!=null) {process.Dispose(); throw new InvalidOperationException(Ui.Pick("请只保留一个游戏实例", "Please keep only one game instance open."));}
                process=p;
            } finally {if(process!=p)p.Dispose();}
        }
        if(process==null) throw new InvalidOperationException(Ui.Pick("等待从 Steam 启动 Demo", "Waiting for Steam to launch the demo"));
        try {
            using(var f=File.OpenRead(wanted))
            using(var sha=SHA256.Create())
                if(BitConverter.ToString(sha.ComputeHash(f)).Replace("-","")!=Hash)
                    throw new InvalidOperationException(Ui.Pick("游戏版本有变化，已停用读写。仅支持 Build ", "Incompatible game version. Supported build ")+Career.Build);
            image=process.MainModule.BaseAddress.ToInt64();
            reader=OpenProcess(ReadAccess,false,Pid);
            if(reader.IsInvalid || Ended) throw new InvalidOperationException(Ui.Pick("无法读取当前游戏实例", "Cannot read this game instance"));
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
    long World(){return Ptr(Ptr(Ptr(image+0x9b81b08)+0xd78)+0x78);}
    // Read the current roster only, and exclude the local controller's PlayerState.
    public string Crew(Scene scene){
        if(!scene.Online || scene.Players<=1 || scene.Players>128)return "";
        if(World()!=scene.World || Ptr(scene.World+0x1b0)!=scene.State)return "";
        long local=Ptr(Ptr(Ptr(scene.World+0x228)+0x38));
        long host=Ptr(Ptr(local+0x30)+0x2b0);
        long array=Ptr(scene.State+0x2c0);
        if(host==0 || Num(scene.State+0x2c8)!=scene.Players)return "";
        byte[] players=Bytes(array,8*scene.Players);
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
        if(Ptr(hud)!=image+0x8612820 || Ptr(hud+0x2a8)!=controller)return false;
        return Bytes(hud+0x5e0,1)[0]==(open?1:0) && (Ptr(hud+0x610)!=0)==open &&
            Bytes(hud+0x6bc,1)[0]==0 && Bytes(hud+0x688,1)[0]==0;
    }
    public Scene Snapshot(){
        long world=World(), mode=Ptr(world+0x1a8), state=Ptr(world+0x1b0);
        if(state==0 || Ptr(state)!=image+0x85f2c68) throw new InvalidOperationException(Ui.Pick("等待进入单人或房主房间", "Waiting for a solo or hosted session"));
        if(mode==0 || Ptr(mode)!=image+0x85ee6d8 || Ptr(mode+0x308)!=state || Ptr(state+0x2b0)!=mode || Bytes(state+0x168,1)[0]!=3)
            throw new InvalidOperationException(Ui.Pick("仅支持单人或房主。非房主不写入进度", "Only a solo player or host can restore a save"));
        byte[] b=Bytes(state+0x300,0x108);
        int phase=b[0x11],players=Num(state+0x2c8);
        if(phase>7 || players<1 || players>128 || world!=World() || Ptr(world+0x1b0)!=state)
            throw new InvalidOperationException(Ui.Pick("游戏场景切换中", "Changing scenes"));
        return new Scene{State=state,World=world,Plane=BitConverter.ToInt64(b,0x100),
            Progress=new Career(b.Skip(0x18).Take(Career.Size).ToArray()),Players=players,
            Staging=b[4]!=0,Phase=phase,Fired=b[0xc9]!=0,Gate=b[0xe4]!=0 || b[0xe5]!=0,
            Offers=BitConverter.ToInt32(b,0x48),Selected=BitConverter.ToInt32(b,0x50),Online=Ptr(world+0x38)!=0};
    }
    public Scene Stable(){
        Scene a=Snapshot();
        Thread.Sleep(120);
        if(!a.Same(Snapshot()))throw new InvalidOperationException(Ui.Pick("进度正在变化，请稍后再试", "Progress is changing. Try again shortly."));
        return a;
    }
    public void Restore(Scene before,Career c){
        if(!before.CanLoad || !c.Valid || Ended)throw new InvalidOperationException(Ui.Pick("需房主独自在新局第 1 天，进入机场且尚未选航班", "Start alone on day 1 and wait before choosing a flight."));
        using(var writer=OpenProcess(WriteAccess,false,Pid)){
            if(writer.IsInvalid)throw new InvalidOperationException(Ui.Pick("游戏拒绝写入", "Game denied the restore"));
            long at=before.State+0x318;
            byte[] target=(byte[])c.Data.Clone(),old=Bytes(at,Career.Size);
            target[6]=old[6]; target[7]=old[7];
            if(Ended || !before.Same(Stable())) throw new InvalidOperationException(Ui.Pick("现场已变更，已取消读档", "Scene changed. Restore cancelled."));
            IntPtr done;
            if(!WriteProcessMemory(writer,(IntPtr)at,target,(IntPtr)target.Length,out done) || done.ToInt64()!=target.Length)
                throw new InvalidOperationException(Ui.Pick("进度写入失败，请退出本局重新开房", "Restore failed. Please restart the session."));
        }
        Thread.Sleep(350);
        Scene after=Stable();
        if(after.State!=before.State || !after.AtDesk || !after.Progress.Data.SequenceEqual(c.Data))
            throw new InvalidOperationException(Ui.Pick("未能验证读档，请退出本局并重开", "Restore could not be verified. Restart the session."));
    }
    static void Check(long actual,long expected) {
        if(actual!=expected) throw new InvalidOperationException(Ui.Pick("尚未识别 Steam 房间，请用原版邀请", "Lobby unavailable. Use the in-game invite."));
    }
    public static string Link(long lobby,long owner){
        if((lobby>>32)!=0x01860000 || (uint)lobby==0 || (owner>>32)!=0x01100001 || (uint)owner==0)
            throw new InvalidDataException(Ui.Pick("未识别有效的房间号或房主", "Invalid lobby or host ID"));
        return "steam://joinlobby/5734740/"+lobby+"/"+owner;
    }
    long SteamID(long id){Check(Ptr(id),image+0x859cd28);return Ptr(id+0x10);}
    public string Invite(){int ignored;return Invite(out ignored);}
    public string Invite(out int capacity){
        Scene s=Snapshot();
        if(!s.Online)throw new InvalidOperationException(Ui.Pick("当前为单人或离线，请从主菜单创建联机房间", "Create an online lobby from the main menu."));
        long oss=Ptr(image+0x9cb9208);
        Check(Ptr(oss),image+0x859c8f0);
        long sessions=Ptr(oss+0xf8);
        Check(Ptr(sessions),image+0x859da00);
        Check(Num(sessions+0x2b8),1);
        long room=Ptr(sessions+0x2b0), info=Ptr(room+0x100);
        Check(Ptr(info),image+0x859cd98);
        Check(Num(info+8),1);
        long owner=SteamID(Ptr(room+8)),lobby=SteamID(Ptr(info+0x30));
        Check(SteamID(Ptr(room+0x128)),owner);
        capacity=Num(room+0x30)+Num(room+0x34);
        if(capacity<1 || capacity>128)capacity=0;
        Check(Ptr(sessions+0x2b0),room);
        Check(Ptr(room+0x100),info);
        Check(Snapshot().State,s.State);
        return Link(lobby,owner);
    }
}
}
