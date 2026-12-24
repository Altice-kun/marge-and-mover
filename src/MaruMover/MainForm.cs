using System.Runtime.InteropServices;
using System.Text.Json;

namespace MaruMover;

internal sealed class MainForm : Form
{
    readonly TextBox source=new(), destination=new(), extensions=new(){Text=".txt, .md, .csv"};
    readonly CheckBox recursive=new(){Text="サブフォルダーも含める"};
    readonly RadioButton move=new(){Text="移動",Checked=true}, copy=new(){Text="コピー"};
    readonly RadioButton dirHeading=new(){Text="元ディレクトリ名で区切る",Checked=true}, contentHeading=new(){Text="内容から見出しを生成"};
    readonly TextBox log=new(){Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,Dock=DockStyle.Fill};
    readonly Label status=new(){AutoSize=true,Text="移動元と移動先を指定してください。"};
    readonly Button preview=new(){Text="プレビュー",AutoSize=true}, swapPaths=new(){Text="入れ替え",AutoSize=true}, openDestination=new(){Text="移動先を開く",AutoSize=true};
    readonly Button utilities=new(){Text="便利ツールを開く",AutoSize=true}, appIcon=new(){Text="アプリアイコン",AutoSize=true};
    readonly MenuStrip menuBar=new();
    readonly Button run=new(){Text="実行",AutoSize=true}, undo=new(){Text="元に戻す (0/10)",AutoSize=true,Enabled=false}, update=new(){Text="アップデート確認",AutoSize=true};
    readonly ProgressBar bar=new(){Dock=DockStyle.Fill,Visible=false};
    readonly ComboBox language=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=190};
    readonly Label sourceLabel=new(){AutoSize=true,Anchor=AnchorStyles.Left};
    readonly Label destinationLabel=new(){AutoSize=true,Anchor=AnchorStyles.Left};
    readonly Label extensionLabel=new(){AutoSize=true,Anchor=AnchorStyles.Left};
    readonly GroupBox optionsBox=new(){Dock=DockStyle.Fill};
    readonly FileMergeService service=new();
    readonly Updater updater=new();
    readonly List<List<OperationChange>> history=new();
    readonly string historyFile=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MaruMover","undo-history.json");
    static readonly JsonSerializerOptions JsonOptions=new(){WriteIndented=false};
    readonly NotifyIcon trayIcon=new();
    readonly ContextMenuStrip trayMenu=new();
    readonly ResourceMonitorForm resourceMonitor=new();
    Icon? originalTrayIcon;
    Icon? metricsTrayIcon;
    ToolStripMenuItem resourceMenuItem=null!;
    ToolStripMenuItem startupMenuItem=null!;
    bool exitRequested;

    public MainForm()
    {
        Text=Localization.Get("app.title"); Width=900; Height=700; MinimumSize=new Size(720,580); StartPosition=FormStartPosition.CenterScreen;
        Font=new Font("Segoe UI",9F); BackColor=Color.FromArgb(246,248,251);
        LoadHistory();
        LoadAppIcon();
        Build(); ApplyLanguage();
        foreach(var pathBox in new[]{source,destination})
        {
            pathBox.AllowDrop=true;
            pathBox.DragEnter+=(_,e)=>{if(e.Data?.GetDataPresent(DataFormats.FileDrop)==true)e.Effect=DragDropEffects.Copy;};
            pathBox.DragDrop+=(_,e)=>
            {
                if(e.Data?.GetData(DataFormats.FileDrop) is string[] dropped && dropped.Length>0)
                {
                    string candidate=dropped[0];
                    if(Directory.Exists(candidate))pathBox.Text=candidate;
                }
            };
        }
        utilities.Click+=(_,_)=>OpenUtilityTools(); appIcon.Click+=(_,_)=>ChooseAppIcon();
        run.Click+=async(_,_)=>await ExecuteAsync(); preview.Click+=(_,_)=>PreviewFiles(); swapPaths.Click+=(_,_)=>{(source.Text,destination.Text)=(destination.Text,source.Text);}; openDestination.Click+=(_,_)=>OpenDestination(); undo.Click+=(_,_)=>UndoLast(); update.Click+=async(_,_)=>await CheckUpdateAsync(true);
        language.SelectedIndexChanged+=(_,_)=>{if(language.SelectedItem is LanguageOption item){Localization.SetLanguage(item.Name);ApplyLanguage();}};
        Shown+=async(_,_)=>await CheckUpdateAsync(false);
        UpdateUndoButton();
        InitializeResidentMode();
    }
    void InitializeResidentMode()
    {
        trayMenu.Items.Add("メイン画面を開く",null,(_,_)=>RestoreFromTray());
        resourceMenuItem=new ToolStripMenuItem("リソースゲージを表示",null,(_,_)=>ToggleResourceMonitor())
        {CheckOnClick=true,Checked=LoadResourceMonitorPreference()};
        trayMenu.Items.Add(resourceMenuItem);
        startupMenuItem=new ToolStripMenuItem("Windows起動時に常駐",null,(_,_)=>ToggleStartup())
        {CheckOnClick=true,Checked=IsStartupEnabled()};
        trayMenu.Items.Add(startupMenuItem);
        trayMenu.Items.Add(new ToolStripSeparator());
        trayMenu.Items.Add("終了",null,(_,_)=>ExitApplication());
        trayIcon.Text="まとめるくんと移すくん";
        trayIcon.Icon=Icon ?? SystemIcons.Application;
        originalTrayIcon=(Icon)trayIcon.Icon.Clone();
        resourceMonitor.TrayMetricsUpdated+=OnResourceMetricsUpdated;
        trayMenu.Items.Add("リソースモニターを開く",null,(_,_)=>{resourceMenuItem.Checked=true;ToggleResourceMonitor();});
        trayIcon.ContextMenuStrip=trayMenu;
        trayIcon.Visible=true;
        trayIcon.DoubleClick+=(_,_)=>RestoreFromTray();
        Resize+=(_,_)=>{if(WindowState==FormWindowState.Normal)RestoreAllAppWindows();};
        FormClosing+=(_,e)=>
        {
            if(!exitRequested && e.CloseReason==CloseReason.UserClosing)
            {
                e.Cancel=true;
                HideToTray();
            }
        };
        FormClosed+=(_,_)=>{trayIcon.Visible=false;trayIcon.Dispose();trayMenu.Dispose();resourceMonitor.Dispose();originalTrayIcon?.Dispose();metricsTrayIcon?.Dispose();};
        Shown+=(_,_) =>
        {
            if(LoadResourceMonitorPreference()) resourceMonitor.SetMonitorVisible(true);
            if(Environment.GetCommandLineArgs().Any(a=>a.Equals("--startup",StringComparison.OrdinalIgnoreCase)))
                HideToTray();
        };
    }

    void HideToTray()
    {
        Hide();
        trayIcon.ShowBalloonTip(1200,"まとめるくんと移すくん","通知領域で常駐しています。右クリックから操作できます。",ToolTipIcon.Info);
    }

    void RestoreFromTray()
    {
        Show();
        WindowState=FormWindowState.Normal;
        ShowInTaskbar=true;
        Activate();
    }

    void RestoreAllAppWindows()
    {
        uint currentPid=(uint)Environment.ProcessId;
        EnumWindows((hwnd,_) =>
        {
            GetWindowThreadProcessId(hwnd,out uint pid);
            if(pid==currentPid && IsWindowVisible(hwnd))
                ShowWindow(hwnd,9);
            return true;
        },IntPtr.Zero);
        Activate();
    }
    delegate bool WindowEnumProc(IntPtr hwnd,IntPtr lParam);
    [DllImport("user32.dll")] static extern bool EnumWindows(WindowEnumProc callback,IntPtr lParam);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hwnd,int command);

    void OnResourceMetricsUpdated(Icon icon,string tooltip)
    {
        var old=metricsTrayIcon;metricsTrayIcon=icon;trayIcon.Icon=icon;
        trayIcon.Text=tooltip.Length>63?tooltip[..63]:tooltip;old?.Dispose();
    }

    void ToggleResourceMonitor()
    {
        bool enabled=resourceMenuItem.Checked;
        SaveResourceMonitorPreference(enabled);
        resourceMonitor.SetMonitorVisible(enabled);
        if(!enabled){var old=metricsTrayIcon;metricsTrayIcon=null;trayIcon.Icon=originalTrayIcon is null?SystemIcons.Application:(Icon)originalTrayIcon.Clone();trayIcon.Text="まとめるくんと移すくん";old?.Dispose();}
    }

    string ResourcePreferenceFile=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MaruMover","resource-monitor.txt");
    bool LoadResourceMonitorPreference()
    {
        try{return !File.Exists(ResourcePreferenceFile) || File.ReadAllText(ResourcePreferenceFile).Trim()!="0";}
        catch{return true;}
    }
    void SaveResourceMonitorPreference(bool enabled)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ResourcePreferenceFile)!);
            File.WriteAllText(ResourcePreferenceFile,enabled?"1":"0");
        }
        catch(Exception ex){CrashLogger.Write("Save resource monitor preference",ex);}
    }

    static string StartupRegistryPath=>@"Software\Microsoft\Windows\CurrentVersion\Run";
    static string StartupValueName=>"MaruMover";
    bool IsStartupEnabled()
    {
        try
        {
            using var key=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(StartupRegistryPath,false);
            string? value=key?.GetValue(StartupValueName) as string;
            return !string.IsNullOrWhiteSpace(value);
        }
        catch{return false;}
    }
    void ToggleStartup()
    {
        try
        {
            using var key=Microsoft.Win32.Registry.CurrentUser.CreateSubKey(StartupRegistryPath,true);
            if(startupMenuItem.Checked)
            {
                string exe=Environment.ProcessPath ?? Application.ExecutablePath;
                key.SetValue(StartupValueName,$"\"{exe}\" --startup");
            }
            else key.DeleteValue(StartupValueName,false);
        }
        catch(Exception ex)
        {
            startupMenuItem.Checked=IsStartupEnabled();
            MessageBox.Show("Windows起動時の設定を変更できませんでした。\n"+ex.Message,"常駐設定",MessageBoxButtons.OK,MessageBoxIcon.Error);
        }
    }

    void ExitApplication()
    {
        exitRequested=true;
        resourceMonitor.Close();
        trayIcon.Visible=false;
        Close();
    }

    string AppIconFile=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MaruMover","app.ico");
    void LoadAppIcon()
    {
        try{if(File.Exists(AppIconFile))using(var icon=new Icon(AppIconFile))Icon=(Icon)icon.Clone();}catch{}
    }
    void ChooseAppIcon()
    {
        using var d=new OpenFileDialog{Filter="アイコンファイル (*.ico)|*.ico",Title="ウィンドウ・タスクバーのアイコンを選択"};
        if(d.ShowDialog()!=DialogResult.OK)return;
        try
        {
            using var icon=new Icon(d.FileName);
            Directory.CreateDirectory(Path.GetDirectoryName(AppIconFile)!);
            File.Copy(d.FileName,AppIconFile,true);
            Icon=(Icon)icon.Clone();
            originalTrayIcon?.Dispose();originalTrayIcon=(Icon)icon.Clone();
            if(metricsTrayIcon is null)trayIcon.Icon=(Icon)icon.Clone();
            status.Text="ウィンドウとタスクバーのアイコンを変更しました。";
        }
        catch(Exception ex){MessageBox.Show(ex.Message,"アイコン設定");}
    }
    void LoadHistory()
    {
        try
        {
            if(!File.Exists(historyFile))return;
            var loaded=JsonSerializer.Deserialize<List<List<OperationChange>>>(File.ReadAllText(historyFile),JsonOptions);
            if(loaded is not null)history.AddRange(loaded.TakeLast(10));
        }
        catch(Exception ex)
        {
            try { File.Move(historyFile,historyFile+".corrupt-"+DateTime.Now.ToString("yyyyMMddHHmmss"),true); } catch {}
            log.AppendText("Undo履歴を読み込めませんでした: "+ex.Message+Environment.NewLine);
        }
    }
    void SaveHistory()
    {
        string? dir=Path.GetDirectoryName(historyFile);
        Directory.CreateDirectory(dir!);
        string temp=historyFile+".tmp";
        File.WriteAllText(temp,JsonSerializer.Serialize(history,JsonOptions));
        File.Move(temp,historyFile,true);
    }
    void OpenUtilityTools()
    {
        using var tools = new UtilityToolsForm();
        if (Icon is not null) tools.Icon = (Icon)Icon.Clone();
        tools.ShowDialog(this);
    }

    void Build()
    {
        var fileMenu = new ToolStripMenuItem("ファイル");
        fileMenu.DropDownItems.Add("実行", null, async (_, _) => await ExecuteAsync());
        fileMenu.DropDownItems.Add("プレビュー", null, (_, _) => PreviewFiles());
        fileMenu.DropDownItems.Add("移動先を開く", null, (_, _) => OpenDestination());
        fileMenu.DropDownItems.Add(new ToolStripSeparator());
        fileMenu.DropDownItems.Add("終了", null, (_, _) => ExitApplication());
        var editMenu = new ToolStripMenuItem("編集");
        editMenu.DropDownItems.Add("元に戻す", null, (_, _) => UndoLast());
        editMenu.DropDownItems.Add("移動元と移動先を入れ替え", null, (_, _) => { (source.Text, destination.Text) = (destination.Text, source.Text); });
        var toolsMenu = new ToolStripMenuItem("ツール");
        toolsMenu.DropDownItems.Add("便利ツール", null, (_, _) => OpenUtilityTools());
        toolsMenu.DropDownItems.Add("アプリアイコン", null, (_, _) => ChooseAppIcon());
        toolsMenu.DropDownItems.Add("アップデート確認", null, async (_, _) => await CheckUpdateAsync(true));
        toolsMenu.DropDownItems.Add("リソースモニターを表示", null, (_, _) => { resourceMenuItem.Checked = true; ToggleResourceMonitor(); });
        var helpMenu = new ToolStripMenuItem("ヘルプ");
        helpMenu.DropDownItems.Add("バージョン情報", null, (_, _) => MessageBox.Show($"まとめるくんと移すくん v{Application.ProductVersion}", "バージョン情報"));
        menuBar.Items.AddRange(new ToolStripItem[] { fileMenu, editMenu, toolsMenu, helpMenu });
        menuBar.Dock = DockStyle.Top; MainMenuStrip = menuBar; Controls.Add(menuBar);
        var grid=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(18),ColumnCount=3,RowCount=7};
        grid.ColumnStyles.Add(new(SizeType.Absolute,125)); grid.ColumnStyles.Add(new(SizeType.Percent,100)); grid.ColumnStyles.Add(new(SizeType.AutoSize));
        grid.RowStyles.Add(new(SizeType.Absolute,38));grid.RowStyles.Add(new(SizeType.Absolute,38));grid.RowStyles.Add(new(SizeType.Absolute,42));grid.RowStyles.Add(new(SizeType.Absolute,145));grid.RowStyles.Add(new(SizeType.Percent,100));grid.RowStyles.Add(new(SizeType.Absolute,28));grid.RowStyles.Add(new(SizeType.Absolute,42));
        AddPath(grid,0,"移動元",source);AddPath(grid,1,"移動先",destination);
        grid.Controls.Add(extensionLabel,0,2);extensions.Dock=DockStyle.Fill;grid.Controls.Add(extensions,1,2);
        var box=optionsBox;var flow=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,Padding=new Padding(8)};
        flow.Controls.Add(recursive);var ops=new FlowLayoutPanel{AutoSize=true};ops.Controls.Add(move);ops.Controls.Add(copy);flow.Controls.Add(ops);flow.Controls.Add(new Label{Text="結合時の区切り",AutoSize=true});flow.Controls.Add(dirHeading);flow.Controls.Add(contentHeading);
        flow.Controls.Add(new Label{Text="移動元と移動先が同じ場合は自動まとめモード（サブフォルダー・(1)等を検索）",AutoSize=true});box.Controls.Add(flow);grid.Controls.Add(box,0,3);grid.SetColumnSpan(box,3);
        grid.Controls.Add(log,0,4);grid.SetColumnSpan(log,3);grid.Controls.Add(status,0,5);grid.SetColumnSpan(status,3);
        var buttons=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.RightToLeft,WrapContents=false,Padding=new Padding(0,2,0,0)};
        ConfigureActionButton(run,"▶","実行",Color.FromArgb(35,112,210),Color.White);
        ConfigureActionButton(utilities,"▦","便利ツール",Color.FromArgb(238,243,250),Color.FromArgb(38,55,78));
        ConfigureActionButton(preview,"◉","プレビュー",Color.FromArgb(238,243,250),Color.FromArgb(38,55,78));
        ConfigureActionButton(swapPaths,"⇄","入れ替え",Color.FromArgb(238,243,250),Color.FromArgb(38,55,78));
        ConfigureActionButton(undo,"↶","元に戻す",Color.FromArgb(238,243,250),Color.FromArgb(38,55,78));
        language.Margin=new Padding(8,5,8,0);
        foreach(var c in Localization.GetLanguages()) language.Items.Add(new LanguageOption(c.Name,c.NativeName));
        var preferred=language.Items.Cast<LanguageOption>().FirstOrDefault(x=>x.Name.StartsWith(Localization.CurrentLanguage,StringComparison.OrdinalIgnoreCase));
        if(preferred is not null)language.SelectedItem=preferred;
        buttons.Controls.Add(run);buttons.Controls.Add(utilities);buttons.Controls.Add(preview);buttons.Controls.Add(swapPaths);buttons.Controls.Add(undo);buttons.Controls.Add(language);
        grid.Controls.Add(buttons,0,6);grid.SetColumnSpan(buttons,3);Controls.Add(grid);menuBar.BringToFront();
        optionsBox.Padding=new Padding(10);
        log.BackColor=Color.White;log.BorderStyle=BorderStyle.FixedSingle;
    }
    static void ConfigureActionButton(Button button,string glyph,string label,Color back,Color fore)
    {
        button.Text=$"{glyph}   {label}";
        button.Font=new Font("Segoe UI",9.5f,FontStyle.Bold);
        button.FlatStyle=FlatStyle.Flat;button.FlatAppearance.BorderSize=0;
        button.FlatAppearance.MouseOverBackColor=ControlPaint.Light(back,0.12f);
        button.FlatAppearance.MouseDownBackColor=ControlPaint.Dark(back,0.08f);
        button.BackColor=back;button.ForeColor=fore;
        button.Padding=new Padding(12,7,12,7);button.Margin=new Padding(5,3,5,3);
        button.Height=36;button.Cursor=Cursors.Hand;
    }

    void AddPath(TableLayoutPanel grid,int row,string title,TextBox box)
    {
        var caption=title=="移動元"?sourceLabel:destinationLabel;caption.Text=title;grid.Controls.Add(caption,0,row);box.Dock=DockStyle.Fill;grid.Controls.Add(box,1,row);
        var b=new Button{Text="参照...",AutoSize=true};b.Click+=(_,_)=>{using var d=new FolderBrowserDialog();if(d.ShowDialog()==DialogResult.OK)box.Text=d.SelectedPath;};grid.Controls.Add(b,2,row);
    }
    void PreviewFiles()
    {
        if(!Directory.Exists(source.Text)){MessageBox.Show("移動元フォルダーを選択してください。");return;}
        string[] exts=extensions.Text.Split(new[]{',',';',' ','\t','\r','\n'},StringSplitOptions.RemoveEmptyEntries).Select(x=>x.StartsWith('.')?x:"."+x).ToArray();
        if(exts.Length==0){MessageBox.Show("拡張子を入力してください。");return;}
        try
        {
            var option=recursive.Checked?SearchOption.AllDirectories:SearchOption.TopDirectoryOnly;
            var files=Directory.EnumerateFiles(source.Text,"*",option)
                .Where(path=>exts.Contains(Path.GetExtension(path),StringComparer.OrdinalIgnoreCase))
                .Take(10001).ToArray();
            string listing=string.Join(Environment.NewLine,files.Take(30).Select(path=>"・"+Path.GetRelativePath(source.Text,path)));
            string more=files.Length>30?Environment.NewLine+$"ほか {files.Length-30} 件":string.Empty;
            string count=files.Length>10000?"10,000件以上":files.Length.ToString("N0")+"件";
            MessageBox.Show($"対象ファイル: {count}"+Environment.NewLine+Environment.NewLine+listing+more,"処理前プレビュー",MessageBoxButtons.OK,MessageBoxIcon.Information);
            status.Text=$"プレビュー: {count} のファイルが対象です。";
        }
        catch(Exception ex){MessageBox.Show("プレビューに失敗しました。\\n"+ex.Message,"プレビュー",MessageBoxButtons.OK,MessageBoxIcon.Error);}
    }

    void OpenDestination()
    {
        if(!Directory.Exists(destination.Text))
        {
            if(MessageBox.Show("移動先フォルダーが存在しません。作成しますか？","移動先",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
            try{Directory.CreateDirectory(destination.Text);}catch(Exception ex){MessageBox.Show(ex.Message,"移動先");return;}
        }
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe",destination.Text){UseShellExecute=true});
    }

    async Task ExecuteAsync()
    {
        if(!Directory.Exists(source.Text)){MessageBox.Show("移動元フォルダーを選択してください。");return;}
        if(string.IsNullOrWhiteSpace(destination.Text)){MessageBox.Show("移動先フォルダーを指定してください。");return;}
        string[] exts=extensions.Text.Split(new[]{',',';',' ','\t','\r','\n'},StringSplitOptions.RemoveEmptyEntries).Select(x=>x.StartsWith('.')?x:"."+x).ToArray();
        if(exts.Length==0){MessageBox.Show("拡張子を入力してください。");return;}
        bool same=string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(source.Text)),Path.TrimEndingDirectorySeparator(Path.GetFullPath(destination.Text)),StringComparison.OrdinalIgnoreCase);
        string mode=same?"自動まとめモード":"通常モード", action=copy.Checked?"コピー":"移動";
        if(MessageBox.Show($"{mode}で{action}しますか？\n\n移動元: {source.Text}\n移動先: {destination.Text}\n拡張子: {string.Join(", ",exts)}","確認",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
        SetBusy(true);bar.Visible=true;bar.Style=ProgressBarStyle.Marquee;
        var progress=new Progress<(int current,int total,string name)>(p=>{bar.Style=ProgressBarStyle.Continuous;bar.Maximum=Math.Max(1,p.total);bar.Value=Math.Min(p.current,bar.Maximum);status.Text=$"{p.name} ({p.current}/{p.total})";});
        try
        {
            var r=await service.RunAsync(source.Text,destination.Text,exts,recursive.Checked,copy.Checked,contentHeading.Checked,progress,CancellationToken.None);
            if(r.Changes.Count>0)
            {
                history.Add(r.Changes);
                if(history.Count>10)history.RemoveAt(0);
                SaveHistory();
            }
            string summary=$"完了: 移動 {r.Moved} / コピー {r.Copied} / 結合 {r.Merged} / スキップ {r.Skipped} / 失敗 {r.Failed}";
            log.AppendText(summary+Environment.NewLine);status.Text=summary;UpdateUndoButton();MessageBox.Show(summary,"処理完了");
        }
        catch(Exception ex){log.AppendText(ex+Environment.NewLine);MessageBox.Show(ex.Message,"エラー");}
        finally{bar.Visible=false;SetBusy(false);}
    }
    void UndoLast()
    {
        if(history.Count==0)return;
        if(MessageBox.Show("直前のファイル操作を元に戻しますか？","元に戻す",MessageBoxButtons.YesNo,MessageBoxIcon.Warning)!=DialogResult.Yes)return;
        try
        {
            var changes=history[^1];
            FileMergeService.Undo(changes);
            history.RemoveAt(history.Count-1);
            SaveHistory();
            log.AppendText($"元に戻しました: {changes.Count} 件"+Environment.NewLine);
            status.Text="直前の操作を元に戻しました。";
        }
        catch(Exception ex){MessageBox.Show("元に戻せませんでした。ファイルが外部で変更されている可能性があります。\n"+ex.Message,"Undoエラー",MessageBoxButtons.OK,MessageBoxIcon.Error);}
        UpdateUndoButton();
    }
    void UpdateUndoButton(){undo.Text=$"{Localization.Get("undo")} ({history.Count}/10)";undo.Enabled=history.Count>0;}
    void SetBusy(bool busy){run.Enabled=!busy;undo.Enabled=!busy&&history.Count>0;update.Enabled=!busy;}

    void ApplyLanguage()
    {
        Text=Localization.Get("app.title");
        sourceLabel.Text=Localization.Get("source");destinationLabel.Text=Localization.Get("destination");
        extensionLabel.Text=Localization.Get("extensions");optionsBox.Text=Localization.Get("options");
        recursive.Text=Localization.Get("recursive");move.Text=Localization.Get("move");copy.Text=Localization.Get("copy");
        run.Text=Localization.Get("run");undo.Text=$"{Localization.Get("undo")} ({history.Count}/10)";
        update.Text=Localization.Get("update");
        if(status.Text=="移動元と移動先を指定してください。" || status.Text=="Choose a source and destination folder.")
            status.Text=Localization.Get("ready");
    }

    private sealed record LanguageOption(string Name,string NativeName)
    {
        public override string ToString()=>NativeName;
    }

    async Task CheckUpdateAsync(bool manual)
    {
        using var window = new UpdateProgressForm();
        if (manual) window.Show(this);
        else window.Show(this);
        try
        {
            status.Text = "アップデートを確認中...";
            var progress = new Progress<string>(s => { status.Text = s; window.SetStatus(s); });
            string? zip = await updater.DownloadUpdateAsync(progress, window.Token);
            if (zip is null)
            {
                status.Text = updater.LastCheckMessage;
                window.Close();
                if (manual) MessageBox.Show(updater.LastCheckMessage, "アップデート");
                return;
            }
            window.SetStatus("ダウンロード完了。適用の準備をしています...");
            window.Close();
            if (MessageBox.Show("新しいバージョンをダウンロードしました。アプリを終了してアップデートを適用しますか？", "アップデート", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                Updater.ApplyAfterExit(zip);
            else File.Delete(zip);
        }
        catch (OperationCanceledException)
        {
            status.Text = "アップデートをキャンセルしました。";
            if (!window.IsDisposed) window.Close();
        }
        catch (Exception ex)
        {
            status.Text = "更新確認に失敗しました。";
            if (!window.IsDisposed) window.Close();
            if (manual) MessageBox.Show(ex.Message, "アップデート", MessageBoxButtons.OK, MessageBoxIcon.Error);
            else CrashLogger.Write("Automatic update check", ex);
        }
    }
}
