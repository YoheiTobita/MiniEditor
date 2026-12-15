using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace MiniEditorApp
{
    // メインフォーム: Markdown プレビュー (右側に分割表示)
    // 表示には .NET Framework 標準の WebBrowser (IE11 エンジン) を使う。
    partial class MainForm
    {
        SplitContainer split;
        WebBrowser preview;
        Timer previewTimer;
        Timer syncTimer;
        bool previewReady;
        bool previewNavigating;
        string previewBaseDir;
        string previewFile;
        int lastSyncLine = -1;
        ToolStripMenuItem previewItem;

        [DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
        const int EM_GETFIRSTVISIBLELINE = 0xCE;

        Control BuildEditorArea()
        {
            split = new SplitContainer();
            split.Dock = DockStyle.Fill;
            split.SplitterWidth = 5;
            split.Panel1.Controls.Add(editor);
            split.Panel2Collapsed = true;

            // 入力のたびに変換すると重いので、入力が止まってから更新する
            previewTimer = new Timer();
            previewTimer.Interval = 400;
            previewTimer.Tick += delegate { previewTimer.Stop(); RefreshPreview(); };

            // エディタのスクロール位置をプレビューに反映する
            syncTimer = new Timer();
            syncTimer.Interval = 200;
            syncTimer.Tick += delegate { SyncPreviewScroll(false); };

            Load += delegate { if (settings.ShowPreview) SetPreviewVisible(true); };
            return split;
        }

        bool PreviewVisible
        {
            get { return split != null && !split.Panel2Collapsed; }
        }

        void TogglePreview()
        {
            SetPreviewVisible(!PreviewVisible);
        }

        void SetPreviewVisible(bool show)
        {
            if (show)
            {
                if (preview == null) CreatePreview();
                split.Panel2Collapsed = false;
                try { split.SplitterDistance = Math.Max(100, split.Width / 2); } catch { }
                RefreshPreview();
                syncTimer.Start();
            }
            else
            {
                split.Panel2Collapsed = true;
                syncTimer.Stop();
                previewTimer.Stop();
                editor.Focus();
            }
            previewItem.Checked = show;
            settings.ShowPreview = show;
        }

        void CreatePreview()
        {
            preview = new WebBrowser();
            preview.Dock = DockStyle.Fill;
            preview.ScriptErrorsSuppressed = true;
            preview.AllowWebBrowserDrop = false;
            preview.Navigating += OnPreviewNavigating;
            preview.DocumentCompleted += delegate
            {
                previewNavigating = false;
                previewReady = true;
                RefreshPreview();
            };
            split.Panel2.Controls.Add(preview);
        }

        void RequestPreview()
        {
            if (!PreviewVisible) return;
            previewTimer.Stop();
            previewTimer.Start();
        }

        void RefreshPreview()
        {
            if (preview == null || !PreviewVisible) return;

            // 相対パスの画像を表示できるよう、文書のフォルダーを基準にしたページを一時ファイルで用意する
            string baseDir = currentPath != null ? Path.GetDirectoryName(currentPath) : null;
            if (!previewReady || baseDir != previewBaseDir)
            {
                if (previewNavigating && baseDir == previewBaseDir) return;   // 読み込み完了を待つ
                previewBaseDir = baseDir;
                previewReady = false;
                previewNavigating = true;
                try
                {
                    if (previewFile == null)
                        previewFile = Path.Combine(Path.GetTempPath(),
                            "MiniEditor_preview_" + Process.GetCurrentProcess().Id + ".html");
                    File.WriteAllText(previewFile, MarkdownConverter.BuildPage("", baseDir, "preview"), new UTF8Encoding(true));
                    preview.Navigate(previewFile);
                }
                catch (Exception ex)
                {
                    previewNavigating = false;
                    MessageBox.Show(this, "プレビューを表示できませんでした。\n" + ex.Message, AppName,
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                return;
            }

            HtmlDocument doc = preview.Document;
            if (doc == null || doc.Body == null) return;
            // 本文だけ差し替える (ページを読み直さないのでスクロール位置が保たれる)
            doc.Body.InnerHtml = MarkdownConverter.ToHtml(editor.Text);
            SyncPreviewScroll(true);
        }

        // プレビュー内のリンクは画面内で開かず、http/https のみ既定のブラウザーで開く
        void OnPreviewNavigating(object sender, WebBrowserNavigatingEventArgs e)
        {
            if (e.Url == null) return;
            if (e.Url.IsFile && previewFile != null &&
                string.Equals(e.Url.LocalPath, previewFile, StringComparison.OrdinalIgnoreCase)) return;
            if (e.Url.ToString() == "about:blank") return;

            e.Cancel = true;
            if (e.Url.Scheme == Uri.UriSchemeHttp || e.Url.Scheme == Uri.UriSchemeHttps)
            {
                try { Process.Start(e.Url.AbsoluteUri); } catch { }
            }
        }

        // エディタの表示位置 (先頭行の割合) にプレビューを合わせる
        void SyncPreviewScroll(bool force)
        {
            if (preview == null || !PreviewVisible || !previewReady) return;
            int first = (int)SendMessage(editor.Handle, EM_GETFIRSTVISIBLELINE, IntPtr.Zero, IntPtr.Zero);
            if (!force && first == lastSyncLine) return;
            lastSyncLine = first;

            HtmlDocument doc = preview.Document;
            if (doc == null || doc.Body == null || doc.Window == null) return;

            int total = editor.GetLineFromCharIndex(editor.TextLength) + 1;
            int visible = Math.Max(1, editor.ClientSize.Height / Math.Max(1, editor.Font.Height));
            int range = total - visible;
            double ratio = range > 0 ? Math.Min(1.0, (double)first / range) : 0.0;

            int contentH = doc.Body.ScrollRectangle.Height;
            HtmlElementCollection roots = doc.GetElementsByTagName("html");
            if (roots.Count > 0) contentH = Math.Max(contentH, roots[0].ScrollRectangle.Height);
            int y = (int)(ratio * Math.Max(0, contentH - preview.ClientSize.Height));
            doc.Window.ScrollTo(0, y);
        }

        void CleanupPreview()
        {
            if (previewFile == null) return;
            try { File.Delete(previewFile); } catch { }
        }

        // Markdown を HTML ファイルとして書き出す
        void ExportHtml()
        {
            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Filter = "HTML ファイル (*.html)|*.html|すべてのファイル (*.*)|*.*";
                string name = currentPath != null ? Path.GetFileNameWithoutExtension(currentPath) : "無題";
                dlg.FileName = name + ".html";
                if (currentPath != null) dlg.InitialDirectory = Path.GetDirectoryName(currentPath);
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    string html = MarkdownConverter.BuildPage(MarkdownConverter.ToHtml(editor.Text), null, name);
                    File.WriteAllText(dlg.FileName, html, new UTF8Encoding(true));
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "書き出せませんでした。\n" + ex.Message, AppName,
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }
    }
}
