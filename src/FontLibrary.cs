using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Media;
using Microsoft.Win32;

namespace FontDesk
{
    internal sealed class FontItem
    {
        public string Face { get; set; }
        public string Title { get; set; }
        public string Other { get; set; }
        public bool Chinese;
        public string Monogram { get { return "Aa"; } }
        public FontFamily Preview { get; set; }
        public HashSet<string> Names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public bool Matches(string query) { return Names.Any(x => x.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0); }
    }

    internal static class FontLibrary
    {
        public const string FontKey = @"Software\Microsoft\Windows NT\CurrentVersion\Fonts";
        public static string DataDir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FontDesk"); } }
        public static string UserFonts { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\Windows\Fonts"); } }
        private delegate int EnumCallback(IntPtr font, IntPtr metric, uint type, IntPtr param);
        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr window);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr window, IntPtr dc);
        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] private static extern int EnumFontFamiliesExW(IntPtr dc, ref LogFont font, EnumCallback callback, IntPtr param, uint flags);
        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] internal static extern int AddFontResourceExW(string file, uint flags, IntPtr reserved);
        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] internal static extern bool RemoveFontResourceExW(string file, uint flags, IntPtr reserved);
        [DllImport("user32.dll")] private static extern bool SendNotifyMessageW(IntPtr window, uint msg, IntPtr wp, IntPtr lp);
        public static void Broadcast() { SendNotifyMessageW(new IntPtr(0xffff), 0x001D, IntPtr.Zero, IntPtr.Zero); }

        private static Dictionary<string, FontItem> NativeFamilies()
        {
            var items = new Dictionary<string, FontItem>(StringComparer.OrdinalIgnoreCase);
            var dc = GetDC(IntPtr.Zero);
            if (dc == IntPtr.Zero) throw new IOException("无法读取屏幕字体。");
            try
            {
                var pattern = new LogFont { Face = "", Charset = 1 };
                EnumCallback callback = delegate(IntPtr ptr, IntPtr tm, uint type, IntPtr ignored)
                {
                    var f = (LogFont)Marshal.PtrToStructure(ptr, typeof(LogFont));
                    if (String.IsNullOrEmpty(f.Face) || f.Face.StartsWith("@") || (type & 4) == 0 || f.Charset == 2) return 1;
                    FontItem row;
                    if (!items.TryGetValue(f.Face, out row))
                    {
                        row = new FontItem { Face = f.Face, Title = f.Face };
                        row.Names.Add(f.Face);
                        items.Add(f.Face, row);
                    }
                    row.Chinese |= f.Charset == 134 || f.Charset == 136;
                    return 1;
                };
                EnumFontFamiliesExW(dc, ref pattern, callback, IntPtr.Zero, 0);
            }
            finally { ReleaseDC(IntPtr.Zero, dc); }
            return items;
        }

        public static List<FontItem> All(string registryPath = FontKey)
        {
            var items = NativeFamilies();
            foreach (var family in Fonts.SystemFontFamilies)
            {
                var names = family.FamilyNames;
                var row = names.Values.Select(x => { FontItem match; items.TryGetValue(x, out match); return match; }).FirstOrDefault(x => x != null);
                if (row == null) continue;
                foreach (var alias in names.Values) row.Names.Add(alias);
                string local;
                if (names.TryGetValue(System.Windows.Markup.XmlLanguage.GetLanguage("zh-cn"), out local)) row.Title = local;
                row.Preview = family;
            }
            using (var key = Registry.CurrentUser.OpenSubKey(registryPath))
            {
                if (key != null)
                foreach (var label in key.GetValueNames().Where(x => x.Contains(" [FontDesk ")))
                {
                    var path = key.GetValue(label) as string;
                    if (String.IsNullOrEmpty(path) || !File.Exists(path)) continue;
                    try
                    {
                        foreach (var aliases in ReadFaces(path))
                        {
                            FontItem row = aliases.Where(items.ContainsKey).Select(n => items[n]).FirstOrDefault();
                            if (row == null) continue;
                            foreach (var alias in aliases) row.Names.Add(alias);
                            var basis = new Uri(Path.GetDirectoryName(path) + Path.DirectorySeparatorChar);
                            row.Preview = new FontFamily(basis, "./" + Uri.EscapeDataString(Path.GetFileName(path)) + "#" + aliases[0]);
                        }
                    }
                    catch (Exception) { /* Other installed families are still usable if this file is unreadable. */ }
                }
            }
            foreach (var row in items.Values)
            {
                if (row.Face == "Microsoft YaHei UI") { row.Title = "微软雅黑 UI"; row.Names.Add(row.Title); }
                row.Chinese |= row.Title.Any(c => c >= 0x3400 && c <= 0x9fff) || row.Face.EndsWith(" SC") || row.Face.Contains("YaHei");
                row.Other = row.Names.FirstOrDefault(x => x != row.Title && x.All(c => c < 128)) ?? "";
                if (row.Preview == null) row.Preview = new FontFamily(row.Face);
            }
            return items.Values.OrderByDescending(x => x.Chinese).ThenBy(x => x.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        internal static string Sha256(string file)
        {
            using (var data = File.OpenRead(file))
            using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
        }
        private static uint UInt32BE(BinaryReader reader)
        {
            var bytes = reader.ReadBytes(4);
            if (bytes.Length != 4) throw new EndOfStreamException();
            return ((uint)bytes[0] << 24) | ((uint)bytes[1] << 16) | ((uint)bytes[2] << 8) | bytes[3];
        }
        private static int UInt16BE(BinaryReader reader) { return (reader.ReadByte() << 8) | reader.ReadByte(); }

        internal static List<string[]> ReadFaces(string file)
        {
            using (var stream = File.OpenRead(file))
            using (var reader = new BinaryReader(stream))
            {
                var offsets = new List<long>();
                if (UInt32BE(reader) == 0x74746366) // ttcf
                {
                    UInt32BE(reader);
                    uint count = UInt32BE(reader);
                    if (count < 1 || count > 1024 || stream.Length < 12 + 4 * count) throw new InvalidDataException("字体集合的索引无效。");
                    for (int i = 0; i < count; i++) offsets.Add(UInt32BE(reader));
                }
                else offsets.Add(0);
                var faces = new List<string[]>();
                foreach (long offset in offsets)
                {
                    if (offset > stream.Length - 12) throw new InvalidDataException("字体索引超出文件范围。");
                    stream.Position = offset;
                    uint tag = UInt32BE(reader);
                    if (tag != 0x00010000 && tag != 0x4F54544F && tag != 0x74727565)
                        throw new InvalidDataException("文件不是有效的 TTF、OTF 或 TTC 字体。");
                    int tables = UInt16BE(reader);
                    stream.Position += 6;
                    if (stream.Position + 16L * tables > stream.Length) throw new InvalidDataException("字体表不完整。");
                    for (int j = 0; j < tables; j++)
                    {
                        var kind = UInt32BE(reader);
                        UInt32BE(reader);
                        long start = UInt32BE(reader), length = UInt32BE(reader);
                        if (kind != 0x6E616D65) continue; // name
                        if (length < 6 || start + length > stream.Length) throw new InvalidDataException("字体名称表不完整。");
                        string[] names = FamilyNames(reader, start, length);
                        if (names.Length > 0) faces.Add(names);
                        break;
                    }
                }
                if (faces.Count == 0) throw new InvalidDataException("Windows 无法使用这个字体的名称。");
                return faces;
            }
        }
        private static string[] FamilyNames(BinaryReader reader, long start, long length)
        {
            var stream = reader.BaseStream;
            stream.Position = start;
            UInt16BE(reader);
            int count = UInt16BE(reader), strings = UInt16BE(reader);
            if (6L + count * 12L > length || strings > length) throw new InvalidDataException("字体名称索引无效。");
            var names = new List<KeyValuePair<int,string>>();
            for (int i = 0; i < count; i++)
            {
                int platform = UInt16BE(reader), encoding = UInt16BE(reader), language = UInt16BE(reader), id = UInt16BE(reader);
                int size = UInt16BE(reader), offset = UInt16BE(reader);
                if ((id != 1 && id != 16 && id != 21) || size == 0 || size > 512 || strings + offset + size > length) continue;
                bool unicode = platform == 0 || (platform == 3 && (encoding == 0 || encoding == 1 || encoding == 10));
                if (!unicode && !(platform == 1 && encoding == 0)) continue;
                long next = stream.Position;
                stream.Position = start + strings + offset;
                var text = (unicode ? Encoding.BigEndianUnicode : Encoding.GetEncoding(10000)).GetString(reader.ReadBytes(size)).Trim();
                stream.Position = next;
                if (text.Length > 0 && text.Length <= 31 && !text.Any(Char.IsControl))
                {
                    int rank = (id == 1 ? 0 : 10) + (platform == 3 && language == 0x409 ? 0 : 1);
                    names.Add(new KeyValuePair<int,string>(rank,text));
                }
            }
            return names.OrderBy(x => x.Key).Select(x => x.Value).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }
        internal static string Install(string source, string destination, string registryPath)
        {
            string ext = Path.GetExtension(source).ToLowerInvariant();
            if (!new[] { ".ttf", ".otf", ".ttc" }.Contains(ext)) throw new InvalidDataException("请选择 TTF、OTF 或 TTC 字体文件。");
            string stage = Path.Combine(Path.GetTempPath(), "FontDesk-" + Guid.NewGuid().ToString("N") + ext);
            bool registered = false, created = false;
            string target = null;
            try
            {
                File.Copy(source, stage);
                File.SetAttributes(stage, FileAttributes.Normal);
                var faces = ReadFaces(stage);
                string hash = Sha256(stage);
                Directory.CreateDirectory(destination);
                target = Path.Combine(destination, "FontDesk-" + hash + ext);
                string regName = faces[0][0] + " [FontDesk " + hash.Substring(0,12) + "] " + (ext == ".otf" ? "(OpenType)" : "(TrueType)");
                using (var key = Registry.CurrentUser.CreateSubKey(registryPath))
                {
                    var old = key.GetValue(regName) as string;
                    if (old != null && !String.Equals(old, target, StringComparison.OrdinalIgnoreCase)) throw new IOException("已有同名字体登记，无法安全安装。");
                    if (!File.Exists(target))
                    {
                        var pending = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
                        try { File.Copy(stage, pending); File.Move(pending, target); created = true; }
                        finally { TryDelete(pending); }
                    }
                    else if (Sha256(target) != hash) throw new IOException("已有字体文件内容异常。");
                    string family = null;
                    if (old != null) family = MatchFace(faces);
                    if (family == null)
                    {
                        if (AddFontResourceExW(target, 0, IntPtr.Zero) == 0) throw new InvalidDataException("Windows 无法加载这个字体。");
                        registered = true;
                        family = MatchFace(faces);
                    }
                    if (family == null) throw new InvalidDataException("此字体没有可用于系统文本的字族。");
                    if (old == null) key.SetValue(regName, target, RegistryValueKind.String);
                    if (registered) Broadcast();
                    return family;
                }
            }
            catch
            {
                if (registered) RemoveFontResourceExW(target, 0, IntPtr.Zero);
                if (created) TryDelete(target);
                throw;
            }
            finally { TryDelete(stage); }
        }
        private static string MatchFace(List<string[]> faces)
        {
            var items = NativeFamilies();
            foreach (var alias in faces.SelectMany(f => f))
            {
                FontItem row;
                if (items.TryGetValue(alias, out row)) return row.Face;
            }
            return null;
        }
        internal static void TryDelete(string path)
        {
            try { if (!String.IsNullOrEmpty(path)) File.Delete(path); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
