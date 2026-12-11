using System;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Threading;
using Microsoft.Win32;

namespace FontDesk
{
    internal static class FontDiagnostics
    {
        private static void CheckUnchangedWrite(RegistryKey root,string path)
        {
            using(var key=root.OpenSubKey(path,true))
            {
                if(key==null) throw new IOException("无法打开系统字体登记。");
                string name=key.GetValueNames().OrderBy(n=>n,StringComparer.Ordinal).FirstOrDefault(n=>
                    key.GetValueKind(n)==RegistryValueKind.String && !String.IsNullOrEmpty(key.GetValue(n) as string));
                if(name==null) throw new IOException("系统字体登记缺少可验证的字符串项。");
                string value=(string)key.GetValue(name,null,RegistryValueOptions.DoNotExpandEnvironmentNames);
                key.SetValue(name,value,RegistryValueKind.String);key.Flush();
                if((string)key.GetValue(name,null,RegistryValueOptions.DoNotExpandEnvironmentNames)!=value)
                    throw new IOException("系统字体登记回读不一致，请检查其他字体管理程序。");
            }
        }

        internal static FontJobResult Check(bool requireTrustedInstaller)
        {
            using(var identity=WindowsIdentity.GetCurrent())
            {
                var principal=new WindowsPrincipal(identity);
                if(!principal.IsInRole(WindowsBuiltInRole.Administrator))
                    throw new UnauthorizedAccessException("验证全局写入需要管理员 UAC 授权。");
                bool trustedInstaller=principal.IsInRole((SecurityIdentifier)
                    new NTAccount("NT SERVICE","TrustedInstaller").Translate(typeof(SecurityIdentifier)));
                if(requireTrustedInstaller && !trustedInstaller)
                    throw new UnauthorizedAccessException("NSudo 未提供启用的 TrustedInstaller 身份。");
                using(var mutex=new Mutex(false,@"Global\FontDeskFontMappings"))
                {
                    bool owned=false;
                    try
                    {
                        try {owned=mutex.WaitOne(TimeSpan.FromSeconds(10));}
                        catch(AbandonedMutexException) {owned=true;}
                        if(!owned) throw new IOException("另一个全局字体任务正在进行。");
                        using(var root=RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,RegistryView.Registry64))
                        {
                            CheckUnchangedWrite(root,RegistryFontMapStore.MapPath);
                            CheckUnchangedWrite(root,FontLibrary.FontKey);
                            string testPath=@"SOFTWARE\FontDesk\Diagnostics\"+Guid.NewGuid().ToString("N");
                            try
                            {
                                using(var maps=root.CreateSubKey(testPath+@"\Maps"))
                                    maps.SetValue("MS Shell Dlg","Original Font");
                                using(var store=new RegistryFontMapStore(RegistryHive.LocalMachine,
                                    testPath+@"\Maps",testPath+@"\MapState"))
                                {
                                    FontMapTransaction.Apply(store,"Segoe UI");
                                    if(store.Read("MS Shell Dlg")!="Segoe UI") throw new IOException("全局映射验证失败。");
                                    FontMapTransaction.Restore(store);
                                    if(store.Active!=null || store.Read("MS Shell Dlg")!="Original Font")
                                        throw new IOException("全局映射恢复验证失败。");
                                }
                                using(var fonts=root.CreateSubKey(testPath+@"\Fonts"))
                                {
                                    fonts.SetValue("Segoe UI (TrueType)","segoeui.ttf");
                                    fonts.SetValue("Tahoma (TrueType)","tahoma.ttf");
                                }
                                FontRegistrations.Apply("tahoma.ttf",false,RegistryHive.LocalMachine,
                                    testPath+@"\Fonts",testPath+@"\RegistrationState");
                                using(var fonts=root.OpenSubKey(testPath+@"\Fonts"))
                                    if((string)fonts.GetValue("Segoe UI (TrueType)")!="" ||
                                        (string)fonts.GetValue("Tahoma (TrueType)")!="tahoma.ttf")
                                        throw new IOException("强制登记验证失败。");
                                FontRegistrations.Apply(null,true,RegistryHive.LocalMachine,
                                    testPath+@"\Fonts",testPath+@"\RegistrationState");
                                using(var fonts=root.OpenSubKey(testPath+@"\Fonts"))
                                    if((string)fonts.GetValue("Segoe UI (TrueType)")!="segoeui.ttf")
                                        throw new IOException("强制登记恢复验证失败。");
                            }
                            finally {root.DeleteSubKeyTree(testPath,false);}
                        }
                    }
                    finally {if(owned) mutex.ReleaseMutex();}
                }
                return new FontJobResult {Success=true,Message=
                    (trustedInstaller ? "TrustedInstaller 身份已验证。" : "管理员身份已验证。")+
                    "系统字体映射和登记的同值写入、回读通过；HKLM 隔离事务的替换和恢复通过。当前字体配置保持原值。"};
            }
        }
    }
}
