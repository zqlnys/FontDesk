using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace FontDesk
{
    internal sealed class FontJob
    {
        public string Id = Guid.NewGuid().ToString("N");
        public string Face, OwnerSid, FontFile;
        public bool Global, Force, Refresh, Restore;
        public int ProcessId;
        public long ProcessStarted;
    }
    internal sealed class FontJobResult
    {
        public bool Success;
        public string Message;
        public uint Controls;
    }
    internal static class FontJobs
    {
        private const string ResultKey=@"SOFTWARE\FontDesk\JobResults";
        internal static string Encode(FontJob job)
        {
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(job)));
        }
        private static string Quote(string text) { return "\""+text.Replace("\"","")+"\""; }
        internal static async Task<FontJobResult> Run(FontJob job,bool administrator,string nsudo)
        {
            job.OwnerSid=WindowsIdentity.GetCurrent().User.Value;
            if(!administrator && String.IsNullOrEmpty(nsudo))
            {
                var direct=await Task.Run(()=>Execute(job));
                return await CompleteUserSettings(job,direct);
            }
            if(job.Global && job.FontFile==null && !job.Restore)
                job.FontFile=EnhancedFonts.FindFont(Registry.LocalMachine,job.Face) ?? EnhancedFonts.FindFont(Registry.CurrentUser,job.Face);
            string executable=Assembly.GetExecutingAssembly().Location;
            string arguments="--font-job "+Encode(job);
            var info=new ProcessStartInfo(executable,arguments) {UseShellExecute=true,Verb="runas"};
            if(!String.IsNullOrEmpty(nsudo))
            {
                if(!File.Exists(nsudo)) throw new IOException("请先选择 NSudoLG.exe 或 NSudoLC.exe。");
                info.FileName=nsudo;
                info.Arguments="-U:T -P:E -Wait -ShowWindowMode:Hide "+Quote(executable)+" "+arguments;
            }
            try
            {
                using(var process=Process.Start(info)) await Task.Run(()=>process.WaitForExit());
            }
            catch(Win32Exception ex)
            {
                if(ex.NativeErrorCode==1223) throw new OperationCanceledException();
                throw;
            }
            using(var root=RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,RegistryView.Registry64))
            using(var key=root.OpenSubKey(ResultKey))
            {
                string json=key==null ? null : key.GetValue(job.Id) as string;
                if(json==null) throw new IOException("未收到字体任务的结果。请检查管理员授权或 NSudo 路径。");
                return await CompleteUserSettings(job,new JavaScriptSerializer().Deserialize<FontJobResult>(json));
            }
        }
        private static async Task<FontJobResult> CompleteUserSettings(FontJob job,FontJobResult result)
        {
            if(!job.Global || !result.Success) return result;
            try
            {
                await Task.Run(()=>{
                    var settings=new FontSettings(new WindowsDesktop(job.Refresh),FontLibrary.DataDir);
                    if(job.Restore) {if(settings.CanRestore) settings.Restore();}
                    else settings.Apply(job.Face);
                });
            }
            catch(Exception ex)
            {
                result.Success=false;
                result.Message="全局映射已完成，但当前用户界面字体未能更新："+ex.Message;
            }
            return result;
        }
        internal static int Worker(string encoded)
        {
            FontJob job=null;
            FontJobResult result;
            try
            {
                job=new JavaScriptSerializer().Deserialize<FontJob>(Encoding.UTF8.GetString(Convert.FromBase64String(encoded)));
                Guid id;
                if(!Guid.TryParseExact(job.Id,"N",out id)) throw new IOException("字体任务编号无效。");
                result=Execute(job);
            }
            catch(Exception ex) {result=new FontJobResult {Success=false,Message=ex.Message};}
            try
            {
                if(job!=null)
                using(var root=RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,RegistryView.Registry64))
                using(var key=root.CreateSubKey(ResultKey))
                {
                    key.SetValue(job.Id,new JavaScriptSerializer().Serialize(result));key.Flush();
                }
            }
            catch { return 1; }
            return result.Success ? 0 : 1;
        }
        private static FontJobResult Execute(FontJob job)
        {
            try
            {
                if(!job.Restore) FontMapTransaction.ValidateFace(job.Face);
                if(!job.Global)
                {
                    uint count=ProcessFonts.Apply(job.ProcessId,job.ProcessStarted,job.OwnerSid,job.Face,job.Refresh,job.Restore);
                    return new FontJobResult {Success=count>0,Controls=count,Message=count==0 ?
                        "目标进程没有可更新的 Win32/GDI 文本控件；可能使用 DirectWrite、WPF 或内置绘制。" :
                        "已"+(job.Restore ? "恢复 " : "更新 ")+count+" 个控件。"+(job.Refresh ? "已请求重绘。" : "未主动刷新，等待应用下次绘制。")};
                }
                using(var mutex=new Mutex(false,@"Global\FontDeskFontMappings"))
                {
                    bool owned=false;
                    try
                    {
                        try {owned=mutex.WaitOne(TimeSpan.FromSeconds(10));}
                        catch(AbandonedMutexException) {owned=true;}
                        if(!owned) throw new IOException("另一个全局字体任务正在进行。");
                        string file=job.Restore ? null : EnhancedFonts.EnsureMachineFont(job.Face,job.FontFile);
                        using(var store=new RegistryFontMapStore())
                        {
                            if(job.Restore)
                            {
                                FontRegistrations.Apply(null,true);
                                FontMapTransaction.Restore(store);
                            }
                            else
                            {
                                string before=store.Active;
                                FontMapTransaction.Apply(store,job.Face);
                                try {FontRegistrations.Apply(file,!job.Force);}
                                catch
                                {
                                    if(before==null) FontMapTransaction.Restore(store);
                                    else FontMapTransaction.Apply(store,before);
                                    throw;
                                }
                            }
                        }
                        if(job.Refresh) FontRefresh.Broadcast();
                    }
                    finally {if(owned) mutex.ReleaseMutex();}
                }
                return new FontJobResult {Success=true,Message=job.Restore ? "全局映射和强制登记已恢复。" :
                    (job.Force ? "全局映射和原字体登记替换已完成。" : "全局字体映射已完成。")+
                    (job.Refresh ? "已发送字体变化和设置变化通知。部分应用仍需重开或注销。" : "仅保存更改，未发送刷新通知。")};
            }
            catch(Exception ex) {return new FontJobResult {Success=false,Message=ex.Message};}
        }
    }
    internal static class FontRefresh
    {
        [System.Runtime.InteropServices.DllImport("user32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern bool SendNotifyMessageW(IntPtr window,uint message,IntPtr wp,IntPtr lp);
        internal static void Broadcast()
        {
            SendNotifyMessageW(new IntPtr(0xffff),0x001D,IntPtr.Zero,IntPtr.Zero);
            SendNotifyMessageW(new IntPtr(0xffff),0x001A,IntPtr.Zero,IntPtr.Zero);
        }
    }
}
