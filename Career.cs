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
        if (bytes.Length!=Size) throw new InvalidDataException("进度长度错误");
        Data=(byte[])bytes.Clone();
        Data[6]=Data[7]=0; // compiler padding is never taken from a save
    }
    public string Caption {
        get {return String.Format("第 {0} 天    现金 {1:N0}    配额 {2:N0} / {3:N0}    余 {4} 班",Day,Money,Earned,Quota,Left);}
    }
    public string Detail {
        get {return String.Format("周期 {0}    升级标记 {1}    救援绳 {2}",Rank+1,Data[4],Data[5]);}
    }
    static byte[] Encode(byte[] b) {
        byte[] body = System.Text.Encoding.ASCII.GetBytes("TJC1"+Build).Concat(b).ToArray();
        using(var sha=SHA256.Create()) return body.Concat(sha.ComputeHash(body)).ToArray();
    }
    public static Career Read(string path) {
        if(new FileInfo(path).Length!=72) throw new InvalidDataException("文件大小不符");
        byte[] file=File.ReadAllBytes(path);
        var c=new Career(file.Skip(12).Take(Size).ToArray());
        if(!c.Valid || !file.SequenceEqual(Encode(c.Data))) throw new InvalidDataException("文件损坏或版本不匹配");
        return c;
    }
    public string Save(string dir,bool auto,bool partial=false) {
        if(!Valid) throw new InvalidDataException("这份进度尚未稳定");
        Directory.CreateDirectory(dir);
        string name=DateTime.Now.ToString("yyyyMMdd-HHmmss-fff",CultureInfo.InvariantCulture)+(partial?"-partial":auto?"-auto":"-manual")+".tjs";
        string path=Path.Combine(dir,name), temp=path+".tmp";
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
            if(Players>1)return "请先独自开房，读档成功后再邀请好友。";
            if(Staging)return "请点击 START FLIGHT 独自进入机场，先别选航班。";
            if(Fired || Phase!=0 || Gate || Selected!=-1)return "请重新开局，在机场选航班之前恢复。";
            if(!AtDesk)return "请等待机场和航班列表加载完成。";
            if(!Progress.Fresh)return "当前已有进度，请另开第 1 天新局再恢复。";
            return "可以读档，请先别选航班或邀请好友。";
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
        if(!c.Data.SequenceEqual(Progress.Data))throw new InvalidDataException("存档已变更，请重新选择");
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
                if(process!=null) {process.Dispose(); throw new InvalidOperationException("请只保留一个游戏实例");}
                process=p;
            } finally {if(process!=p)p.Dispose();}
        }
        if(process==null) throw new InvalidOperationException("等待从 Steam 启动 Demo");
        try {
            using(var f=File.OpenRead(wanted))
            using(var sha=SHA256.Create())
                if(BitConverter.ToString(sha.ComputeHash(f)).Replace("-","")!=Hash)
                    throw new InvalidOperationException("游戏版本有变化，已停用读写。仅支持 Build "+Career.Build);
            image=process.MainModule.BaseAddress.ToInt64();
            reader=OpenProcess(ReadAccess,false,Pid);
            if(reader.IsInvalid || Ended) throw new InvalidOperationException("无法读取当前游戏实例");
        } catch {Dispose();throw;}
    }
    byte[] Bytes(long at,int n) {
        IntPtr count;
        byte[] b=new byte[n];
        if(at<65536 || at>0x7fffffffffffL-n || !ReadProcessMemory(reader,(IntPtr)at,b,(IntPtr)n,out count) || count.ToInt64()!=n)
            throw new InvalidOperationException("等待场景加载完成");
        return b;
    }
    long Ptr(long a){return BitConverter.ToInt64(Bytes(a,8),0);}
    int Num(long a){return BitConverter.ToInt32(Bytes(a,4),0);}
    long World(){return Ptr(Ptr(Ptr(image+0x9b81b08)+0xd78)+0x78);}
    public Scene Snapshot(){
        long world=World(), mode=Ptr(world+0x1a8), state=Ptr(world+0x1b0);
        if(state==0 || Ptr(state)!=image+0x85f2c68) throw new InvalidOperationException("等待进入单人或房主房间");
        if(mode==0 || Ptr(mode)!=image+0x85ee6d8 || Ptr(mode+0x308)!=state || Ptr(state+0x2b0)!=mode || Bytes(state+0x168,1)[0]!=3)
            throw new InvalidOperationException("仅支持单人或房主。非房主不写入进度");
        byte[] b=Bytes(state+0x300,0x108);
        int phase=b[0x11],players=Num(state+0x2c8);
        if(phase>7 || players<1 || players>128 || world!=World() || Ptr(world+0x1b0)!=state)
            throw new InvalidOperationException("游戏场景切换中");
        return new Scene{State=state,World=world,Plane=BitConverter.ToInt64(b,0x100),
            Progress=new Career(b.Skip(0x18).Take(Career.Size).ToArray()),Players=players,
            Staging=b[4]!=0,Phase=phase,Fired=b[0xc9]!=0,Gate=b[0xe4]!=0 || b[0xe5]!=0,
            Offers=BitConverter.ToInt32(b,0x48),Selected=BitConverter.ToInt32(b,0x50),Online=Ptr(world+0x38)!=0};
    }
    public Scene Stable(){
        Scene a=Snapshot();
        Thread.Sleep(120);
        if(!a.Same(Snapshot()))throw new InvalidOperationException("进度正在变化，请稍后再试");
        return a;
    }
    public void Restore(Scene before,Career c){
        if(!before.CanLoad || !c.Valid || Ended)throw new InvalidOperationException("需房主独自在新局第 1 天，进入机场且尚未选航班");
        using(var writer=OpenProcess(WriteAccess,false,Pid)){
            if(writer.IsInvalid)throw new InvalidOperationException("游戏拒绝写入");
            long at=before.State+0x318;
            byte[] target=(byte[])c.Data.Clone(),old=Bytes(at,Career.Size);
            target[6]=old[6]; target[7]=old[7];
            if(Ended || !before.Same(Stable())) throw new InvalidOperationException("现场已变更，已取消读档");
            IntPtr done;
            if(!WriteProcessMemory(writer,(IntPtr)at,target,(IntPtr)target.Length,out done) || done.ToInt64()!=target.Length)
                throw new InvalidOperationException("进度写入失败，请退出本局重新开房");
        }
        Thread.Sleep(350);
        Scene after=Stable();
        if(after.State!=before.State || !after.AtDesk || !after.Progress.Data.SequenceEqual(c.Data))
            throw new InvalidOperationException("未能验证读档，请退出本局并重开");
    }
    static void Check(long actual,long expected) {
        if(actual!=expected) throw new InvalidOperationException("尚未识别 Steam 房间，请用原版邀请");
    }
    public static string Link(long lobby,long owner){
        if((lobby>>32)!=0x01860000 || (uint)lobby==0 || (owner>>32)!=0x01100001 || (uint)owner==0)
            throw new InvalidDataException("未识别有效的房间号或房主");
        return "steam://joinlobby/5734740/"+lobby+"/"+owner;
    }
    long SteamID(long id){Check(Ptr(id),image+0x859cd28);return Ptr(id+0x10);}
    public string Invite(){int ignored;return Invite(out ignored);}
    public string Invite(out int capacity){
        Scene s=Snapshot();
        if(!s.Online)throw new InvalidOperationException("当前为单人或离线，请从主菜单创建联机房间");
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
