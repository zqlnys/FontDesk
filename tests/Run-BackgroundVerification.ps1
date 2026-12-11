param([Parameter(Mandatory=$true)][string]$Executable,
      [Parameter(Mandatory=$true)][string]$Destination,
      [ValidateSet('native-window','ui')][string]$Mode='native-window')
$ErrorActionPreference = 'Stop'
$executablePath = (Resolve-Path -LiteralPath $Executable).Path
$destinationPath = [IO.Path]::GetFullPath($Destination)
New-Item -ItemType Directory -Path $destinationPath -Force | Out-Null
if (-not ('FontDeskPrivateDesktop' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
public static class FontDeskPrivateDesktop {
    [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
    struct StartupInfo {
        public int Size; public string Reserved, Desktop, Title;
        public int X,Y,Width,Height,CharsX,CharsY,Fill,Flags;
        public short Show,ReservedSize; public IntPtr ReservedBytes,Input,Output,Error;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct ProcessInfo {public IntPtr Process,Thread;public int Id,ThreadId;}
    [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern IntPtr CreateDesktopW(string name,IntPtr device,IntPtr mode,int flags,uint access,IntPtr security);
    [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr desktop);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern bool CreateProcessW(string application,StringBuilder command,IntPtr processSecurity,
        IntPtr threadSecurity,bool inherit,uint flags,IntPtr environment,string directory,
        ref StartupInfo startup,out ProcessInfo process);
    [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr handle,uint milliseconds);
    [DllImport("kernel32.dll")] static extern bool GetExitCodeProcess(IntPtr process,out uint exitCode);
    [DllImport("kernel32.dll")] static extern bool TerminateProcess(IntPtr process,uint exitCode);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
    public static uint Run(string executable,string destination,string mode) {
        string name="FontDeskVerify_"+Guid.NewGuid().ToString("N");
        IntPtr desktop=CreateDesktopW(name,IntPtr.Zero,IntPtr.Zero,0,0x01ff,IntPtr.Zero);
        if(desktop==IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
        try {
            var startup=new StartupInfo {Size=Marshal.SizeOf(typeof(StartupInfo)),Desktop=name};
            ProcessInfo process;
            var command=new StringBuilder("\""+executable+"\" "+mode+" \""+destination+"\"");
            if(!CreateProcessW(executable,command,IntPtr.Zero,IntPtr.Zero,false,0x08000000,
                IntPtr.Zero,System.IO.Path.GetDirectoryName(executable),ref startup,out process))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            try {
                if(WaitForSingleObject(process.Process,45000)!=0) {
                    TerminateProcess(process.Process,1);
                    WaitForSingleObject(process.Process,5000);
                    throw new TimeoutException("后台界面验证超时。");
                }
                uint code;
                if(!GetExitCodeProcess(process.Process,out code)) throw new Win32Exception(Marshal.GetLastWin32Error());
                return code;
            } finally {CloseHandle(process.Thread);CloseHandle(process.Process);}
        } finally {CloseDesktop(desktop);}
    }
}
'@
}
$exitCode = [FontDeskPrivateDesktop]::Run($executablePath,$destinationPath,$Mode)
$logPath = Join-Path $destinationPath 'checks.log'
if (Test-Path -LiteralPath $logPath) { Get-Content -LiteralPath $logPath -Encoding UTF8 }
if ($exitCode -ne 0) { throw "后台验证失败，退出代码 $exitCode" }
