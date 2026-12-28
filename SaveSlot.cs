using System;
using System.IO;
using System.Linq;

namespace FlightLog {
internal sealed class SaveSlot {
    public readonly string Path;
    public readonly Career C;
    public readonly DateTime Time;
    public Journal Info;
    public SaveSlot(string path){
        Path=path;
        C=Career.Read(path);
        Time=File.GetLastWriteTime(path);
        Info=Journal.Read(path);
    }
    public bool Partial{get{return Path.EndsWith("-partial.tjs",StringComparison.OrdinalIgnoreCase);}}
    public string Kind{get{return Partial?Ui.Pick("途中","Partial"):Path.EndsWith("-auto.tjs",StringComparison.OrdinalIgnoreCase)?Ui.Pick("自动","Auto"):Ui.Pick("手动","Manual");}}
    public string Day{get{return String.Format(Ui.Pick("第 {0} 天","Day {0}"),C.Day);}}
    public string Title{get{return String.IsNullOrWhiteSpace(Info.Title)?Day:Info.Title;}}
    public override string ToString(){return Title+"  "+Time.ToString("yyyy-MM-dd HH:mm:ss")+"  "+Kind;}
    public bool Matches(string[] terms){
        if(terms.Length==0)return true;
        string text=ToString()+" "+Time.ToString("yyyy/MM/dd")+" "+Time.ToString("yyyyMMdd")+" "+
            Day+" 第"+C.Day+"天 "+Info.Friends+" "+Info.Memo+" "+System.IO.Path.GetFileName(Path);
        return terms.All(term=>text.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0);
    }

    // Never operate on a different save that appeared at the selected path.
    public void Verify(){
        if(!C.Data.SequenceEqual(Career.Read(Path).Data) || Time!=File.GetLastWriteTime(Path))
            throw new IOException(Ui.Pick("存档已变更，请刷新列表。","The save changed. Refresh the list."));
    }
    public string Duplicate(){
        Verify();
        var journal=Journal.Read(Path);
        if(journal.Damaged)throw new IOException(Ui.Pick("备注文件损坏，无法创建完整副本。","Cannot copy unreadable notes."));
        string title=String.IsNullOrWhiteSpace(journal.Title)?Day:journal.Title;
        journal.Title=title+Ui.Pick(" · 副本"," · Copy");
        string copy=C.Save(System.IO.Path.GetDirectoryName(Path),false,Partial);
        try {journal.Write(copy);}
        catch {File.Delete(copy);throw;}
        return copy;
    }
    // Both directories are on the same volume. Never replace existing progress or notes.
    public string MoveTo(string folder){
        Verify();
        Directory.CreateDirectory(folder);
        string dest=System.IO.Path.Combine(folder,System.IO.Path.GetFileName(Path));
        if(File.Exists(dest) || File.Exists(dest+".txt"))
            throw new IOException(Ui.Pick("目标位置存在同名文件，未覆盖。","A file with this name already exists. Nothing was overwritten."));
        bool hasNotes=File.Exists(Path+".txt");
        if(hasNotes)File.Move(Path+".txt",dest+".txt");
        try {File.Move(Path,dest);}
        catch {
            if(hasNotes)File.Move(dest+".txt",Path+".txt");
            throw;
        }
        return dest;
    }
}
}
