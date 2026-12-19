namespace MaruMover;

internal sealed class MainForm : Form
{
    readonly TextBox source=new(), destination=new(), extensions=new(){Text=".txt, .md, .csv"};
    readonly CheckBox recursive=new(){Text="サブフォルダーも含める"};
    readonly RadioButton move=new(){Text="移動",Checked=true}, copy=new(){Text="コピー"};
    readonly RadioButton dirHeading=new(){Text="元ディレクトリ名で区切る",Checked=true}, contentHeading=new(){Text="内容から見出しを生成"};
    readonly TextBox log=new(){Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,Dock=DockStyle.Fill};
    readonly Label status=new(){AutoSize=true,Text="移動元と移動先を指定してください。"};
    readonly Button run=new(){Text="実行",AutoSize=true}, update=new(){Text="アップデート確認",AutoSize=true};
    readonly ProgressBar bar=new(){Dock=DockStyle.Fill,Visible=false};
    readonly FileMergeService service=new();
    readonly Updater updater=new();

    public MainForm()
    {
        Text="まとめるくんと移すくん"; Width=850; Height=650; MinimumSize=new Size(700,520); StartPosition=FormStartPosition.CenterScreen;
        Build(); run.Click+=async(_,_)=>await ExecuteAsync(); update.Click+=async(_,_)=>await CheckUpdateAsync(true);
        Shown+=async(_,_)=>await CheckUpdateAsync(false);
    }
    void Build()
    {
        var grid=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(14),ColumnCount=3,RowCount=7};
        grid.ColumnStyles.Add(new(SizeType.Absolute,125)); grid.ColumnStyles.Add(new(SizeType.Percent,100)); grid.ColumnStyles.Add(new(SizeType.AutoSize));
        grid.RowStyles.Add(new(SizeType.Absolute,38));grid.RowStyles.Add(new(SizeType.Absolute,38));grid.RowStyles.Add(new(SizeType.Absolute,42));grid.RowStyles.Add(new(SizeType.Absolute,145));grid.RowStyles.Add(new(SizeType.Percent,100));grid.RowStyles.Add(new(SizeType.Absolute,28));grid.RowStyles.Add(new(SizeType.Absolute,42));
        AddPath(grid,0,"移動元",source);AddPath(grid,1,"移動先",destination);
        grid.Controls.Add(new Label{Text="対象拡張子",AutoSize=true,Anchor=AnchorStyles.Left},0,2);extensions.Dock=DockStyle.Fill;grid.Controls.Add(extensions,1,2);
        var box=new GroupBox{Text="オプション",Dock=DockStyle.Fill};var flow=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,Padding=new Padding(8)};
        flow.Controls.Add(recursive);var ops=new FlowLayoutPanel{AutoSize=true};ops.Controls.Add(move);ops.Controls.Add(copy);flow.Controls.Add(ops);flow.Controls.Add(new Label{Text="結合時の区切り",AutoSize=true});flow.Controls.Add(dirHeading);flow.Controls.Add(contentHeading);
        flow.Controls.Add(new Label{Text="移動元と移動先が同じ場合は自動まとめモード（サブフォルダー・(1)等を検索）",AutoSize=true});box.Controls.Add(flow);grid.Controls.Add(box,0,3);grid.SetColumnSpan(box,3);
        grid.Controls.Add(log,0,4);grid.SetColumnSpan(log,3);grid.Controls.Add(status,0,5);grid.SetColumnSpan(status,3);
        var buttons=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.RightToLeft};buttons.Controls.Add(run);buttons.Controls.Add(update);grid.Controls.Add(buttons,0,6);grid.SetColumnSpan(buttons,3);Controls.Add(grid);
    }
    void AddPath(TableLayoutPanel grid,int row,string title,TextBox box)
    {
        grid.Controls.Add(new Label{Text=title,AutoSize=true,Anchor=AnchorStyles.Left},0,row);box.Dock=DockStyle.Fill;grid.Controls.Add(box,1,row);
        var b=new Button{Text="参照...",AutoSize=true};b.Click+=(_,_)=>{using var d=new FolderBrowserDialog();if(d.ShowDialog()==DialogResult.OK)box.Text=d.SelectedPath;};grid.Controls.Add(b,2,row);
    }
    async Task ExecuteAsync()
    {
        if(!Directory.Exists(source.Text)){MessageBox.Show("移動元フォルダーを選択してください。");return;}
        string[] exts=extensions.Text.Split(new[]{',',';',' ','\t','\r','\n'},StringSplitOptions.RemoveEmptyEntries).Select(x=>x.StartsWith('.')?x:"."+x).ToArray();
        if(exts.Length==0){MessageBox.Show("拡張子を入力してください。");return;}
        bool same=string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(source.Text)),Path.TrimEndingDirectorySeparator(Path.GetFullPath(destination.Text)),StringComparison.OrdinalIgnoreCase);
        string mode=same?"自動まとめモード":"通常モード", action=copy.Checked?"コピー":"移動";
        if(MessageBox.Show($"{mode}で{action}しますか？\n\n移動元: {source.Text}\n移動先: {destination.Text}\n拡張子: {string.Join(", ",exts)}","確認",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
        run.Enabled=false;bar.Visible=true;bar.Style=ProgressBarStyle.Marquee;
        var progress=new Progress<(int current,int total,string name)>(p=>{bar.Style=ProgressBarStyle.Continuous;bar.Maximum=Math.Max(1,p.total);bar.Value=Math.Min(p.current,bar.Maximum);status.Text=$"{p.name} ({p.current}/{p.total})";});
        try
        {
            var r=await service.RunAsync(source.Text,destination.Text,exts,recursive.Checked,copy.Checked,contentHeading.Checked,progress,CancellationToken.None);
            string summary=$"完了: 移動 {r.moved} / コピー {r.copied} / 結合 {r.merged} / スキップ {r.skipped} / 失敗 {r.failed}";
            log.AppendText(summary+Environment.NewLine);status.Text=summary;MessageBox.Show(summary,"処理完了");
        }
        catch(Exception ex){log.AppendText(ex+Environment.NewLine);MessageBox.Show(ex.Message,"エラー");}
        finally{bar.Visible=false;run.Enabled=true;}
    }
    async Task CheckUpdateAsync(bool manual)
    {
        try
        {
            status.Text="アップデートを確認中...";
            string? zip=await updater.DownloadUpdateAsync(new Progress<string>(s=>status.Text=s));
            if(zip is null){status.Text="最新バージョンです。";if(manual)MessageBox.Show("最新バージョンです。");return;}
            if(MessageBox.Show("新しいバージョンがあります。アップデートしますか？","アップデート",MessageBoxButtons.YesNo,MessageBoxIcon.Information)==DialogResult.Yes)
                Updater.ApplyAfterExit(zip);
            else File.Delete(zip);
        }
        catch(Exception ex){status.Text="更新確認に失敗しました。";if(manual)MessageBox.Show(ex.Message,"アップデート");}
    }
}
