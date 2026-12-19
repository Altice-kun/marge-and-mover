# まとめるくんと移すくん

Windows向け C# / .NET 8 WinForms アプリケーションです。

## 開発
- Windows 10 / 11 x64
- Visual Studio Community 2022
- .NET 8 SDK（.NET デスクトップ開発）

ソリューションではなく `src/MaruMover/MaruMover.csproj` を開いて実行してください。

## EXEを手動発行
```powershell
dotnet publish src/MaruMover/MaruMover.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
```

## GitHub Releasesによる更新
GitHub Actionsのワークフロー `.github/workflows/release.yml` を使用します。
バージョンを更新したら、プロジェクトの `<Version>` を変更してタグを作成・pushします。

```powershell
git tag v1.0.1
git push origin v1.0.1
```

ActionsがWindows用のインストーラー `MaruMover-Setup-win-x64.exe` と、ポータブル版 `MaruMover-win-x64.zip` を生成します。タグをpushすると両方をGitHub Releaseに添付します。Actionsの「Build and publish Windows app」から手動実行した場合は、成果物をArtifactsからダウンロードできます。
アプリ起動時と「アップデート確認」から最新Releaseを確認できます。

## 現在の実装
- 拡張子指定による移動 / コピー
- サブフォルダー検索
- 移動元＝移動先の自動まとめモード
- `name (1).md` 形式の連番ファイル検出
- テキスト結合と区切り見出し
- 処理進捗表示
- GitHub Releases更新確認・ダウンロード・適用

## 注意
この初期版はソースコード段階です。Windows上でのビルド・実動作確認が必要です。
ファイル操作は必ずテスト用フォルダーで確認し、重要なファイルは事前にバックアップしてください。
インストーラーはWindows x64向けです。Releaseの `MaruMover-Setup-win-x64.exe` を実行するとProgram Filesにインストールされ、スタートメニューにショートカットが作成されます。Release ZIPはポータブル版です。
