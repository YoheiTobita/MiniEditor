using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace MiniEditorApp
{
    // メインフォーム: ファイル操作・外部変更検知・自動バックアップ
    partial class MainForm
    {
        DateTime fileTimeUtc;
        long fileLength = -1;       // -2 = 削除されたことを通知済み
        bool checkingExternal;
        string backupPath;

        static string BackupFolder
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "MiniEditor", "backup");
            }
        }

        // =========================================================
        //  新規・開く
        // =========================================================
        void NewFile()
        {
            if (!ConfirmDiscard()) return;
            NewFileCore();
        }

        void NewFileCore()
        {
            DeleteBackup();
            SetTextNoUndo("");
            currentPath = null;
            currentEncoding = TextEncodingUtil.Utf8NoBom;
            currentNewline = "\r\n";
            formatDirty = false;
            fileLength = -1;
            undo.Clear();
            UpdateTitle();
            UpdateStatus();
        }

        void SetTextNoUndo(string s)
        {
            suppressChange = true;
            try { editor.Text = s; }
            finally { suppressChange = false; }
            prevText = editor.Text;
            editor.Select(0, 0);
            editor.ScrollToCaret();
            RequestPreview();
        }

        void OpenFile()
        {
            if (!ConfirmDiscard()) return;
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Filter = "テキスト ファイル (*.txt;*.md;*.csv;*.log)|*.txt;*.md;*.csv;*.log|すべてのファイル (*.*)|*.*";
                if (currentPath != null) dlg.InitialDirectory = Path.GetDirectoryName(currentPath);
                if (dlg.ShowDialog(this) == DialogResult.OK)
                    LoadFile(dlg.FileName, null);
            }
        }

        void OpenRecent(string path)
        {
            if (!File.Exists(path))
            {
                MessageBox.Show(this, "ファイルが見つかりません。\n" + path, AppName,
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                settings.RecentFiles.Remove(path);
                RebuildRecentMenu();
                return;
            }
            if (!ConfirmDiscard()) return;
            LoadFile(path, null);
        }

        // forced が null なら文字コードを自動判別する
        bool LoadFile(string path, Encoding forced)
        {
            try
            {
                byte[] bytes = File.ReadAllBytes(path);
                Encoding enc = forced ?? TextEncodingUtil.Detect(bytes);
                string text = TextEncodingUtil.Decode(bytes, enc);
                string nl = TextEncodingUtil.DetectNewline(text);

                DeleteBackup();
                SetTextNoUndo(TextEncodingUtil.ToCrLf(text));
                currentPath = Path.GetFullPath(path);
                currentEncoding = enc;
                currentNewline = nl;
                formatDirty = false;
                undo.Clear();
                RememberFileStamp();
                settings.AddRecent(currentPath);
                RebuildRecentMenu();
                UpdateTitle();
                UpdateStatus();
                return true;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "ファイルを開けませんでした。\n" + ex.Message, AppName,
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
        }

        void ReopenWithEncoding()
        {
            if (currentPath == null)
            {
                MessageBox.Show(this, "ファイルが開かれていません。", AppName);
                return;
            }
            if (!ConfirmDiscard()) return;

            string[] names = { "UTF-8", "Shift_JIS", "UTF-16 LE", "UTF-16 BE", "EUC-JP" };
            Encoding[] encs = { TextEncodingUtil.Utf8NoBom, TextEncodingUtil.ShiftJis,
                                TextEncodingUtil.Utf16LE, TextEncodingUtil.Utf16BE, TextEncodingUtil.EucJp };
            int sel = InputDialog.Choose(this, Font, "文字コードを指定して開き直す", "文字コード:", names, 0);
            if (sel < 0) return;
            LoadFile(currentPath, encs[sel]);
        }

        // =========================================================
        //  保存
        // =========================================================
        bool Save()
        {
            if (currentPath == null) return SaveAs();
            return WriteFile(currentPath);
        }

        bool SaveAs()
        {
            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Filter = "テキスト ファイル (*.txt)|*.txt|Markdown (*.md)|*.md|すべてのファイル (*.*)|*.*";
                if (currentPath != null)
                {
                    dlg.InitialDirectory = Path.GetDirectoryName(currentPath);
                    dlg.FileName = Path.GetFileName(currentPath);
                }
                else
                {
                    dlg.FileName = "無題.txt";
                }
                if (dlg.ShowDialog(this) != DialogResult.OK) return false;
                if (!ChooseSaveFormat()) return false;

                Encoding oldEnc = currentEncoding;
                string oldNl = currentNewline;
                if (WriteFile(dlg.FileName)) return true;

                // 保存に失敗したら元の設定に戻す
                currentEncoding = oldEnc;
                currentNewline = oldNl;
                UpdateStatus();
                return false;
            }
        }

        // 名前を付けて保存の直後に、文字コードと改行コードを選ばせる
        bool ChooseSaveFormat()
        {
            string[] encNames = { "UTF-8 (BOMなし)", "UTF-8 (BOM付き)", "Shift_JIS", "UTF-16 LE", "UTF-16 BE", "EUC-JP" };
            Encoding[] encs = { TextEncodingUtil.Utf8NoBom, TextEncodingUtil.Utf8Bom, TextEncodingUtil.ShiftJis,
                                TextEncodingUtil.Utf16LE, TextEncodingUtil.Utf16BE, TextEncodingUtil.EucJp };
            string[] nlNames = { "CRLF (Windows)", "LF (Unix/Mac)", "CR (旧Mac)" };
            string[] nls = { "\r\n", "\n", "\r" };

            int encSel = 0;
            for (int i = 0; i < encs.Length; i++)
                if (TextEncodingUtil.Same(encs[i], currentEncoding)) { encSel = i; break; }
            int nlSel = Array.IndexOf(nls, currentNewline);
            if (nlSel < 0) nlSel = 0;

            int e, n;
            if (!InputDialog.ChooseTwo(this, Font, "保存形式", "文字コード:", encNames, encSel,
                    "改行コード:", nlNames, nlSel, out e, out n))
                return false;

            currentEncoding = encs[e];
            currentNewline = nls[n];
            return true;
        }

        bool WriteFile(string path)
        {
            try
            {
                string text = editor.Text;

                // Shift_JIS 等で表せない文字 (絵文字など) があれば警告する
                if (!(currentEncoding is UTF8Encoding) && !(currentEncoding is UnicodeEncoding) &&
                    !TextEncodingUtil.CanEncodeLossless(text, currentEncoding))
                {
                    DialogResult r = MessageBox.Show(this,
                        TextEncodingUtil.DisplayName(currentEncoding) + " で表せない文字が含まれています。\n" +
                        "保存すると「?」に置き換わります。続行しますか？\n" +
                        "(「いいえ」で UTF-8 に切り替えて保存します)",
                        AppName, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning);
                    if (r == DialogResult.Cancel) return false;
                    if (r == DialogResult.No) currentEncoding = TextEncodingUtil.Utf8NoBom;
                }

                string output = currentNewline == "\r\n" ? text : text.Replace("\r\n", currentNewline);
                File.WriteAllText(path, output, currentEncoding);   // BOM は Encoding の設定に従う

                currentPath = Path.GetFullPath(path);
                formatDirty = false;
                undo.MarkSaved();
                RememberFileStamp();
                settings.AddRecent(currentPath);
                RebuildRecentMenu();
                DeleteBackup();
                UpdateTitle();
                UpdateStatus();
                return true;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "保存できませんでした。\n" + ex.Message, AppName,
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
        }

        bool ConfirmDiscard()
        {
            if (!IsDirty) return true;
            DialogResult r = MessageBox.Show(this,
                DocName() + " への変更を保存しますか？", AppName,
                MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (r == DialogResult.Cancel) return false;
            if (r == DialogResult.Yes) return Save();
            return true;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!ConfirmDiscard())
            {
                e.Cancel = true;
                base.OnFormClosing(e);
                return;
            }
            autoSaveTimer.Stop();
            statusTimer.Stop();
            DeleteBackup();
            CleanupPreview();
            StoreWindowBounds();
            settings.Save();
            base.OnFormClosing(e);
        }

        void SetEncoding(Encoding enc)
        {
            if (TextEncodingUtil.Same(enc, currentEncoding)) return;
            currentEncoding = enc;
            formatDirty = true;
            UpdateTitle();
            UpdateStatus();
        }

        void SetNewline(string nl)
        {
            if (nl == currentNewline) return;
            currentNewline = nl;
            formatDirty = true;
            UpdateTitle();
            UpdateStatus();
        }

        // =========================================================
        //  外部での変更の検知 (ウィンドウがアクティブになったときに確認)
        // =========================================================
        void RememberFileStamp()
        {
            try
            {
                FileInfo fi = new FileInfo(currentPath);
                fileTimeUtc = fi.LastWriteTimeUtc;
                fileLength = fi.Length;
            }
            catch
            {
                fileLength = -1;
            }
        }

        void CheckExternalChange()
        {
            if (checkingExternal || currentPath == null) return;
            checkingExternal = true;
            try
            {
                FileInfo fi = new FileInfo(currentPath);
                if (!fi.Exists)
                {
                    if (fileLength != -2)
                    {
                        fileLength = -2;
                        formatDirty = true;   // 保存を促すため未保存扱いにする
                        UpdateTitle();
                        MessageBox.Show(this, currentPath + "\n\nこのファイルは削除または移動されました。\n" +
                            "保存すると同じ場所に作成し直します。", AppName,
                            MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                    return;
                }
                if (fi.LastWriteTimeUtc == fileTimeUtc && fi.Length == fileLength) return;

                string msg = currentPath + "\n\nこのファイルは他のプログラムによって変更されました。再読み込みしますか？";
                if (IsDirty) msg += "\n(MiniEditor 上の未保存の変更は失われます)";
                DialogResult r = MessageBox.Show(this, msg, AppName, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (r == DialogResult.Yes)
                {
                    int caret = editor.SelectionStart;
                    if (LoadFile(currentPath, currentEncoding))
                    {
                        editor.Select(Math.Min(caret, editor.TextLength), 0);
                        editor.ScrollToCaret();
                    }
                }
                else
                {
                    fileTimeUtc = fi.LastWriteTimeUtc;
                    fileLength = fi.Length;
                }
            }
            catch { }
            finally
            {
                checkingExternal = false;
            }
        }

        // =========================================================
        //  自動バックアップ (%LOCALAPPDATA%\MiniEditor\backup)
        //  保存または正常終了したら削除する。異常終了時はここから復旧できる。
        // =========================================================
        void AutoSaveBackup()
        {
            if (!IsDirty) return;
            try
            {
                Directory.CreateDirectory(BackupFolder);
                if (backupPath == null)
                {
                    backupPath = Path.Combine(BackupFolder,
                        DocName() + "." + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".bak.txt");
                }
                File.WriteAllText(backupPath, editor.Text, TextEncodingUtil.Utf8Bom);
            }
            catch { }
        }

        void DeleteBackup()
        {
            if (backupPath == null) return;
            try { File.Delete(backupPath); } catch { }
            backupPath = null;
        }

        void OpenBackupFolder()
        {
            try
            {
                Directory.CreateDirectory(BackupFolder);
                Process.Start("explorer.exe", "\"" + BackupFolder + "\"");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "フォルダーを開けませんでした。\n" + BackupFolder + "\n" + ex.Message, AppName);
            }
        }

        // =========================================================
        //  ドラッグ&ドロップ
        // =========================================================
        void OnDragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy;
        }

        void OnDragDrop(object sender, DragEventArgs e)
        {
            string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null || files.Length == 0) return;
            string path = files[0];
            // ドロップ元 (エクスプローラー) を待たせないよう後で開く
            BeginInvoke((MethodInvoker)delegate
            {
                if (ConfirmDiscard()) LoadFile(path, null);
            });
        }
    }
}
