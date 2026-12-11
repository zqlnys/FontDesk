using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;

namespace FontDesk
{
    internal sealed class FontProcess
    {
        public int Id;
        public long Started;
        public string Name;
        public override string ToString() { return Name + " · PID " + Id; }
    }
    internal static class ProcessFonts
    {
        [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
        private struct Request
        {
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)] public string Face;
            public uint Refresh, Restore;
        }
        [DllImport("kernel32.dll",SetLastError=true)] private static extern IntPtr OpenProcess(uint access,bool inherit,int id);
        [DllImport("kernel32.dll",SetLastError=true)] private static extern bool CloseHandle(IntPtr handle);
        [DllImport("advapi32.dll",SetLastError=true)] private static extern bool OpenProcessToken(IntPtr process,uint access,out IntPtr token);
        [DllImport("kernel32.dll",SetLastError=true)] private static extern bool IsWow64Process(IntPtr process,out bool wow);
        [DllImport("kernel32.dll",SetLastError=true)] private static extern bool GetProcessTimes(IntPtr process,out long created,out long exited,out long kernel,out long user);
        [DllImport("kernel32.dll",SetLastError=true)] private static extern IntPtr VirtualAllocEx(IntPtr process,IntPtr address,UIntPtr size,uint allocation,uint protection);
        [DllImport("kernel32.dll",SetLastError=true)] private static extern bool VirtualFreeEx(IntPtr process,IntPtr address,UIntPtr size,uint free);
        [DllImport("kernel32.dll",SetLastError=true)] private static extern bool WriteProcessMemory(IntPtr process,IntPtr address,byte[] bytes,UIntPtr size,out UIntPtr written);
        [DllImport("kernel32.dll",SetLastError=true)] private static extern IntPtr CreateRemoteThread(IntPtr process,IntPtr attributes,UIntPtr stack,IntPtr start,IntPtr argument,uint flags,IntPtr id);
        [DllImport("kernel32.dll",SetLastError=true)] private static extern uint WaitForSingleObject(IntPtr handle,uint milliseconds);
        [DllImport("kernel32.dll",SetLastError=true)] private static extern bool GetExitCodeThread(IntPtr thread,out uint code);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] private static extern IntPtr GetModuleHandleW(string name);
        [DllImport("kernel32.dll",CharSet=CharSet.Ansi)] private static extern IntPtr GetProcAddress(IntPtr module,string name);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] private static extern IntPtr LoadLibraryExW(string path,IntPtr file,uint flags);
        [DllImport("kernel32.dll")] private static extern bool FreeLibrary(IntPtr module);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] private static extern uint GetModuleFileNameW(IntPtr module,StringBuilder path,int size);
        [DllImport("kernel32.dll",SetLastError=true)] private static extern bool GetModuleHandleExW(uint flags,IntPtr address,out IntPtr module);
        private static readonly string[] Critical = {"system","idle","csrss","wininit","winlogon","lsass","services","smss","svchost","dwm","fontdrvhost"};

        internal static string Owner(IntPtr handle)
        {
            IntPtr token;
            if(!OpenProcessToken(handle,8,out token)) throw new Win32Exception(Marshal.GetLastWin32Error());
            try { using(var identity=new WindowsIdentity(token)) return identity.User.Value; }
            finally {CloseHandle(token);}
        }
        internal static FontProcess[] List()
        {
            string user=WindowsIdentity.GetCurrent().User.Value;
            int ownId=Process.GetCurrentProcess().Id;
            var items=new System.Collections.Generic.List<FontProcess>();
            foreach(var process in Process.GetProcesses())
            using(process)
            {
                try
                {
                    if(process.Id==ownId || process.SessionId==0 || process.MainWindowHandle==IntPtr.Zero ||
                        Critical.Contains(process.ProcessName.ToLowerInvariant())) continue;
                    var handle=OpenProcess(0x1000,false,process.Id);
                    if(handle==IntPtr.Zero) continue;
                    try
                    {
                        bool wow;
                        if(Owner(handle)!=user || !IsWow64Process(handle,out wow) || wow) continue;
                    }
                    finally {CloseHandle(handle);}
                    items.Add(new FontProcess {Id=process.Id,Started=process.StartTime.ToUniversalTime().Ticks,Name=process.ProcessName});
                }
                catch(Win32Exception) {}
                catch(InvalidOperationException) {}
            }
            return items.OrderBy(p=>p.Name).ToArray();
        }
        private static IntPtr ModuleBase(Process process,string filename)
        {
            process.Refresh();
            foreach(ProcessModule module in process.Modules)
                if(String.Equals(module.ModuleName,filename,StringComparison.OrdinalIgnoreCase)) return module.BaseAddress;
            return IntPtr.Zero;
        }
        private static IntPtr RemoteLoader(Process process)
        {
            var address=GetProcAddress(GetModuleHandleW("kernel32.dll"),"LoadLibraryW");
            IntPtr owner;
            if(!GetModuleHandleExW(6,address,out owner)) throw new Win32Exception(Marshal.GetLastWin32Error());
            var name=new StringBuilder(1024);
            GetModuleFileNameW(owner,name,name.Capacity);
            var remote=ModuleBase(process,Path.GetFileName(name.ToString()));
            if(remote==IntPtr.Zero) throw new IOException("目标进程未加载系统模块。");
            return new IntPtr(remote.ToInt64()+address.ToInt64()-owner.ToInt64());
        }
        private static uint Invoke(IntPtr process,IntPtr function,byte[] bytes)
        {
            var memory=VirtualAllocEx(process,IntPtr.Zero,(UIntPtr)bytes.Length,0x3000,4);
            if(memory==IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
            bool release=true;
            try
            {
                UIntPtr written;
                if(!WriteProcessMemory(process,memory,bytes,(UIntPtr)bytes.Length,out written) || written.ToUInt64()!=(ulong)bytes.Length)
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                var thread=CreateRemoteThread(process,IntPtr.Zero,UIntPtr.Zero,function,memory,0,IntPtr.Zero);
                if(thread==IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
                try
                {
                    if(WaitForSingleObject(thread,30000)!=0)
                    {
                        release=false;
                        throw new IOException("目标进程响应超时，操作可能仍在完成。请稍后检查或恢复。");
                    }
                    uint code;
                    if(!GetExitCodeThread(thread,out code)) throw new Win32Exception(Marshal.GetLastWin32Error());
                    return code;
                }
                finally {CloseHandle(thread);}
            }
            finally {if(release) VirtualFreeEx(process,memory,UIntPtr.Zero,0x8000);}
        }
        private static string Payload()
        {
            byte[] bytes;
            using(var resource=Assembly.GetExecutingAssembly().GetManifestResourceStream("ProcessFont.x64.dll"))
            using(var stream=new MemoryStream()) {resource.CopyTo(stream);bytes=stream.ToArray();}
            string hash;
            using(var sha=System.Security.Cryptography.SHA256.Create())
                hash=BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","");
            bool admin=new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
            string root=admin ? Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles) : FontLibrary.DataDir;
            string folder=Path.Combine(root,"FontDeskNative",hash);
            Directory.CreateDirectory(folder);
            string path=Path.Combine(folder,"ProcessFont.x64.dll");
            if(!File.Exists(path)) File.WriteAllBytes(path,bytes);
            if(FontLibrary.Sha256(path)!=hash.ToLowerInvariant()) throw new IOException("进程字体组件校验失败。");
            return path;
        }
        internal static uint Apply(int id,long started,string owner,string face,bool refresh,bool restore)
        {
            FontMapTransaction.ValidateFace(face);
            if(IntPtr.Size!=8) throw new IOException("指定进程模式需要 64 位字选。");
            using(var process=Process.GetProcessById(id))
            {
                if(process.StartTime.ToUniversalTime().Ticks!=started) throw new IOException("该进程已退出或被替换，请重新选择。");
                if(process.SessionId==0 || Critical.Contains(process.ProcessName.ToLowerInvariant())) throw new IOException("不支持此系统进程。");
                var handle=OpenProcess(0x43A,false,id);
                if(handle==IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
                try
                {
                    long created,exited,kernel,user;
                    if(!GetProcessTimes(handle,out created,out exited,out kernel,out user) || DateTime.FromFileTimeUtc(created).Ticks!=started)
                        throw new IOException("目标进程已经改变，请刷新列表重新选择。");
                    if(Owner(handle)!=owner) throw new IOException("目标进程所属账户已改变。");
                    bool wow;
                    if(!IsWow64Process(handle,out wow) || wow) throw new IOException("当前支持 64 位 Win32/GDI 应用。");
                    string path=Payload();
                    var remote=ModuleBase(process,"ProcessFont.x64.dll");
                    if(remote!=IntPtr.Zero)
                    {
                        var loaded=process.Modules.Cast<ProcessModule>().Single(m=>m.BaseAddress==remote);
                        if(FontLibrary.Sha256(loaded.FileName)!=FontLibrary.Sha256(path))
                            throw new IOException("该进程已加载其他版本的字选字体组件，请重开目标应用后再试。");
                    }
                    if(remote==IntPtr.Zero)
                    {
                        Invoke(handle,RemoteLoader(process),Encoding.Unicode.GetBytes(path+"\0"));
                        remote=ModuleBase(process,"ProcessFont.x64.dll");
                        if(remote==IntPtr.Zero) throw new IOException("目标进程未加载字体组件，可能不允许注入。");
                    }
                    var local=LoadLibraryExW(path,IntPtr.Zero,1);
                    if(local==IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
                    try
                    {
                        var export=GetProcAddress(local,"FontDeskApply");
                        if(export==IntPtr.Zero) throw new IOException("进程字体组件缺少入口。");
                        var function=new IntPtr(remote.ToInt64()+export.ToInt64()-local.ToInt64());
                        var request=new Request {Face=face,Refresh=refresh ? 1u : 0u,Restore=restore ? 1u : 0u};
                        int size=Marshal.SizeOf(request);
                        var buffer=Marshal.AllocHGlobal(size);
                        try
                        {
                            Marshal.StructureToPtr(request,buffer,false);
                            var bytes=new byte[size];Marshal.Copy(buffer,bytes,0,size);
                            uint count=Invoke(handle,function,bytes);
                            if((count & 0x80000000)!=0) throw new IOException("进程字体组件忙，请稍后重试。");
                            return count;
                        }
                        finally {Marshal.FreeHGlobal(buffer);}
                    }
                    finally {FreeLibrary(local);}
                }
                finally {CloseHandle(handle);}
            }
        }
    }
}
