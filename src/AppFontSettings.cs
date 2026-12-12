using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace FontDesk
{
    // Locate a single string preference in JSON with comments. Keep all other
    // bytes (comments, ordering, numbers, whitespace and unknown keys) intact.
    internal sealed class FontPreference
    {
        private sealed class Entry
        {
            internal int Key, Value, End, PreviousComma, NextComma = -1, Count;
        }

        private readonly string text;
        private readonly string[] keys;
        private readonly Entry[] path;
        private readonly JavaScriptSerializer json = new JavaScriptSerializer();
        private int index, insertion;
        private bool needsComma;
        internal string Value { get; private set; }
        internal int Depth { get; private set; }

        private static readonly Regex primitive = new Regex(
            @"\G(?:null|true|false|-?(?:0|[1-9][0-9]*)(?:\.[0-9]+)?(?:[Ee][-+]?[0-9]+)?)",
            RegexOptions.CultureInvariant);

        // Only visit explicit profile/language font keys. Never rewrite
        // the rest of the settings document or create per-profile values.
        internal sealed class ScopedValue
        {
            internal string Key, Value;
            internal int Start, End;
        }
        internal readonly List<ScopedValue> Overrides = new List<ScopedValue>();
        private readonly bool collect;
        private void CaptureOverride(int start, string language)
        {
            if (text[start] != '{') return;
            string part = text.Substring(start, index-start);
            string id = language;
            var field = new FontPreference(part, language != null ?
                new[]{"editor.fontFamily"} : new[]{"font","face"});
            if (field.Value == null) return;
            if (language == null)
            {
                id = new FontPreference(part, new[]{"guid"}).Value;
                if (String.IsNullOrWhiteSpace(id)) id = new FontPreference(part, new[]{"name"}).Value;
                if (String.IsNullOrWhiteSpace(id))
                    throw new InvalidDataException("有独立字体的终端配置缺少标识，未更改设置。");
            }
            string key;
            using (var hash = System.Security.Cryptography.SHA256.Create())
                key = BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(id))).Replace("-", "");
            if (Overrides.Any(x=>x.Key == key))
                throw new InvalidDataException("独立配置的标识重复，未更改设置。");
            var leaf = field.path[field.Depth-1];
            Overrides.Add(new ScopedValue { Key=key, Value=field.Value, Start=start+leaf.Value, End=start+leaf.End });
        }

        internal string ReplaceOverrides(Dictionary<string,string> replacements)
        {
            var result = new StringBuilder(text);
            foreach (var item in Overrides.OrderByDescending(x=>x.Start))
            {
                string value;
                if (replacements.TryGetValue(item.Key,out value) && value != item.Value)
                    result.Remove(item.Start,item.End-item.Start).Insert(item.Start,json.Serialize(value));
            }
            return result.ToString();
        }
        internal FontPreference(string source, string[] keys, bool collectOverrides = false)
        {
            collect = collectOverrides;
            text = source;
            this.keys = keys;
            path = new Entry[keys.Length];
            Skip();
            if (Peek != '{') throw Invalid();
            ReadObject(0, 0);
            Skip();
            if (index != text.Length) throw Invalid();
        }

        private static InvalidDataException Invalid()
        {
            return new InvalidDataException("无法识别应用的设置格式，已停止操作。请检查 settings.json。");
        }

        private char Peek { get { return index < text.Length ? text[index] : '\0'; } }
        private void Skip()
        {
            while (index < text.Length)
            {
                if (Char.IsWhiteSpace(Peek)) { index++; continue; }
                if (Peek != '/' || index + 1 == text.Length) return;
                if (text[index+1] == '/')
                {
                    while (index < text.Length && Peek != '\n' && Peek != '\r') index++;
                }
                else if (text[index+1] == '*')
                {
                    int end = text.IndexOf("*/", index + 2, StringComparison.Ordinal);
                    if (end < 0) throw Invalid();
                    index = end + 2;
                }
                else return;
            }
        }

        private string ReadString(bool decode)
        {
            if (Peek != '"') throw Invalid();
            int start = index++;
            while (index < text.Length)
            {
                char c = text[index++];
                if (c == '"') return decode ? json.Deserialize<string>(text.Substring(start, index - start)) : null;
                if (c < 32) throw Invalid();
                if (c != '\\') continue;
                if (index == text.Length) throw Invalid();
                char esc = text[index++];
                if (esc == 'u')
                {
                    for (int n = 0; n < 4; n++)
                    {
                        if (!Uri.IsHexDigit(Peek)) throw Invalid();
                        index++;
                    }
                }
                else if ("\"\\/bfnrt".IndexOf(esc) < 0) throw Invalid();
            }
            throw Invalid();
        }

        private void ReadOther(int depth, bool profileList = false)
        {
            if (depth > 100) throw Invalid();
            if (Peek == '"') { ReadString(false); return; }
            if (Peek == '{') { ReadObject(-1, depth); return; }
            if (Peek == '[')
            {
                index++; Skip();
                while (Peek != ']')
                {
                    int start = index;
                    ReadOther(depth+1);
                    if (profileList) CaptureOverride(start,null);
                    Skip();
                    if (Peek == ']') break;
                    if (Peek != ',') throw Invalid();
                    index++; Skip();
                }
                index++; return;
            }
            var match = primitive.Match(text, index);
            if (!match.Success) throw Invalid();
            index += match.Length;
        }

        private void ReadObject(int level, int depth)
        {
            if (depth > 100 || Peek != '{') throw Invalid();
            int start = ++index, previous = -1, count = 0;
            Skip();
            while (Peek != '}')
            {
                int key = index;
                string name = ReadString(level >= 0);
                Skip();
                if (Peek != ':') throw Invalid();
                index++; Skip(); count++;
                Entry item = null;
                if (level >= 0 && name == keys[level])
                {
                    if (path[level] != null) throw new InvalidDataException("字体设置出现重复键，已停止操作。");
                    item = path[level] = new Entry { Key=key, Value=index, PreviousComma=previous };
                    Depth = level+1;
                    if (Depth == keys.Length) Value = ReadString(true);
                    else ReadObject(level+1, depth+1);
                    item.End = index;
                }
                else
                {
                    int offset = index;
                    bool profiles = collect && level==1 && keys[0]=="profiles" && name=="list";
                    ReadOther(depth+1,profiles);
                    if (collect && level==0 && keys[0]=="editor.fontFamily" &&
                        Regex.IsMatch(name,@"^(?:\[[^\[\]]+\])+$"))
                        CaptureOverride(offset,name);
                }
                Skip();
                if (Peek == '}') break;
                if (Peek != ',') throw Invalid();
                previous = index++;
                if (item != null) item.NextComma = previous;
                Skip();
            }
            index++;
            if (level < 0) return;
            if (path[level] != null) path[level].Count = count;
            else { insertion = start; needsComma = count != 0; }
        }

        internal string Change(string value, int originalDepth)
        {
            if (value != null)
            {
                string raw = json.Serialize(value);
                if (Depth < keys.Length)
                {
                    for (int n = keys.Length-1; n >= Depth; n--)
                    {
                        raw = json.Serialize(keys[n]) + ": " + raw;
                        if (n != Depth) raw = "{" + raw + "}";
                    }
                    return text.Insert(insertion, raw + (needsComma ? "," : ""));
                }
                var leaf = path[Depth-1];
                return text.Remove(leaf.Value, leaf.End-leaf.Value).Insert(leaf.Value, raw);
            }
            if (Depth < keys.Length) return text;
            int at = Depth - 1;
            // Remove an auto-created parent only when it still contains just
            // the inserted property. Preserve comments added after the edit.
            while (at > originalDepth && at > 0 && path[at].Count == 1)
            {
                var parent = path[at-1];
                if (text.Substring(parent.Value, parent.End-parent.Value).Contains("/")) break;
                at--;
            }
            var entry = path[at];
            string changed = text;
            if (entry.NextComma >= 0) changed = changed.Remove(entry.NextComma, 1);
            changed = changed.Remove(entry.Key, entry.End-entry.Key);
            if (entry.NextComma < 0 && entry.PreviousComma >= 0) changed = changed.Remove(entry.PreviousComma, 1);
            return changed;
        }
    }

    internal sealed class AppFontSettings
    {
        private sealed class SavedScope
        {
            public string Original { get; set; }
            public string Last { get; set; }
            public string Next { get; set; }
        }
        private sealed class SavedFont
        {
            public Dictionary<string,SavedScope> Scopes { get; set; }
            public string Original { get; set; }
            public int Depth { get; set; }
            public string Last { get; set; }
            public string Next { get; set; }
        }

        private readonly string file, backup;
        private readonly string[] keys;
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        private const int SizeLimit = 4 * 1024 * 1024;
        internal bool CanRestore { get { return File.Exists(backup); } }
        internal string FileName { get { return file; } }

        internal AppFontSettings(string settingsPath, string statePath, bool terminal)
        {
            file = settingsPath;
            backup = statePath;
            keys = terminal ? new[] { "profiles", "defaults", "font", "face" } : new[] { "editor.fontFamily" };
        }

        private static byte[] Read(string name)
        {
            if (!File.Exists(name)) return null;
            var info = new FileInfo(name);
            if (info.Length > SizeLimit || (info.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("设置文件过大或是重定向文件，已停止操作。");
            return File.ReadAllBytes(name);
        }

        private static void Write(string name, byte[] before, byte[] after)
        {
            string stage = name + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllBytes(stage, after);
                if (before == null) File.Move(stage, name);
                else
                {
                    var current = Read(name);
                    if (current == null || !current.SequenceEqual(before))
                        throw new IOException("设置已被其他程序修改，请刷新后重试。");
                    File.Replace(stage, name, null);
                }
            }
            finally { FontLibrary.TryDelete(stage); }
        }

        internal int Apply(string face, bool includeOverrides = false)
        {
            if (face != null && (String.IsNullOrWhiteSpace(face) || face.Length > 255 || face.Any(Char.IsControl)))
                throw new InvalidDataException("字体名称无效。");
            var json = new JavaScriptSerializer();
            var old = Read(backup);
            if (face == null && old == null) throw new IOException("还没有此程序的字体备份。");
            var bytes = Read(file);
            if (bytes == null) throw new IOException("未找到应用的设置文件，请先在应用中保存设置，再刷新列表。");
            int skip = bytes.Length >= 3 && bytes[0]==239 && bytes[1]==187 && bytes[2]==191 ? 3 : 0;
            string raw = Utf8.GetString(bytes, skip, bytes.Length - skip);
            var pref = new FontPreference(raw, keys);
            var saved = old == null ? new SavedFont { Original=pref.Value, Depth=pref.Depth, Last=pref.Value }
                : json.Deserialize<SavedFont>(Utf8.GetString(old));
            if (saved == null || saved.Depth < 0 || saved.Depth > keys.Length ||
                (saved.Original == null) != (saved.Depth < keys.Length))
                throw new InvalidDataException("字体备份格式无效。");
            if (pref.Value != saved.Last && pref.Value != saved.Next)
                throw new IOException("应用的字体已被单独修改。字选已保留当前设置，未覆盖它。");
            string next = face ?? saved.Original;
            string updated = pref.Value == next ? raw : pref.Change(next, saved.Depth);
            int affected = 0;
            if (saved.Scopes == null) saved.Scopes = new Dictionary<string,SavedScope>();
            if (includeOverrides || (face == null && saved.Scopes.Count > 0))
            {
                var config = new FontPreference(updated,keys,true);
                var edits = new Dictionary<string,string>();
                foreach (var scope in config.Overrides)
                {
                    SavedScope tracked;
                    if (saved.Scopes.TryGetValue(scope.Key,out tracked))
                    {
                        if (tracked == null || tracked.Original == null ||
                            (scope.Value != tracked.Last && scope.Value != tracked.Next))
                            throw new IOException("有独立配置已更换字体，已保留该应用的现有设置。");
                    }
                    else
                    {
                        if (face == null) continue;
                        tracked = new SavedScope { Original = scope.Value };
                        saved.Scopes.Add(scope.Key,tracked);
                    }
                    tracked.Last = scope.Value;
                    tracked.Next = face ?? tracked.Original;
                    edits.Add(scope.Key,tracked.Next);
                }
                if (saved.Scopes.Keys.Any(k=>!edits.ContainsKey(k)))
                    throw new IOException("找不到曾修改的独立配置，已停止写入并保留备份。");
                affected = edits.Count;
                updated = config.ReplaceOverrides(edits);
                var check = new FontPreference(updated,keys,true);
                if (edits.Any(pair=>!check.Overrides.Any(x=>x.Key==pair.Key && x.Value==pair.Value)))
                    throw new InvalidDataException("独立字体配置校验失败。");
            }
            if (updated != raw)
            {
                if (new FontPreference(updated, keys).Value != next) throw new InvalidDataException("字体设置校验失败。");
                var output = bytes.Take(skip).Concat(Utf8.GetBytes(updated)).ToArray();
                if (output.Length > SizeLimit) throw new IOException("设置文件过大。");
                // Retain only the prior and expected font values, never the entire settings file.
                saved.Last = pref.Value;
                saved.Next = next;
                var staged = Utf8.GetBytes(json.Serialize(saved));
                Directory.CreateDirectory(Path.GetDirectoryName(backup));
                Write(backup, old, staged);
                try { Write(file, bytes, output); }
                catch
                {
                    if (old == null) FontLibrary.TryDelete(backup);
                    else Write(backup, staged, old);
                    throw;
                }
                saved.Last = next;
                if (includeOverrides)
                    foreach (var field in saved.Scopes.Values) field.Last = field.Next;
                if (face != null) Write(backup, staged, Utf8.GetBytes(json.Serialize(saved)));
            }
            if (face == null) File.Delete(backup);
            return affected;
        }
    }
}
