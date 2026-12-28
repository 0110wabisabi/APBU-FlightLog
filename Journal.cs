using System;
using System.IO;
using System.Text;

namespace FlightLog {
internal sealed class Journal {
    const string TitlePrefix="\tFlightLog/2\t";
    public string Title = "";
    public string Friends = "";
    public string Memo = "";
    public bool Damaged;
    static readonly Encoding Utf8 = new UTF8Encoding(false,true);

    // One UTF-8 companion file per save. Untitled v1.3 files start with the crew line.
    public static Journal Read(string save) {
        string path=save+".txt";
        try {
            if(!File.Exists(path))return new Journal();
            if(new FileInfo(path).Length>128*1024)throw new InvalidDataException();
            using(var file=new StreamReader(path,Utf8)) {
                string friends=file.ReadLine()??"";
                string title="";
                if(friends.StartsWith(TitlePrefix,StringComparison.Ordinal)){
                    title=friends.Substring(TitlePrefix.Length);
                    friends=file.ReadLine();
                    if(friends==null || title.Contains("\0"))throw new InvalidDataException();
                }
                string memo=file.ReadToEnd().Replace("\r\n","\n").Replace("\n","\r\n");
                if(friends.Contains("\0") || memo.Contains("\0"))throw new InvalidDataException();
                return new Journal { Title=title, Friends=friends, Memo=memo };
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
        string temp=Path.Combine(Path.GetDirectoryName(path),Guid.NewGuid().ToString("N")+".tmp");
        try {
            string header=Title.Length==0?"":TitlePrefix+Title.Replace('\n',' ').Replace('\r',' ')+"\r\n";
            File.WriteAllText(temp,header+Friends.Replace('\n',' ').Replace('\r',' ')+"\r\n"+Memo,Utf8);
            if(File.Exists(path))File.Replace(temp,path,null);
            else File.Move(temp,path);
        } finally { if(File.Exists(temp))File.Delete(temp); }
    }
}
}
