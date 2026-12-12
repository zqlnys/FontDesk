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
        private async void ConfirmEnhancement(bool restoreMappings,bool processMode=false)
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
            if(nsudoPath.Text==NSudoRuntime.BuiltIn) nsudoPath.Text="";
            Func<string> selectedLauncher=()=>String.IsNullOrWhiteSpace(nsudoPath.Text) ? NSudoRuntime.BuiltIn : nsudoPath.Text.Trim();
            Action reload = async () => {
                var reloadButton=(Button)options.FindName("ReloadProcesses");
                if(!reloadButton.IsEnabled) return;
                var selected=processes.SelectedItem as FontProcess;
                var hint=(TextBlock)options.FindName("ProcessHint");
                reloadButton.IsEnabled=false;hint.Text="正在读取运行中的程序…";
                try
                {
                    var running=await System.Threading.Tasks.Task.Run(()=>ProcessFonts.List());
                    processes.ItemsSource=running;
                    foreach(var candidate in running)
                        if(selected!=null && candidate.Id==selected.Id && candidate.Started==selected.Started)
                            processes.SelectedItem=candidate;
                    hint.Text=running.Length==0 ? "没有找到当前账户下可选的 64 位窗口程序。打开目标程序后刷新列表。" :
                        "共 "+running.Length+" 个程序。请选择目标，再执行注入或恢复。";
                }
                catch(Exception ex) {hint.Text="无法读取程序列表："+ex.Message;}
                finally {reloadButton.IsEnabled=true;}
            };
            Action scopeChanged = () => {
                bool isGlobal=global.IsChecked==true;
                ((StackPanel)options.FindName("ProcessPanel")).Visibility=isGlobal ? Visibility.Collapsed : Visibility.Visible;
                force.Visibility=isGlobal ? Visibility.Visible : Visibility.Collapsed;
                ((TextBlock)options.FindName("ProcessMethod")).Visibility=isGlobal ? Visibility.Collapsed : Visibility.Visible;
                ((TextBlock)options.FindName("MethodDescription")).Text=isGlobal ?
                    "全局映射；强制模式停用原字族登记，保留文件和恢复备份。首次覆盖更多应用通常需要注销。" :
                    "向选定进程加载字选 GDI 字体组件，更新已有控件。DirectWrite、WPF、网页及游戏自绘文字可能不受影响。";
                administrator.IsChecked=nsudo.IsChecked==true || isGlobal;
                var execute=(Button)dialog.FindName("Accept");
                execute.Content=restore.IsChecked==true ? "恢复" : (isGlobal ? "应用全局" : "注入字体");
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
            ((Button)options.FindName("BuiltInNSudo")).Click+=(s,e)=>nsudoPath.Text="";
            ((Button)options.FindName("NSudoLicense")).Click+=(s,e)=>{
                var license=Dialog("NSudo 开源许可");license.Owner=dialog;license.Width=570;
                ((StackPanel)license.FindName("Form")).Visibility=Visibility.Collapsed;
                var text=(TextBox)license.FindName("Document");
                using(var stream=System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("NSudo.LICENSE"))
                using(var reader=new System.IO.StreamReader(stream)) text.Text=reader.ReadToEnd();
                text.Visibility=Visibility.Visible;
                ((Button)license.FindName("Back")).Visibility=Visibility.Collapsed;
                var close=(Button)license.FindName("Accept");close.Content="关闭";
                close.Click+=(sender,args)=>FinishDialog(license,true);
                license.ShowDialog();
            };
            FontJob job=null;
            var ok=(Button)dialog.FindName("Accept");
            var verify=(Button)options.FindName("VerifyPermissions");
            verify.Click+=async(s,e)=>{
                var resultText=(TextBlock)options.FindName("PermissionResult");
                resultText.Visibility=Visibility.Visible;
                if(nsudo.IsChecked==true && selectedLauncher()!=NSudoRuntime.BuiltIn && !System.IO.File.Exists(selectedLauncher()))
                {resultText.Text="请先选择 NSudo 程序。";return;}
                verify.IsEnabled=false;ok.IsEnabled=false;
                resultText.Text="正在验证执行身份与系统写入权限…";
                try
                {
                    var result=await FontJobs.Run(new FontJob {Probe=true},administrator.IsChecked==true,
                        nsudo.IsChecked==true ? selectedLauncher() : null);
                    resultText.Text=result.Message;
                }
                catch(OperationCanceledException) {resultText.Text="已取消管理员授权。";}
                catch(Exception ex) {resultText.Text=ex.Message;}
                finally {verify.IsEnabled=true;ok.IsEnabled=true;}
            };
            restore.Checked+=(s,e)=>ok.Content="恢复";
            restore.Unchecked+=(s,e)=>ok.Content=global.IsChecked==true ? "应用全局" : "注入字体";
            ok.Content=restoreMappings ? "恢复" : "应用全局";
            ok.Click+=(s,e)=>{
                var selected=processes.SelectedItem as FontProcess;
                var error=(TextBlock)dialog.FindName("Feedback");
                if(global.IsChecked!=true && selected==null) {error.Text="请选择目标进程。";error.Visibility=Visibility.Visible;return;}
                if(nsudo.IsChecked==true && selectedLauncher()!=NSudoRuntime.BuiltIn && !System.IO.File.Exists(selectedLauncher())) {error.Text="请选择 NSudo 程序。";error.Visibility=Visibility.Visible;return;}
                if(font==null && global.IsChecked!=true) {error.Text="请先在主窗口选择字体。";error.Visibility=Visibility.Visible;return;}
                job=new FontJob {Face=font==null ? "Arial" : font.Face,Global=global.IsChecked==true,
                    Force=force.IsChecked==true,Refresh=((CheckBox)options.FindName("RefreshFont")).IsChecked==true,
                    Restore=restore.IsChecked==true,ProcessId=selected==null ? 0 : selected.Id,ProcessStarted=selected==null ? 0 : selected.Started};
                FinishDialog(dialog,true);
            };
            if(processMode) process.IsChecked=true;
            if(dialog.ShowDialog()!=true || job==null) return;
            await Run(async delegate {
                string launcher=nsudo.IsChecked==true ? selectedLauncher() : null;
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
