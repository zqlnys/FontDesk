using System;
using System.Windows;
using System.Windows.Controls;

namespace FontDesk
{
    internal sealed partial class MainView
    {
        private void UpdateEnhancedState()
        {
            string active = EnhancedFonts.Active;
            Element<TextBlock>("EnhancedState").Text = active == null ? "兼容系统字体映射的第三方应用" : "映射字体　" + active + " · 重开应用或注销后生效";
            Element<Button>("RestoreEnhanced").IsEnabled = !busy && EnhancedFonts.HasChanges;
        }
        private async void ConfirmEnhancement(bool restoreMappings)
        {
            var remote = list.SelectedItem as CatalogFont;
            var font = list.SelectedItem as FontItem ?? Installed(remote);
            if (busy || (!restoreMappings && font == null)) return;
            var dialog = Dialog("字体高级应用");
            dialog.Width = Math.Min(610,SystemParameters.WorkArea.Width);
            dialog.MaxHeight = SystemParameters.WorkArea.Height - 30;
            var form = (StackPanel)dialog.FindName("Form");
            form.Children.Clear();
            var options = Resource<Grid>("AdvancedFontOptions.xaml");
            form.Children.Add(new ScrollViewer {Content=options,MaxHeight=Math.Max(300,SystemParameters.WorkArea.Height-190),VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
            ((TextBlock)options.FindName("ChosenFont")).Text = font == null ? "恢复字体配置" : "当前字体　" + font.Title;
            var global = (RadioButton)options.FindName("GlobalScope");
            var process = (RadioButton)options.FindName("ProcessScope");
            var processes = (ListBox)options.FindName("Processes");
            var restore = (CheckBox)options.FindName("RestoreOperation");
            var force = (CheckBox)options.FindName("ForceRegistration");
            var administrator = (CheckBox)options.FindName("Administrator");
            var nsudo = (CheckBox)options.FindName("UseNSudo");
            var nsudoPath = (TextBox)options.FindName("NSudoPath");
            restore.IsChecked = restoreMappings;
            restore.Checked+=(s,e)=>force.IsEnabled=false;
            restore.Unchecked+=(s,e)=>force.IsEnabled=true;
            force.IsEnabled=!restoreMappings;
            string config = System.IO.Path.Combine(FontLibrary.DataDir,"nsudo-path.txt");
            if (System.IO.File.Exists(config)) nsudoPath.Text=System.IO.File.ReadAllText(config);
            Action reload = async () => {
                ((Button)options.FindName("ReloadProcesses")).IsEnabled=false;
                try { processes.ItemsSource=await System.Threading.Tasks.Task.Run(()=>ProcessFonts.List()); if(processes.Items.Count>0) processes.SelectedIndex=0; }
                finally {((Button)options.FindName("ReloadProcesses")).IsEnabled=true;}
            };
            Action scopeChanged = () => {
                bool isGlobal=global.IsChecked==true;
                ((StackPanel)options.FindName("ProcessPanel")).Visibility=isGlobal ? Visibility.Collapsed : Visibility.Visible;
                force.Visibility=isGlobal ? Visibility.Visible : Visibility.Collapsed;
                ((TextBlock)options.FindName("MethodDescription")).Text=isGlobal ?
                    "全局映射；强制模式停用原字族登记，保留文件和恢复备份。首次覆盖更多应用通常需要注销。" :
                    "向选定进程加载字选 GDI 字体组件，更新已有控件。DirectWrite、WPF、网页及游戏自绘文字可能不受影响。";
                administrator.IsChecked=nsudo.IsChecked==true || isGlobal;
                if(!isGlobal) reload();
            };
            global.Checked+=(s,e)=>scopeChanged();
            process.Checked+=(s,e)=>scopeChanged();
            nsudo.Checked+=(s,e)=>{
                ((DockPanel)options.FindName("NSudoPanel")).Visibility=Visibility.Visible;
                administrator.IsChecked=true;administrator.IsEnabled=false;
            };
            nsudo.Unchecked+=(s,e)=>{
                ((DockPanel)options.FindName("NSudoPanel")).Visibility=Visibility.Collapsed;
                administrator.IsEnabled=true;
            };
            ((Button)options.FindName("ReloadProcesses")).Click+=(s,e)=>reload();
            ((Button)options.FindName("ChooseNSudo")).Click+=(s,e)=>{
                var picker=new Microsoft.Win32.OpenFileDialog {Title="选择可信来源的 NSudo",Filter="NSudo 可执行程序|NSudo*.exe"};
                if(picker.ShowDialog(dialog)==true) nsudoPath.Text=picker.FileName;
            };
            FontJob job=null;
            var ok=(Button)dialog.FindName("Accept");
            var verify=(Button)options.FindName("VerifyPermissions");
            verify.Click+=async(s,e)=>{
                var resultText=(TextBlock)options.FindName("PermissionResult");
                resultText.Visibility=Visibility.Visible;
                if(nsudo.IsChecked==true && !System.IO.File.Exists(nsudoPath.Text))
                {resultText.Text="请先选择 NSudo 程序。";return;}
                verify.IsEnabled=false;ok.IsEnabled=false;
                resultText.Text="正在验证执行身份与系统写入权限…";
                try
                {
                    var result=await FontJobs.Run(new FontJob {Probe=true},administrator.IsChecked==true,
                        nsudo.IsChecked==true ? nsudoPath.Text : null);
                    resultText.Text=result.Message;
                }
                catch(OperationCanceledException) {resultText.Text="已取消管理员授权。";}
                catch(Exception ex) {resultText.Text=ex.Message;}
                finally {verify.IsEnabled=true;ok.IsEnabled=true;}
            };
            ok.Content="执行";
            ok.Click+=(s,e)=>{
                var selected=processes.SelectedItem as FontProcess;
                var error=(TextBlock)dialog.FindName("Feedback");
                if(global.IsChecked!=true && selected==null) {error.Text="请选择目标进程。";error.Visibility=Visibility.Visible;return;}
                if(nsudo.IsChecked==true && !System.IO.File.Exists(nsudoPath.Text)) {error.Text="请选择 NSudo 程序。";error.Visibility=Visibility.Visible;return;}
                if(font==null && global.IsChecked!=true) {error.Text="请先在主窗口选择字体。";error.Visibility=Visibility.Visible;return;}
                job=new FontJob {Face=font==null ? "Arial" : font.Face,Global=global.IsChecked==true,
                    Force=force.IsChecked==true,Refresh=((CheckBox)options.FindName("RefreshFont")).IsChecked==true,
                    Restore=restore.IsChecked==true,ProcessId=selected==null ? 0 : selected.Id,ProcessStarted=selected==null ? 0 : selected.Started};
                FinishDialog(dialog,true);
            };
            if(dialog.ShowDialog()!=true || job==null) return;
            await Run(async delegate {
                string launcher=nsudo.IsChecked==true ? nsudoPath.Text : null;
                if(launcher!=null) {System.IO.Directory.CreateDirectory(FontLibrary.DataDir);System.IO.File.WriteAllText(config,launcher);}
                status.Text="正在执行字体任务…";
                var result=await FontJobs.Run(job,administrator.IsChecked==true,launcher);
                if(job.Global) ReadCurrent();
                UpdateEnhancedState();
                status.Text=(result.Success ? "" : "操作未完成：")+result.Message;
            });
        }
    }
}
