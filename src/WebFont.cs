using System;
using System.IO;
using System.Linq;
using System.Text;

namespace FontDesk
{
    // A declarative, CSS-only browser add-on. The user loads it in the browser.
    internal static class WebFont
    {
        internal const string Manifest = @"{
  ""manifest_version"": 3,
  ""name"": ""字选 · 网页字体"",
  ""description"": ""为普通网页正文使用指定的本机字体。只有样式表，不含脚本。"",
  ""version"": ""1.0.0"",
  ""content_scripts"": [{
    ""matches"": [""https://*/*"", ""http://*/*""],
    ""css"": [""font.css""],
    ""all_frames"": true
  }]
}";
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);
        internal static string Style(string family)
        {
            if (String.IsNullOrWhiteSpace(family) || family.Any(Char.IsControl))
                throw new ArgumentException("请先选择本机字体。");
            // Escape string delimiters even for locally imported display names.
            string escaped = family.Replace("\\","\\\\").Replace("\"","\\\"");
            const string targets = "p,div,span,article,section,main,header,footer,nav,aside,a,blockquote,li,td,th,dt,dd,label,h1,h2,h3,h4,h5,h6,strong,b,em,small,summary,figcaption";
            const string skip = @":where(pre,code,kbd,samp,svg,math,button,[contenteditable],[aria-hidden=true],[role=img],[class*=""icon"" i],[class*=""symbol"" i],[class*=""fa-""])";
            return "/* FontDesk: ordinary text, excluding code, icons and controls. */\n" +
                "html body :is(" + targets + "):not(" + skip + "):not(" + skip + " *) {\n" +
                "  font-family: \"" + escaped + "\", sans-serif !important;\n}\n";
        }

        internal static void Export(string directory, string family)
        {
            string style = Style(family);
            Directory.CreateDirectory(directory);
            if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0 ||
                Directory.EnumerateFileSystemEntries(directory).Any(f =>
                    (File.GetAttributes(f) & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0 ||
                    (Path.GetFileName(f)!="manifest.json" && Path.GetFileName(f)!="font.css")))
                throw new IOException("网页样式目录中有其他文件，已停止更新。");
            var manifest = Path.Combine(directory,"manifest.json");
            var css = Path.Combine(directory,"font.css");
            if (File.Exists(manifest) && File.ReadAllText(manifest).Replace("\r\n","\n") != Manifest.Replace("\r\n","\n"))
                throw new IOException("扩展清单已被更改，未覆盖文件。");
            if (!File.Exists(manifest)) File.WriteAllText(manifest,Manifest,Utf8);
            string stage = css + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(stage,style,Utf8);
                if (File.Exists(css)) File.Replace(stage,css,null);
                else File.Move(stage,css);
            }
            finally { FontLibrary.TryDelete(stage); }
        }
    }
}
