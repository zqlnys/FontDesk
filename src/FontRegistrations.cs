using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Microsoft.Win32;

namespace FontDesk
{
    internal static class FontRegistrations
    {
        private static readonly string[] Families = {
            "Segoe UI", "Microsoft YaHei", "SimSun", "SimHei", "Tahoma", "Microsoft Sans Serif"
        };
        internal static bool HasBackup
        {
            get
            {
                using (var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (var state = root.OpenSubKey(@"SOFTWARE\FontDesk\EnhancedFonts"))
                    return state != null && (state.GetValue("RegistrationState") != null || state.GetValue("RegistrationPending") != null);
            }
        }
        private static bool Managed(string name)
        {
            return Families.Any(f => name.StartsWith(f+" ",StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith(f+" &",StringComparison.OrdinalIgnoreCase));
        }
        private static string Read(RegistryKey key,string name)
        {
            var value=key.GetValue(name);
            if(value!=null && (key.GetValueKind(name)!=RegistryValueKind.String || !(value is string)))
                throw new IOException("不支持的字体登记类型："+name);
            return (string)value;
        }
        private static void Put(RegistryKey key,string name,string value)
        {
            if(value==null) key.DeleteValue(name,false); else key.SetValue(name,value);
        }
        private static string Value(XElement item,string field)
        {
            return (bool)item.Attribute(field+"Exists") ? (string)item.Element(field) : null;
        }
        internal static void Apply(string targetFile,bool restore,RegistryHive hive=RegistryHive.LocalMachine,
            string fontKey=FontLibrary.FontKey,string stateKey=@"SOFTWARE\FontDesk\EnhancedFonts")
        {
            using(var root=RegistryKey.OpenBaseKey(hive,RegistryView.Registry64))
            using(var fonts=root.OpenSubKey(fontKey,true))
            using(var state=root.CreateSubKey(stateKey))
            {
                var pending=state.GetValue("RegistrationPending") as string;
                if(pending!=null)
                {
                    var journal=XElement.Parse(pending);
                    foreach(var item in journal.Elements("Font"))
                    {
                        string name=(string)item.Attribute("name");
                        if(!Managed(name)) throw new IOException("字体登记日志包含未知项目。");
                        Put(fonts,name,Value(item,"Before"));
                    }
                    var previous=(string)journal.Element("Previous");
                    if(String.IsNullOrEmpty(previous)) state.DeleteValue("RegistrationState",false);
                    else state.SetValue("RegistrationState",previous);
                    state.DeleteValue("RegistrationPending",false);state.Flush();
                }
                var previousState=state.GetValue("RegistrationState") as string;
                var saved=previousState==null ? new XElement("Registrations") : XElement.Parse(previousState);
                foreach(var item in saved.Elements("Font"))
                {
                    string name=(string)item.Attribute("name");
                    if(!Managed(name) || Read(fonts,name)!=Value(item,"Applied"))
                        throw new IOException("字体登记已被其他程序更改，请先检查："+name);
                }
                if(!restore)
                {
                    foreach(var name in fonts.GetValueNames().Where(Managed))
                    {
                        if(name.IndexOf("Symbol",StringComparison.OrdinalIgnoreCase)>=0 ||
                            name.IndexOf("Emoji",StringComparison.OrdinalIgnoreCase)>=0 ||
                            name.IndexOf("Historic",StringComparison.OrdinalIgnoreCase)>=0) continue;
                        if(saved.Elements("Font").Any(x=>(string)x.Attribute("name")==name)) continue;
                        string before=Read(fonts,name);
                        saved.Add(new XElement("Font",new XAttribute("name",name),
                            new XAttribute("OriginalExists",before!=null),new XAttribute("AppliedExists",before!=null),
                            new XElement("Original",before??""),new XElement("Applied",before??"")));
                    }
                }
                var journalRoot=new XElement("Journal",new XElement("Previous",previousState??""));
                foreach(var item in saved.Elements("Font"))
                {
                    string before=Read(fonts,(string)item.Attribute("name"));
                    journalRoot.Add(new XElement("Font",new XAttribute("name",(string)item.Attribute("name")),
                        new XAttribute("BeforeExists",before!=null),new XElement("Before",before??"")));
                }
                state.SetValue("RegistrationPending",journalRoot.ToString(SaveOptions.DisableFormatting));state.Flush();
                try
                {
                    foreach(var item in saved.Elements("Font"))
                    {
                        string original=Value(item,"Original");
                        bool selected=original!=null && String.Equals(Path.GetFileName(original),Path.GetFileName(targetFile),StringComparison.OrdinalIgnoreCase);
                        string next=restore || selected ? original : "";
                        Put(fonts,(string)item.Attribute("name"),next);
                        item.SetAttributeValue("AppliedExists",next!=null);
                        item.SetElementValue("Applied",next??"");
                        if(Read(fonts,(string)item.Attribute("name"))!=next) throw new IOException("字体登记校验失败。");
                    }
                    if(restore) state.DeleteValue("RegistrationState",false);
                    else state.SetValue("RegistrationState",saved.ToString(SaveOptions.DisableFormatting));
                    state.DeleteValue("RegistrationPending",false);state.Flush();
                }
                catch
                {
                    foreach(var item in journalRoot.Elements("Font")) Put(fonts,(string)item.Attribute("name"),Value(item,"Before"));
                    if(previousState==null) state.DeleteValue("RegistrationState",false); else state.SetValue("RegistrationState",previousState);
                    state.DeleteValue("RegistrationPending",false);state.Flush();
                    throw;
                }
            }
        }
    }
}
