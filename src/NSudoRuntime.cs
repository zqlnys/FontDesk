using System;
using System.ComponentModel;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace FontDesk
{
    internal static class NSudoRuntime
    {
        internal const string BuiltIn="@builtin";
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        private static extern IntPtr LoadLibraryExW(string file,IntPtr reserved,uint flags);
        [DllImport("kernel32.dll",CharSet=CharSet.Ansi,SetLastError=true)]
        private static extern IntPtr GetProcAddress(IntPtr module,string name);
        [DllImport("kernel32.dll")] private static extern bool FreeLibrary(IntPtr module);
        [UnmanagedFunctionPointer(CallingConvention.Winapi,CharSet=CharSet.Unicode)]
        private delegate int CreateFontWorker(int user,int privileges,int integrity,int priority,int show,
            uint wait,[MarshalAs(UnmanagedType.Bool)]bool newConsole,string command,string directory);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate IntPtr ReadLog();
        private static string Extract()
        {
            byte[] bytes;
            using(var resource=Assembly.GetExecutingAssembly().GetManifestResourceStream("NSudoAPI.x64.dll"))
            using(var memory=new MemoryStream()) {resource.CopyTo(memory);bytes=memory.ToArray();}
            string hash;
            using(var sha=SHA256.Create()) hash=BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();
            string folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"FontDeskNative",hash);
            Directory.CreateDirectory(folder);
            string path=Path.Combine(folder,"NSudoAPI.dll");
            if(!File.Exists(path)) File.WriteAllBytes(path,bytes);
            if(FontLibrary.Sha256(path)!=hash) throw new IOException("NSudo 组件校验失败。");
            return path;
        }
        internal static int LaunchFontWorker(FontJob job,out string diagnostic)
        {
            var module=LoadLibraryExW(Extract(),IntPtr.Zero,0x1100);
            if(module==IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
            try
            {
                var createAddress=GetProcAddress(module,"NSudoCreateProcess");
                var logAddress=GetProcAddress(module,"NSudoReadLog");
                if(createAddress==IntPtr.Zero || logAddress==IntPtr.Zero) throw new IOException("NSudo 组件入口缺失。");
                var create=(CreateFontWorker)Marshal.GetDelegateForFunctionPointer(createAddress,typeof(CreateFontWorker));
                var read=(ReadLog)Marshal.GetDelegateForFunctionPointer(logAddress,typeof(ReadLog));
                string executable=Assembly.GetExecutingAssembly().Location;
                int result=create(1,1,5,2,2,90000,false,"\""+executable+"\" --font-job "+FontJobs.Encode(job),
                    Path.GetDirectoryName(executable));
                diagnostic=Marshal.PtrToStringUni(read())??"";
                return result;
            }
            finally {FreeLibrary(module);}
        }
    }
}
