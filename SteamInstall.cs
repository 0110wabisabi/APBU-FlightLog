using System;
using System.Collections.Generic;
using System.IO;
using System.Security;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace FlightLog {
// Discovery is advisory only. Launch through Steam and validate the actual
// running binary in Game, even when a manifest identifies an installation.
internal static class SteamInstall {
    public const string AppId="5734740";
    const string Uninstall=@"\Microsoft\Windows\CurrentVersion\Uninstall\Steam App "+AppId;
    // Consume complete key/value pairs. Otherwise a numeric value (e.g. StateFlags)
    // can consume the next key as if it were a legacy Steam library entry.
    static readonly Regex Pair=new Regex(@"""([^""\r\n]+)""\s*""([^""\r\n]*)""",
        RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);

    static string ReadValue(RegistryKey hive,string key,string name){
        try{
            using(var entry=hive.OpenSubKey(key))
                return entry==null?null:entry.GetValue(name) as string;
        }catch(SecurityException){}catch(UnauthorizedAccessException){}catch(IOException){}
        return null;
    }
    static string LocalPath(string raw){
        if(String.IsNullOrWhiteSpace(raw))return null;
        string path=raw.Trim().Replace('/','\\');
        if(path.Length<3 || path[1]!=':' || path[2]!='\\' || !Char.IsLetter(path[0]))return null;
        try{return Path.GetFullPath(path);}
        catch(ArgumentException){}catch(NotSupportedException){}catch(IOException){}catch(SecurityException){}
        return null;
    }
    static bool Installed(string root){
        return root!=null && File.Exists(Path.Combine(root,"TrashJet.exe")) &&
            File.Exists(Path.Combine(root,Game.ImageRelative));
    }
    static string ReadFile(string path){
        try{
            var file=new FileInfo(path);
            if(file.Exists && file.Length<=2*1024*1024)return File.ReadAllText(path);
        }catch(IOException){}catch(UnauthorizedAccessException){}catch(SecurityException){}
        return "";
    }
    // Display only. Missing, stale or malformed records must not select a layout.
    internal static string InstalledBuild(string directory){
        if(directory==null)return null;
        var common=Directory.GetParent(directory);
        if(common==null || common.Parent==null)return null;
        string build;
        string found=FromManifest(common.Parent.FullName,out build);
        return String.Equals(directory,found,StringComparison.OrdinalIgnoreCase)?build:null;
    }
    static string FromLibrary(string root){
        string ignored;
        return FromManifest(Path.Combine(root,"steamapps"),out ignored);
    }
    static string FromManifest(string apps,out string build){
        build=null;
        string data=ReadFile(Path.Combine(apps,"appmanifest_"+AppId+".acf"));
        string id=null,folder=null;
        foreach(Match pair in Pair.Matches(data)){
            switch(pair.Groups[1].Value.ToLowerInvariant()){
                case "appid":id=pair.Groups[2].Value;break;
                case "installdir":folder=pair.Groups[2].Value;break;
                case "buildid":
                    string value=pair.Groups[2].Value;
                    build=Regex.IsMatch(value,"^[0-9]{1,12}$")?value:null;
                    break;
            }
        }
        if(id!=AppId || String.IsNullOrWhiteSpace(folder) || folder=="." || folder==".." ||
            folder.IndexOfAny(Path.GetInvalidFileNameChars())>=0)return null;
        string path=Path.Combine(apps,"common",folder);
        return Installed(path)?path:null;
    }
    internal static string Locate(IEnumerable<string> installs,IEnumerable<string> clients){
        foreach(string raw in installs){
            string root=LocalPath(raw);
            if(Installed(root))return root;
        }
        var checkedLibraries=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var checkedClients=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(string raw in clients){
            string client=LocalPath(raw);
            if(client==null || !checkedClients.Add(client))continue;
            if(checkedLibraries.Add(client)){
                string found=FromLibrary(client);
                if(found!=null)return found;
            }
            foreach(string sub in new[]{"steamapps","config"}){
                string data=ReadFile(Path.Combine(client,sub,"libraryfolders.vdf"));
                // Current library records have a path key. Older ones use an index.
                foreach(Match pair in Pair.Matches(data)){
                    string key=pair.Groups[1].Value;
                    if(!key.Equals("path",StringComparison.OrdinalIgnoreCase) && !Regex.IsMatch(key,"^[0-9]+$"))continue;
                    string library=LocalPath(pair.Groups[2].Value.Replace(@"\\",@"\"));
                    if(library==null || !checkedLibraries.Add(library))continue;
                    string found=FromLibrary(library);
                    if(found!=null)return found;
                }
            }
        }
        return null;
    }
    public static string Find(){
        var parent=new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory).Parent;
        return Locate(new[]{
            ReadValue(Registry.LocalMachine,@"SOFTWARE"+Uninstall,"InstallLocation"),
            ReadValue(Registry.LocalMachine,@"SOFTWARE\WOW6432Node"+Uninstall,"InstallLocation"),
            parent==null?null:parent.FullName
        },new[]{
            ReadValue(Registry.CurrentUser,@"Software\Valve\Steam","SteamPath"),
            ReadValue(Registry.LocalMachine,@"SOFTWARE\WOW6432Node\Valve\Steam","InstallPath"),
            ReadValue(Registry.LocalMachine,@"SOFTWARE\Valve\Steam","InstallPath"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),"Steam")
        });
    }
}
}
