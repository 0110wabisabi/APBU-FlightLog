using System;
using System.IO;
using System.Text;

namespace FlightLog {
internal sealed class Journal {
    public string Friends = "";
    public string Memo = "";
    public bool Damaged;
    static readonly Encoding Utf8 = new UTF8Encoding(false,true);

    // One UTF-8 companion file per save. The first line holds the crew.
    public static Journal Read(string save) {
        string path=save+".txt";
        try {
            if(!File.Exists(path))return new Journal();
            if(new FileInfo(path).Length>128*1024)throw new InvalidDataException();
            using(var file=new StreamReader(path,Utf8)) {
                string friends=file.ReadLine()??"";
                string memo=file.ReadToEnd().Replace("\r\n","\n").Replace("\n","\r\n");
                if(friends.Contains("\0") || memo.Contains("\0"))throw new InvalidDataException();
                return new Journal { Friends=friends, Memo=memo };
            }
        } catch(IOException) {}
          catch(UnauthorizedAccessException) {}
          catch(InvalidDataException) {}
          catch(DecoderFallbackException) {}
        return new Journal { Damaged=true };
    }

    public void Write(string save) {
        if(Damaged || !File.Exists(save))throw new IOException(Ui.Pick("请检查存档和备注文件。","Check the save and its notes file."));
        string path=save+".txt";
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try {
            File.WriteAllText(temp,Friends.Replace('\n',' ').Replace('\r',' ')+"\r\n"+Memo,Utf8);
            if(File.Exists(path))File.Replace(temp,path,null);
            else File.Move(temp,path);
        } finally { if(File.Exists(temp))File.Delete(temp); }
    }
}
}
