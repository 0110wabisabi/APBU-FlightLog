using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Forms;

namespace FlightLog {
internal static class Ui {
    public static bool English;
    public static string Pick(string zh, string en) { return English ? en : zh; }
}

internal sealed class Preferences {
    readonly string path;
    public Keys SaveKey = Keys.Control | Keys.Alt | Keys.S;
    public Keys InviteKey = Keys.Control | Keys.Alt | Keys.J;
    public string Language = "zh";
    public bool Floating = true;
    public bool Chat;

    public Preferences(string directory) {
        path = Path.Combine(directory, "FlightLogSettings.ini");
        try {
            if (!File.Exists(path)) return;
            foreach (string line in File.ReadLines(path)) {
                string[] pair = line.Split(new[] { '=' }, 2);
                if (pair.Length != 2) continue;
                Keys key;
                if (Enum.TryParse(pair[1], out key) && Valid(key)) {
                    // Preview files stored only the letter, with implicit Ctrl+Alt.
                    if (pair[0] == "SaveKey") SaveKey = key | Keys.Control | Keys.Alt;
                    if (pair[0] == "InviteKey") InviteKey = key | Keys.Control | Keys.Alt;
                    if (pair[0] == "SaveShortcut") SaveKey = key;
                    if (pair[0] == "InviteShortcut") InviteKey = key;
                }
                if (pair[0] == "Language" && pair[1] == "en") Language = "en";
                if (pair[0] == "Floating") Floating = pair[1] != "False";
                if (pair[0] == "Chat") Chat = pair[1] == "True";
            }
        } catch (IOException) { }
          catch (UnauthorizedAccessException) { }
        if (SaveKey == InviteKey) InviteKey = SaveKey == (Keys.Alt | Keys.Control | Keys.J)
            ? Keys.F9 : Keys.Alt | Keys.Control | Keys.J;
    }
    public Preferences Copy() { return (Preferences)MemberwiseClone(); }
    public static bool Valid(Keys key) {
        Keys code = key & Keys.KeyCode;
        return (key & ~(Keys.KeyCode | Keys.Alt | Keys.Control | Keys.Shift)) == 0 &&
            ((code >= Keys.A && code <= Keys.Z) || (code >= Keys.F1 && code <= Keys.F12) ||
            (code >= Keys.D0 && code <= Keys.D9));
    }
    public static string Label(Keys key) {
        Keys code = key & Keys.KeyCode;
        string name = code >= Keys.D0 && code <= Keys.D9 ? code.ToString().Substring(1) : code.ToString();
        return ((key & Keys.Control)!=0 ? "Ctrl+" : "") + ((key & Keys.Alt)!=0 ? "Alt+" : "") +
            ((key & Keys.Shift)!=0 ? "Shift+" : "") + name;
    }
    public void Save() {
        string temp = path + ".tmp";
        File.WriteAllLines(temp, new[] { "SaveShortcut=" + (int)SaveKey, "InviteShortcut=" + (int)InviteKey,
            "Language=" + Language, "Floating=" + Floating, "Chat=" + Chat });
        if (File.Exists(path)) File.Replace(temp, path, null);
        else File.Move(temp, path);
    }
}

internal sealed class Bindings {
    static readonly string[] digits = { "Zero","One","Two","Three","Four","Five","Six","Seven","Eight","Nine" };
    public static readonly string FilePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "TrashJet","Saved","Config","TJSettings.ini");
    readonly Dictionary<string,List<string>> actions = new Dictionary<string,List<string>>(StringComparer.OrdinalIgnoreCase);
    public bool Available { get { return actions.Count > 0; } }
    public Bindings(string path) {
        try {
            foreach (string line in File.ReadAllLines(path)) {
                var pair = line.Split(new[]{'='},2);
                if (pair.Length != 2 || !pair[0].Trim().StartsWith("Key_",StringComparison.OrdinalIgnoreCase)) continue;
                string action = pair[0].Trim().Substring(4);
                int index = action.LastIndexOf('_');
                if (index > 0) action = action.Substring(0,index);
                string value = pair[1].Trim();
                if (value.Length == 0 || value.Equals("None",StringComparison.OrdinalIgnoreCase)) continue;
                if (!actions.ContainsKey(value)) actions[value] = new List<string>();
                actions[value].Add(action);
            }
        } catch (IOException) { }
          catch (UnauthorizedAccessException) { }
    }
    public string Conflict(Keys shortcut) {
        Keys key = shortcut & Keys.KeyCode;
        string value = key >= Keys.D0 && key <= Keys.D9 ? digits[key-Keys.D0] : key.ToString();
        List<string> matches;
        return actions.TryGetValue(value,out matches) ? String.Join(", ",matches.Distinct()) : null;
    }
    public bool Blocked(Keys shortcut) {
        return (shortcut & Keys.Modifiers)==0 && (!Available || Conflict(shortcut)!=null);
    }
}
}
