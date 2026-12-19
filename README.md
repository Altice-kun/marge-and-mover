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
アプリ起動時と「アップデート確認」から最新Releaseを確認できます。まだReleaseが公開されていない場合は404エラーではなく「公開済みのアップデートはまだありません」と表示します。

## 現在の実装
- 拡張子指定による移動 / コピー
- サブフォルダー検索
- 移動元＝移動先の自動まとめモード
- `name (1).md` 形式の連番ファイル検出
- テキスト結合と区切り見出し
- 処理進捗表示
- GitHub Releases更新確認・ダウンロード・適用（Release未公開時の404を正常処理）
- 更新時のZIPパス検査、Program Filesへの更新時の昇格実行
- フォルダーのドラッグ＆ドロップ指定
- .NETの中立カルチャー一覧を使った言語選択UI（160以上のカルチャー候補を表示）
- 日本語・英語のUI文字列。その他の言語は英語へフォールバック（翻訳は順次追加予定）
- 既存インストールを検出したインストーラーの更新・修復案内

## 注意
この初期版はソースコード段階です。Windows上でのビルド・実動作確認が必要です。
ファイル操作は必ずテスト用フォルダーで確認し、重要なファイルは事前にバックアップしてください。
インストーラーはWindows x64向けです。Releaseの `MaruMover-Setup-win-x64.exe` を実行するとProgram Filesにインストールされ、スタートメニューにショートカットが作成されます。Release ZIPはポータブル版です。
\n## 翻訳の対応状況\n言語選択には.NETが提供する160以上の言語・カルチャー候補を表示します。現在、画面文言の完全翻訳は日本語と英語のみです。残りの言語は英語にフォールバックし、翻訳リソースを追加できる構成へ拡張していきます。\n
## 便利ツール
メイン画面の「便利ツール」から以下を利用できます。
- ウィンドウ／タスクバーアイコンの変更（.ico、ユーザー設定に保存）
- レジストリ登録用 .reg ファイル作成（作成のみ。レジストリへの適用はしません）
- ダウンロードフォルダーの拡張子別仕分け（プレビュー・重複回避付き）
- 画像の一括リサイズ・PNG/JPEG/BMP変換
- HEX/RGBカラーピッカー
- 一時的なスリープ抑止（ウィンドウ終了時に解除）
- Windowsの表示ウィンドウ／コントロールからテキストを抽出（画像内文字や独自描画UIは対象外）
- 最前面固定
- アプリ別音量調整（Windows Audio Session API）
- DNS・外部疎通・HTTPS・IP設定のネットワーク診断

画像変換は入力元と出力先を分けて実行してください。レジストリ .reg は安全のため自動適用しません。音量調整は音声セッションが存在するアプリのみ表示します。
