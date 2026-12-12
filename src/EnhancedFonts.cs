using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using Microsoft.Win32;

namespace FontDesk
{
    internal interface IFontMapStore
    {
        string Read(string name);
        void Write(string name, string value);
        string Backup { get; set; }
        string Active { get; set; }
        string Pending { get; set; }
    }

    internal sealed class RegistryFontMapStore : IFontMapStore, IDisposable
    {
        private readonly RegistryKey maps, state;
        internal const string MapPath = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\FontSubstitutes";
        public RegistryFontMapStore(RegistryHive hive = RegistryHive.LocalMachine, string mapPath = MapPath,
            string statePath = @"SOFTWARE\FontDesk\EnhancedFonts")
        {
            using (var root = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64))
            {
                maps = root.OpenSubKey(mapPath, true);
                if (maps == null) throw new IOException("无法打开系统字体映射。");
                state = root.CreateSubKey(statePath);
            }
        }
        public string Read(string name)
        {
            object value = maps.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            if (value != null && (!(value is string) || maps.GetValueKind(name) != RegistryValueKind.String))
                throw new IOException("字体映射的值类型不受支持：" + name);
            return (string)value;
        }
        public void Write(string name, string value)
        {
            if (value == null) maps.DeleteValue(name, false);
            else maps.SetValue(name, value, RegistryValueKind.String);
        }
        public string Backup
        {
            get { return state.GetValue("Original") as string; }
            set { state.SetValue("Original", value, RegistryValueKind.String); state.Flush(); }
        }
        public string Active
        {
            get { return state.GetValue("Active") as string; }
            set { if (value == null) state.DeleteValue("Active", false); else state.SetValue("Active", value); state.Flush(); }
        }
        public string Pending
        {
            get { return state.GetValue("Pending") as string; }
            set { if (value == null) state.DeleteValue("Pending", false); else state.SetValue("Pending", value); state.Flush(); }
        }
        public void Dispose() { maps.Dispose(); state.Dispose(); }
    }

    internal static class FontMapTransaction
    {
        internal static readonly string[] Aliases = {
            "MS Shell Dlg", "MS Shell Dlg 2", "Microsoft Sans Serif", "Tahoma",
            "Segoe UI", "Segoe UI Variable", "Segoe UI Variable Text", "Segoe UI Variable Display",
            "Microsoft YaHei", "Microsoft YaHei UI", "微软雅黑", "微软雅黑 UI",
            "SimSun", "宋体", "SimHei", "黑体"
        };
        private static string[] Original(string xml)
        {
            var root = XElement.Parse(xml);
            if (root.Name != "FontDeskMappings" || (string)root.Attribute("version") != "1")
                throw new InvalidDataException("全局映射备份无效。");
            return Aliases.Select(name => {
                var row = root.Elements("Map").Single(x => (string)x.Attribute("name") == name);
                return (bool)row.Attribute("exists") ? row.Value : null;
            }).ToArray();
        }
        internal static void Apply(IFontMapStore store, string face)
        {
            ValidateFace(face);
            Recover(store);
            var before = Aliases.Select(store.Read).ToArray();
            if (store.Active == null)
            {
                var root = new XElement("FontDeskMappings", new XAttribute("version", "1"),
                    Aliases.Select((name, i) => new XElement("Map", new XAttribute("name", name),
                        new XAttribute("exists", before[i] != null), before[i] ?? "")));
                store.Backup = root.ToString(SaveOptions.DisableFormatting);
            }
            else
            {
                Original(store.Backup);
                CheckOwnership(store, before);
            }
            var after = Aliases.Select(name => String.Equals(name, face, StringComparison.OrdinalIgnoreCase) ? null : face).ToArray();
            Commit(store, before, after, face);
        }
        internal static void Restore(IFontMapStore store)
        {
            Recover(store);
            if (store.Active == null) return;
            var before = Aliases.Select(store.Read).ToArray();
            CheckOwnership(store, before);
            Commit(store, before, Original(store.Backup), null);
        }
        private static void CheckOwnership(IFontMapStore store, string[] current)
        {
            Original(store.Backup);
            for (int i = 0; i < Aliases.Length; i++)
            {
                string expected = String.Equals(Aliases[i], store.Active, StringComparison.OrdinalIgnoreCase) ? null : store.Active;
                if (!String.Equals(current[i], expected, StringComparison.Ordinal))
                    throw new IOException("检测到其他程序修改了字体映射，请先检查系统映射：" + Aliases[i]);
            }
        }
        private static void Commit(IFontMapStore store, string[] before, string[] after, string active)
        {
            string oldActive = store.Active;
            store.Pending = new XElement("Pending", new XAttribute("active", oldActive ?? ""),
                Aliases.Select((name,i) => new XElement("Map",new XAttribute("name",name),
                    new XAttribute("exists",before[i] != null),before[i] ?? ""))).ToString(SaveOptions.DisableFormatting);
            try
            {
                for (int i = 0; i < Aliases.Length; i++) store.Write(Aliases[i], after[i]);
                if (!Aliases.Select(store.Read).SequenceEqual(after)) throw new IOException("字体映射回读校验失败。");
                store.Active = active;
                store.Pending = null;
            }
            catch (Exception error)
            {
                try
                {
                    for (int i = 0; i < Aliases.Length; i++) store.Write(Aliases[i], before[i]);
                    store.Active = oldActive;
                    store.Pending = null;
                }
                catch (Exception rollback) { throw new IOException("字体映射未完成，回滚失败：" + rollback.Message, error); }
                throw;
            }
        }
        internal static void Recover(IFontMapStore store)
        {
            if (store.Pending == null) return;
            var pending = XElement.Parse(store.Pending);
            var values = Aliases.Select(name => {
                var el = pending.Elements("Map").Single(x => (string)x.Attribute("name") == name);
                return (bool)el.Attribute("exists") ? el.Value : null;
            }).ToArray();
            for (int i = 0; i < Aliases.Length; i++) store.Write(Aliases[i],values[i]);
            string active = (string)pending.Attribute("active");
            store.Active = String.IsNullOrEmpty(active) ? null : active;
            store.Pending = null;
        }
        internal static void ValidateFace(string face)
        {
            if (String.IsNullOrWhiteSpace(face) || face.Length > 31 || face.Any(Char.IsControl))
                throw new InvalidDataException("字体名称不适用于系统映射。");
        }
    }

    internal static class EnhancedFonts
    {
        internal static string Active
        {
            get
            {
                using (var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (var key = root.OpenSubKey(@"SOFTWARE\FontDesk\EnhancedFonts"))
                    return key == null ? null : key.GetValue("Active") as string;
            }
        }
        internal static bool HasChanges
        {
            get
            {
                if(Active!=null) return true;
                using(var root=RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,RegistryView.Registry64))
                using(var state=root.OpenSubKey(@"SOFTWARE\FontDesk\EnhancedFonts"))
                    return state!=null && (state.GetValue("RegistrationState")!=null || state.GetValue("RegistrationPending")!=null || state.GetValue("Pending")!=null);
            }
        }
        internal static async Task Run(string face, bool refresh, bool registration)
        {
            if (face != null) FontMapTransaction.ValidateFace(face);
            string argument = face == null ? "--restore-mappings" : "--apply-mappings " + Convert.ToBase64String(Encoding.UTF8.GetBytes(face));
            if (refresh) argument += " --refresh";
            if (face != null && registration) argument += " --registration";
            try
            {
                using (var process = Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, argument) {
                    UseShellExecute = true, Verb = "runas"
                }))
                {
                    await Task.Run(() => process.WaitForExit());
                    if (process.ExitCode != 0) throw new IOException("全局映射未完成。请查看管理员窗口中的具体原因。");
                }
            }
            catch (Win32Exception ex)
            {
                if (ex.NativeErrorCode == 1223) throw new OperationCanceledException("已取消管理员授权。");
                throw;
            }
        }
        internal static int Worker(string face, bool refresh, bool registration)
        {
            try
            {
                if (!new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))
                    throw new UnauthorizedAccessException("全局映射需要管理员权限。");
                using (var mutex = new Mutex(false, @"Global\FontDeskFontMappings"))
                {
                    bool owned = false;
                    try
                    {
                        try { owned = mutex.WaitOne(TimeSpan.FromSeconds(10)); }
                        catch (AbandonedMutexException) { owned = true; }
                        if (!owned) throw new IOException("另一个字体映射操作正在进行。");
                        string installed = face == null ? null : EnsureMachineFont(face);
                        using (var store = new RegistryFontMapStore())
                        {
                            FontMapTransaction.Recover(store);
                            string previous = store.Active;
                            if (face == null) FontMapTransaction.Restore(store);
                            else FontMapTransaction.Apply(store, face);
                            try
                            {
                                if (registration || FontRegistrations.HasBackup)
                                    FontRegistrations.Apply(installed, face == null || !registration);
                            }
                            catch
                            {
                                if (previous == null) FontMapTransaction.Restore(store);
                                else FontMapTransaction.Apply(store, previous);
                                throw;
                            }
                        }
                        if (refresh) FontLibrary.Broadcast();
                    }
                    finally { if (owned) mutex.ReleaseMutex(); }
                }
                return 0;
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show(ex.Message, "字选 · 全局映射", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
                return 1;
            }
        }
        internal static string EnsureMachineFont(string face)
        {
            FontMapTransaction.ValidateFace(face);
            string file = FindFont(Registry.LocalMachine, face);
            if (file != null) return file;
            file = FindFont(Registry.CurrentUser, face);
            if (file == null) throw new IOException("无法定位字体文件，请先安装该字体后重试。");
            if(!FontLibrary.ReadFaces(file).Any(names=>names.Contains(face,StringComparer.OrdinalIgnoreCase)))
                throw new IOException("字体文件不包含选择的字族。");
            if (!new[] {".ttf", ".otf", ".ttc"}.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase))
                throw new IOException("仅支持为所有账户安装 TTF、OTF 或 TTC 字体。");
            var hash = FontLibrary.Sha256(file);
            string target = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "FontDesk-" + hash + Path.GetExtension(file));
            bool copied = false, loaded = false;
            try
            {
                if (!File.Exists(target)) { File.Copy(file, target); copied = true; }
                if (FontLibrary.Sha256(target) != hash) throw new IOException("系统字体目录存在同名的异常文件。");
                if (FontLibrary.AddFontResourceExW(target, 0, IntPtr.Zero) == 0) throw new IOException("系统无法加载该字体。");
                loaded = true;
                using (var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (var fonts = root.OpenSubKey(FontLibrary.FontKey, true))
                    fonts.SetValue("FontDesk " + hash, Path.GetFileName(target));
                return target;
            }
            catch
            {
                if (loaded) FontLibrary.RemoveFontResourceExW(target, 0, IntPtr.Zero);
                if (copied) FontLibrary.TryDelete(target);
                throw;
            }
        }
        internal static string FindFont(RegistryKey hive, string face)
        {
            using (var fonts = hive.OpenSubKey(FontLibrary.FontKey))
            {
                if (fonts == null) return null;
                var values=fonts.GetValueNames().Select(name=>fonts.GetValue(name) as string).ToList();
                if(hive.Name=="HKEY_LOCAL_MACHINE")
                using(var state=hive.OpenSubKey(@"SOFTWARE\FontDesk\EnhancedFonts"))
                {
                    string original=state==null ? null : state.GetValue("RegistrationState") as string;
                    if(original!=null) values.AddRange(XElement.Parse(original).Elements("Font")
                        .Where(x=>(bool)x.Attribute("OriginalExists")).Select(x=>(string)x.Element("Original")));
                    string pending=state==null ? null : state.GetValue("RegistrationPending") as string;
                    if(pending!=null) values.AddRange(XElement.Parse(pending).Elements("Font")
                        .Where(x=>(bool)x.Attribute("BeforeExists")).Select(x=>(string)x.Element("Before")));
                }
                foreach (var value in values.Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    if (String.IsNullOrWhiteSpace(value)) continue;
                    var path = Path.IsPathRooted(value) ? value : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), value);
                    if (!File.Exists(path)) continue;
                    try
                    {
                        if (FontLibrary.ReadFaces(path).Any(names => names.Contains(face, StringComparer.OrdinalIgnoreCase))) return path;
                    }
                    catch (IOException) { }
                    catch (ArgumentException) { }
                }
            }
            return null;
        }
    }
}
