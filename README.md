# MiniEditor

Windows 標準の .NET Framework だけでビルドできる、日本語対応の軽量テキストエディタです。
Visual Studio や .NET SDK のインストールは不要です。

## 主な機能

- 文字コード自動判定（UTF-8 / UTF-8 BOM / Shift_JIS / EUC-JP / UTF-16 LE・BE）、保存時に文字コード・改行コード（CRLF / LF / CR）を選択
- 自動インデント、Tab / Shift+Tab による複数行インデント
- 検索・置換（正規表現、`$1` 参照、`\n` `\t` 対応）
- 独自の Undo / Redo（最大 1000 手）
- 行の複製（Ctrl+D）、行の移動（Alt+↑/↓）、指定行へ移動（Ctrl+G）、日時挿入
- Markdown プレビュー（Ctrl+Shift+M、スクロール同期）、HTML エクスポート
- ズーム（Ctrl+ホイール / Ctrl + - 0）、フォント変更、折り返し切替
- 最近使ったファイル、自動バックアップ、外部変更の検知、ドラッグ＆ドロップ

## 動作環境

- Windows 10 / 11（64bit）
- .NET Framework 4.8（Windows 10 1903 以降は標準搭載）

## ビルドと起動

```
build_editor.bat
```

ダブルクリックまたはコマンドプロンプトから実行します。処理内容は次のとおりです。

1. `tools\MakeIcon.cs` をビルドし、アイコン画像から `MiniEditor.ico` を生成
2. `MiniEditor\*.cs` をビルドして `%TEMP%\CSharpTest\MiniEditor.exe` を生成
3. エディタを起動

アイコン生成に失敗した場合は警告を表示し、アイコンなしでビルドを続行します。

## フォルダ構成

```
build_editor.bat        ビルド＆起動スクリプト
icon.png                アイコン元画像（任意）
MiniEditor\             エディタ本体のソース
tools\MakeIcon.cs       PNG → ICO 変換ツール（ビルド時に使用）
```

## 環境に合わせたカスタマイズ

以下は作者の環境を前提にしています。環境が異なる場合は該当箇所を変更してください。

### 1. アイコン画像

`build_editor.bat` と同じフォルダに `icon.png` を置くと、それをアイコンとして使います。
置かない場合は「ピクチャ」フォルダの `icon3.png` を探し、見つからなければアイコンなしでビルドされます。
任意の PNG / JPG / BMP が使えます（正方形でなくても余白を付けて正方形化します）。

### 2. 出力先フォルダ

exe は `%TEMP%\CSharpTest` に出力されます。変更する場合は `build_editor.bat` の次の行を編集します。

```bat
set "OUTDIR=%TEMP%\CSharpTest"
```

組織のポリシー（AppLocker など）で `%TEMP%` 内の exe 実行が禁止されている場合は、実行が許可されているフォルダに変更してください。

### 3. コンパイラのパス

64bit 版 .NET Framework の `csc.exe` を使います。

```bat
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
```

32bit 版 Windows の場合は `Framework64` を `Framework` に変更してください。
このコンパイラは **C# 5 まで** しか対応していません。ソースを改変する際は `$"..."`、`?.`、`nameof`、式形式メンバー（`=>`）、`out var` などの C# 6 以降の構文を使わないでください。

### 4. 既定フォント

既定フォントは「ＭＳ ゴシック」11pt です。日本語フォントが入っていない環境では、起動後に［表示］→［フォント］で変更してください（設定は保存されます）。

### 5. Markdown プレビュー

プレビューは Windows 組み込みの WebBrowser コントロール（IE11 エンジン）を使います。
組織のポリシーで IE エンジンが無効化されている環境では、プレビューが表示されない場合があります（エディタ本体の機能は影響を受けません）。

### 6. .NET SDK / Visual Studio でビルドする場合

`.csproj` を作成すればビルドできますが、次の点に注意してください。

- **.NET Framework 4.8 をターゲット**（`net48`）にする場合：そのままビルド可能です。
- **.NET 6 以降をターゲット**（`net8.0-windows` など、`<UseWindowsForms>true</UseWindowsForms>`）にする場合：
  Shift_JIS / EUC-JP が標準では使えないため、`Program.cs` の `Main` の先頭に次を追加してください。

  ```csharp
  System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
  ```

- いずれの場合も、ソースは UTF-8 で保存されています。

## データの保存場所

| 内容 | 場所 |
|---|---|
| 設定 | `%APPDATA%\MiniEditor\settings.ini` |
| 自動バックアップ | `%LOCALAPPDATA%\MiniEditor\backup` |
| プレビュー用一時ファイル | `%TEMP%\MiniEditor_preview_<プロセスID>.html`（終了時に削除） |

アンインストールは exe と上記フォルダを削除するだけです。

## 注意事項

- ビルドした exe には署名がないため、初回起動時に SmartScreen やウイルス対策ソフトの警告が出る場合があります。
- `build_editor.bat` は ASCII 文字のみで記述しています。日本語を追記すると cmd の解析が壊れることがあるので注意してください。

## ライセンス

（未定。公開する場合は LICENSE ファイルを追加してください）
