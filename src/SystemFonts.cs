using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Xml.Linq;

namespace FontDesk
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct LogFont
    {
        public int Height, Width, Escapement, Orientation, Weight;
        public byte Italic, Underline, StrikeOut, Charset, OutPrecision, ClipPrecision, Quality, PitchAndFamily;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Face;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct Metrics
    {
        public uint Size;
        public int Border, ScrollWidth, ScrollHeight, CaptionWidth, CaptionHeight;
        public LogFont Caption;
        public int SmallCaptionWidth, SmallCaptionHeight;
        public LogFont SmallCaption;
        public int MenuWidth, MenuHeight;
        public LogFont Menu, Status, Message;
        public int PaddedBorder;
    }

    internal struct DesktopFonts
    {
        public Metrics Metrics;
        public LogFont Icon;
        public LogFont[] Roles { get { return new[] { Metrics.Caption, Metrics.SmallCaption, Metrics.Menu, Metrics.Status, Metrics.Message, Icon }; } }
        public DesktopFonts WithFaces(LogFont[] faces)
        {
            DesktopFonts copy = this;
            SetFace(ref copy.Metrics.Caption, faces[0]);
            SetFace(ref copy.Metrics.SmallCaption, faces[1]);
            SetFace(ref copy.Metrics.Menu, faces[2]);
            SetFace(ref copy.Metrics.Status, faces[3]);
            SetFace(ref copy.Metrics.Message, faces[4]);
            SetFace(ref copy.Icon, faces[5]);
            return copy;
        }
        private static void SetFace(ref LogFont target, LogFont source)
        {
            target.Face = source.Face;
            target.Charset = source.Charset;
        }
    }

    internal interface IDesktop
    {
        DesktopFonts Read();
        void SetMetrics(Metrics metrics);
        void SetIcon(LogFont icon);
    }

    internal sealed class WindowsDesktop : IDesktop
    {
        private readonly uint updateFlags;
        public WindowsDesktop(bool notify = true) { updateFlags = notify ? 3u : 1u; }
        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
        private static extern bool SpiMetrics(uint action, uint bytes, ref Metrics metrics, uint flags);
        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
        private static extern bool SpiFont(uint action, uint bytes, ref LogFont font, uint flags);

        public DesktopFonts Read()
        {
            var value = new DesktopFonts();
            value.Metrics.Size = (uint)Marshal.SizeOf(typeof(Metrics));
            if (!SpiMetrics(0x29, value.Metrics.Size, ref value.Metrics, 0) ||
                !SpiFont(0x1F, (uint)Marshal.SizeOf(typeof(LogFont)), ref value.Icon, 0))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            return value;
        }
        public void SetMetrics(Metrics value)
        {
            if (!SpiMetrics(0x2A, value.Size, ref value, updateFlags)) throw new Win32Exception(Marshal.GetLastWin32Error());
        }
        public void SetIcon(LogFont value)
        {
            if (!SpiFont(0x22, (uint)Marshal.SizeOf(typeof(LogFont)), ref value, updateFlags)) throw new Win32Exception(Marshal.GetLastWin32Error());
        }
    }

    internal sealed class FontSettings
    {
        private static readonly string[] Roles = { "Caption", "SmallCaption", "Menu", "Status", "Message", "Icon" };
        private readonly IDesktop desktop;
        private readonly string backup;
        public FontSettings(IDesktop desktop, string directory)
        {
            this.desktop = desktop;
            backup = Path.Combine(directory, "original-fonts.xml");
        }
        public bool CanRestore { get { return File.Exists(backup); } }
        public DesktopFonts Current { get { return desktop.Read(); } }
        internal static bool SameFaces(LogFont[] left, LogFont[] right)
        {
            return left.Length == right.Length && left.Zip(right, (a,b) =>
                String.Equals(a.Face, b.Face, StringComparison.OrdinalIgnoreCase) && a.Charset == b.Charset).All(x => x);
        }
        private static void Validate(string face)
        {
            if (String.IsNullOrWhiteSpace(face) || face.Length > 31 || face.Any(Char.IsControl))
                throw new InvalidDataException("字体名称不适用于 Windows 界面。");
        }
        private LogFont[] LoadOriginal()
        {
            var xml = XElement.Load(backup);
            if (xml.Name != "OriginalFonts" || (string)xml.Attribute("version") != "1")
                throw new InvalidDataException("原字体备份格式无效。");
            return Roles.Select(role => {
                var el = xml.Elements(role).Single();
                var face = (string)el.Attribute("face");
                Validate(face);
                return new LogFont { Face = face, Charset = Byte.Parse((string)el.Attribute("charset")) };
            }).ToArray();
        }
        private void EnsureBackup(LogFont[] original)
        {
            if (!CanRestore)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(backup));
                var temp = backup + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    var root = new XElement("OriginalFonts", new XAttribute("version", 1));
                    for (int i = 0; i < Roles.Length; i++)
                    {
                        Validate(original[i].Face);
                        root.Add(new XElement(Roles[i], new XAttribute("face", original[i].Face), new XAttribute("charset", original[i].Charset)));
                    }
                    root.Save(temp);
                    File.Move(temp, backup);
                }
                finally { if (File.Exists(temp)) File.Delete(temp); }
            }
            LoadOriginal();
        }
        public void Apply(string face)
        {
            Validate(face);
            var before = desktop.Read();
            EnsureBackup(before.Roles);
            Write(before, Enumerable.Repeat(new LogFont { Face = face, Charset = 1 }, Roles.Length).ToArray());
        }
        public void Restore()
        {
            Write(desktop.Read(), LoadOriginal());
        }
        private void Write(DesktopFonts before, LogFont[] faces)
        {
            if (SameFaces(before.Roles, faces)) return;
            var next = before.WithFaces(faces);
            bool changedMetrics = false, changedIcon = false;
            try
            {
                desktop.SetMetrics(next.Metrics);
                changedMetrics = true;
                desktop.SetIcon(next.Icon);
                changedIcon = true;
                if (!SameFaces(desktop.Read().Roles, faces)) throw new IOException("Windows 返回的字体与选择不一致。");
            }
            catch (Exception error)
            {
                try
                {
                    if (changedMetrics) desktop.SetMetrics(before.Metrics);
                    if (changedIcon) desktop.SetIcon(before.Icon);
                }
                catch (Exception rollback) { throw new IOException("应用未完成，可点击「恢复原字体」重试。 " + rollback.Message, error); }
                throw;
            }
        }
    }
}
