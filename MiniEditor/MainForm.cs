using System;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace MiniEditorApp
{
    // メインフォーム: 画面構成・メニュー・ステータスバー・表示設定
    partial class MainForm : Form
    {
        const string AppName = "MiniEditor";

        readonly AppSettings settings;
        readonly UndoManager undo = new UndoManager();
        readonly TextBox editor;

        string prevText = "";       // 差分計算用の直前のテキスト
        bool suppressChange;        // true の間は TextChanged を履歴に記録しない

        string currentPath;         // null = 無題
        Encoding currentEncoding;
        string currentNewline = "\r\n";
        bool formatDirty;           // 文字コード・改行コードの変更 (本文以外の未保存変更)

        int zoom = 100;

        readonly Timer statusTimer;
        readonly Timer autoSaveTimer;

        FindReplaceDialog findDialog;
        SearchOptions lastSearch = new SearchOptions();

        ToolStripStatusLabel posLabel, countLabel, zoomLabel, newlineLabel, encLabel;
        ToolStripMenuItem recentMenu, wrapItem, autoIndentItem, spacesItem, autoSaveItem;
        ToolStripMenuItem undoItem, redoItem;

        public MainForm(string fileToOpen)
        {
            settings = AppSettings.Load();
            zoom = Clamp(settings.Zoom, 25, 500);
            currentEncoding = TextEncodingUtil.Utf8NoBom;

            Font = new Font("Yu Gothic UI", 9F);
            ApplyWindowBounds();
            // exe に埋め込んだアイコンをタイトルバー・タスクバーにも使う
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            // ---- 本体 ----
            editor = new TextBox();
            editor.Multiline = true;
            editor.WordWrap = settings.WordWrap;
            editor.ScrollBars = settings.WordWrap ? ScrollBars.Vertical : ScrollBars.Both;
            editor.AcceptsTab = true;
            editor.AcceptsReturn = true;
            editor.HideSelection = false;
            editor.MaxLength = 0;
            editor.Dock = DockStyle.Fill;
            editor.AllowDrop = true;
            editor.ContextMenuStrip = BuildContextMenu();
            editor.TextChanged += OnEditorTextChanged;
            editor.KeyDown += OnEditorKeyDown;
            editor.KeyUp += delegate { RequestStatus(); };
            editor.MouseUp += delegate { RequestStatus(); };
            editor.MouseDown += delegate { undo.BreakMerge(); };
            editor.MouseWheel += OnEditorMouseWheel;
            editor.DragEnter += OnDragEnter;
            editor.DragDrop += OnDragDrop;
            ApplyFont();

            // ---- ステータスバー ----
            StatusStrip status = new StatusStrip();
            posLabel = new ToolStripStatusLabel();
            posLabel.Spring = true;
            posLabel.TextAlign = ContentAlignment.MiddleLeft;
            countLabel = StatusLabel();
            zoomLabel = StatusLabel();
            newlineLabel = StatusLabel();
            encLabel = StatusLabel();
            status.Items.AddRange(new ToolStripItem[] { posLabel, countLabel, zoomLabel, newlineLabel, encLabel });

            MenuStrip menu = BuildMenu();

            // Fill のコントロールを先に追加する (Dock の重なり順のため)
            Controls.Add(BuildEditorArea());
            Controls.Add(status);
            Controls.Add(menu);
            MainMenuStrip = menu;

            // ステータス更新は少し遅らせてまとめて行う (大きなファイルでの入力を重くしないため)
            statusTimer = new Timer();
            statusTimer.Interval = 120;
            statusTimer.Tick += delegate { statusTimer.Stop(); UpdateStatus(); };

            autoSaveTimer = new Timer();
            autoSaveTimer.Interval = settings.AutoSaveSeconds * 1000;
            autoSaveTimer.Tick += delegate { AutoSaveBackup(); };
            if (settings.AutoSave) autoSaveTimer.Start();

            RebuildRecentMenu();
            Activated += delegate { CheckExternalChange(); };

            if (!string.IsNullOrEmpty(fileToOpen) && File.Exists(fileToOpen))
                LoadFile(fileToOpen, null);
            else
                NewFileCore();
        }

        static ToolStripStatusLabel StatusLabel()
        {
            ToolStripStatusLabel l = new ToolStripStatusLabel();
            l.BorderSides = ToolStripStatusLabelBorderSides.Left;
            l.Padding = new Padding(6, 0, 6, 0);
            return l;
        }

        // =========================================================
        //  メニュー
        // =========================================================
        static ToolStripMenuItem Item(string text, Keys keys, EventHandler onClick)
        {
            ToolStripMenuItem mi = new ToolStripMenuItem(text, null, onClick);
            if (keys != Keys.None) mi.ShortcutKeys = keys;
            return mi;
        }

        static ToolStripMenuItem Item(string text, Keys keys, string keyDisplay, EventHandler onClick)
        {
            ToolStripMenuItem mi = Item(text, keys, onClick);
            mi.ShortcutKeyDisplayString = keyDisplay;
            return mi;
        }

        MenuStrip BuildMenu()
        {
            MenuStrip menu = new MenuStrip();

            // ---- ファイル ----
            ToolStripMenuItem file = new ToolStripMenuItem("ファイル(&F)");
            recentMenu = new ToolStripMenuItem("最近使ったファイル(&R)");
            file.DropDownItems.AddRange(new ToolStripItem[] {
                Item("新規(&N)", Keys.Control | Keys.N, delegate { NewFile(); }),
                Item("開く(&O)...", Keys.Control | Keys.O, delegate { OpenFile(); }),
                Item("上書き保存(&S)", Keys.Control | Keys.S, delegate { Save(); }),
                Item("名前を付けて保存(&A)...", Keys.Control | Keys.Shift | Keys.S, delegate { SaveAs(); }),
                new ToolStripSeparator(),
                recentMenu,
                new ToolStripSeparator(),
                Item("HTML としてエクスポート(&E)...", Keys.None, delegate { ExportHtml(); }),
                Item("バックアップ フォルダーを開く(&B)", Keys.None, delegate { OpenBackupFolder(); }),
                new ToolStripSeparator(),
                Item("終了(&X)", Keys.None, delegate { Close(); }),
            });

            // ---- 編集 ----
            ToolStripMenuItem edit = new ToolStripMenuItem("編集(&E)");
            undoItem = Item("元に戻す(&U)", Keys.Control | Keys.Z, delegate { DoUndo(); });
            redoItem = Item("やり直し(&R)", Keys.Control | Keys.Y, delegate { DoRedo(); });
            edit.DropDownItems.AddRange(new ToolStripItem[] {
                undoItem,
                redoItem,
                new ToolStripSeparator(),
                Item("切り取り(&T)", Keys.Control | Keys.X, delegate { DoCut(); }),
                Item("コピー(&C)", Keys.Control | Keys.C, delegate { editor.Copy(); }),
                Item("貼り付け(&P)", Keys.Control | Keys.V, delegate { DoPaste(); }),
                Item("削除(&L)", Keys.None, "Del", delegate { DoDelete(); }),
                new ToolStripSeparator(),
                Item("すべて選択(&A)", Keys.Control | Keys.A, delegate { editor.SelectAll(); RequestStatus(); }),
                new ToolStripSeparator(),
                Item("検索(&F)...", Keys.Control | Keys.F, delegate { ShowFindDialog(false); }),
                Item("次を検索(&N)", Keys.F3, delegate { FindNextCommand(true); }),
                Item("前を検索(&V)", Keys.Shift | Keys.F3, delegate { FindNextCommand(false); }),
                Item("置換(&H)...", Keys.Control | Keys.H, delegate { ShowFindDialog(true); }),
                Item("行へ移動(&G)...", Keys.Control | Keys.G, delegate { GoToLine(); }),
                new ToolStripSeparator(),
                Item("行を複製(&D)", Keys.Control | Keys.D, delegate { DuplicateLine(); }),
                Item("行を上へ移動", Keys.Alt | Keys.Up, delegate { MoveLines(-1); }),
                Item("行を下へ移動", Keys.Alt | Keys.Down, delegate { MoveLines(1); }),
                Item("インデントを増やす", Keys.None, "Tab", delegate { IndentLines(true); }),
                Item("インデントを減らす", Keys.None, "Shift+Tab", delegate { IndentLines(false); }),
                new ToolStripSeparator(),
                Item("日付と時刻(&I)", Keys.F5, delegate { InsertDateTime(); }),
            });
            // 無効化したままだとショートカットも効かなくなるので、閉じたら有効に戻す
            edit.DropDownOpening += delegate { undoItem.Enabled = undo.CanUndo; redoItem.Enabled = undo.CanRedo; };
            edit.DropDownClosed += delegate { undoItem.Enabled = true; redoItem.Enabled = true; };

            // ---- 表示 ----
            ToolStripMenuItem view = new ToolStripMenuItem("表示(&V)");
            wrapItem = Item("右端で折り返す(&W)", Keys.None, delegate { ToggleWrap(); });
            wrapItem.Checked = settings.WordWrap;
            previewItem = Item("Markdown プレビュー(&M)", Keys.Control | Keys.Shift | Keys.M, delegate { TogglePreview(); });
            view.DropDownItems.AddRange(new ToolStripItem[] {
                previewItem,
                new ToolStripSeparator(),
                wrapItem,
                Item("フォント(&F)...", Keys.None, delegate { ChooseFont(); }),
                new ToolStripSeparator(),
                Item("拡大(&I)", Keys.Control | Keys.Oemplus, "Ctrl++", delegate { SetZoom(zoom + 10); }),
                Item("縮小(&O)", Keys.Control | Keys.OemMinus, "Ctrl+-", delegate { SetZoom(zoom - 10); }),
                Item("ズームを元に戻す(&R)", Keys.Control | Keys.D0, "Ctrl+0", delegate { SetZoom(100); }),
            });

            // ---- 設定 ----
            ToolStripMenuItem opt = new ToolStripMenuItem("設定(&S)");
            autoIndentItem = Item("自動インデント(&A)", Keys.None, delegate
            {
                settings.AutoIndent = !settings.AutoIndent;
                autoIndentItem.Checked = settings.AutoIndent;
            });
            autoIndentItem.Checked = settings.AutoIndent;
            spacesItem = Item("インデントにスペースを使う(&S)", Keys.None, delegate
            {
                settings.IndentWithSpaces = !settings.IndentWithSpaces;
                spacesItem.Checked = settings.IndentWithSpaces;
            });
            spacesItem.Checked = settings.IndentWithSpaces;
            autoSaveItem = Item("自動バックアップ(&B)", Keys.None, delegate { ToggleAutoSave(); });
            autoSaveItem.Checked = settings.AutoSave;
            opt.DropDownItems.AddRange(new ToolStripItem[] {
                autoIndentItem,
                spacesItem,
                Item("インデント幅(&W)...", Keys.None, delegate { ChangeIndentSize(); }),
                new ToolStripSeparator(),
                autoSaveItem,
                Item("自動バックアップの間隔(&I)...", Keys.None, delegate { ChangeAutoSaveInterval(); }),
            });

            // ---- 文字コード / 改行コード ----
            ToolStripMenuItem enc = new ToolStripMenuItem("文字コード(&C)");
            enc.DropDownItems.AddRange(new ToolStripItem[] {
                EncItem("UTF-8 (BOMなし)", TextEncodingUtil.Utf8NoBom),
                EncItem("UTF-8 (BOM付き)", TextEncodingUtil.Utf8Bom),
                EncItem("Shift_JIS", TextEncodingUtil.ShiftJis),
                EncItem("UTF-16 LE", TextEncodingUtil.Utf16LE),
                EncItem("UTF-16 BE", TextEncodingUtil.Utf16BE),
                EncItem("EUC-JP", TextEncodingUtil.EucJp),
                new ToolStripSeparator(),
                NewlineItem("改行: CRLF (Windows)", "\r\n"),
                NewlineItem("改行: LF (Unix/Mac)", "\n"),
                NewlineItem("改行: CR (旧Mac)", "\r"),
                new ToolStripSeparator(),
                Item("指定の文字コードで開き直す(&R)...", Keys.None, delegate { ReopenWithEncoding(); }),
            });
            enc.DropDownOpening += delegate
            {
                foreach (ToolStripItem it in enc.DropDownItems)
                {
                    ToolStripMenuItem mi = it as ToolStripMenuItem;
                    if (mi == null) continue;
                    Encoding e = mi.Tag as Encoding;
                    string nl = mi.Tag as string;
                    if (e != null) mi.Checked = TextEncodingUtil.Same(e, currentEncoding);
                    else if (nl != null) mi.Checked = nl == currentNewline;
                }
            };

            menu.Items.AddRange(new ToolStripItem[] { file, edit, view, opt, enc });
            return menu;
        }

        ToolStripMenuItem EncItem(string text, Encoding e)
        {
            ToolStripMenuItem mi = new ToolStripMenuItem(text);
            mi.Tag = e;
            mi.Click += delegate { SetEncoding(e); };
            return mi;
        }

        ToolStripMenuItem NewlineItem(string text, string nl)
        {
            ToolStripMenuItem mi = new ToolStripMenuItem(text);
            mi.Tag = nl;
            mi.Click += delegate { SetNewline(nl); };
            return mi;
        }

        ContextMenuStrip BuildContextMenu()
        {
            ContextMenuStrip cm = new ContextMenuStrip();
            ToolStripMenuItem u = Item("元に戻す(&U)", Keys.None, "Ctrl+Z", delegate { DoUndo(); });
            ToolStripMenuItem r = Item("やり直し(&R)", Keys.None, "Ctrl+Y", delegate { DoRedo(); });
            ToolStripMenuItem x = Item("切り取り(&T)", Keys.None, "Ctrl+X", delegate { DoCut(); });
            ToolStripMenuItem c = Item("コピー(&C)", Keys.None, "Ctrl+C", delegate { editor.Copy(); });
            ToolStripMenuItem v = Item("貼り付け(&P)", Keys.None, "Ctrl+V", delegate { DoPaste(); });
            ToolStripMenuItem d = Item("削除(&D)", Keys.None, "Del", delegate { DoDelete(); });
            cm.Items.AddRange(new ToolStripItem[] {
                u, r, new ToolStripSeparator(), x, c, v, d, new ToolStripSeparator(),
                Item("すべて選択(&A)", Keys.None, "Ctrl+A", delegate { editor.SelectAll(); RequestStatus(); }),
            });
            cm.Opening += delegate
            {
                bool sel = editor.SelectionLength > 0;
                u.Enabled = undo.CanUndo;
                r.Enabled = undo.CanRedo;
                x.Enabled = sel; c.Enabled = sel; d.Enabled = sel;
                bool hasText = false;
                try { hasText = Clipboard.ContainsText(); } catch { }
                v.Enabled = hasText;
            };
            return cm;
        }

        void RebuildRecentMenu()
        {
            recentMenu.DropDownItems.Clear();
            if (settings.RecentFiles.Count == 0)
            {
                ToolStripMenuItem none = new ToolStripMenuItem("(なし)");
                none.Enabled = false;
                recentMenu.DropDownItems.Add(none);
                return;
            }
            for (int i = 0; i < settings.RecentFiles.Count; i++)
            {
                string p = settings.RecentFiles[i];
                ToolStripMenuItem mi = new ToolStripMenuItem("&" + ((i + 1) % 10) + "  " + p.Replace("&", "&&"));
                mi.Tag = p;
                // メニュー項目のクリック中にメニューを作り直さないよう、処理を後回しにする
                mi.Click += delegate { BeginInvoke((MethodInvoker)delegate { OpenRecent(p); }); };
                recentMenu.DropDownItems.Add(mi);
            }
            recentMenu.DropDownItems.Add(new ToolStripSeparator());
            recentMenu.DropDownItems.Add(Item("履歴をクリア", Keys.None, delegate
            {
                BeginInvoke((MethodInvoker)delegate { settings.RecentFiles.Clear(); RebuildRecentMenu(); });
            }));
        }

        // =========================================================
        //  表示・設定
        // =========================================================
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            // テンキーの + - 0 でもズームできるようにする
            switch (keyData)
            {
                case Keys.Control | Keys.Add: SetZoom(zoom + 10); return true;
                case Keys.Control | Keys.Subtract: SetZoom(zoom - 10); return true;
                case Keys.Control | Keys.NumPad0: SetZoom(100); return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        void OnEditorMouseWheel(object sender, MouseEventArgs e)
        {
            if ((ModifierKeys & Keys.Control) != 0)
            {
                SetZoom(zoom + (e.Delta > 0 ? 10 : -10));
                HandledMouseEventArgs h = e as HandledMouseEventArgs;
                if (h != null) h.Handled = true;   // スクロールさせない
            }
        }

        void SetZoom(int z)
        {
            z = Clamp(z, 25, 500);
            if (z == zoom) return;
            zoom = z;
            settings.Zoom = z;
            ApplyFont();
            RequestStatus();
        }

        void ApplyFont()
        {
            float size = Math.Max(4f, settings.FontSize * zoom / 100f);
            editor.Font = new Font(settings.FontName, size);
        }

        void ChooseFont()
        {
            using (FontDialog dlg = new FontDialog())
            {
                dlg.Font = new Font(settings.FontName, settings.FontSize);
                dlg.ShowEffects = false;
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                settings.FontName = dlg.Font.Name;
                settings.FontSize = dlg.Font.Size;
                ApplyFont();
            }
        }

        void ToggleWrap()
        {
            int caret = editor.SelectionStart;
            editor.WordWrap = !editor.WordWrap;
            editor.ScrollBars = editor.WordWrap ? ScrollBars.Vertical : ScrollBars.Both;
            wrapItem.Checked = editor.WordWrap;
            settings.WordWrap = editor.WordWrap;
            editor.Select(Math.Min(caret, editor.TextLength), 0);
            editor.ScrollToCaret();
        }

        void ChangeIndentSize()
        {
            string s = InputDialog.Prompt(this, Font, "インデント幅", "スペースの数 (1 - 16):", settings.IndentSize.ToString());
            int n;
            if (s == null || !int.TryParse(s, out n)) return;
            settings.IndentSize = Clamp(n, 1, 16);
        }

        void ToggleAutoSave()
        {
            settings.AutoSave = !settings.AutoSave;
            autoSaveItem.Checked = settings.AutoSave;
            if (settings.AutoSave) autoSaveTimer.Start(); else autoSaveTimer.Stop();
        }

        void ChangeAutoSaveInterval()
        {
            string s = InputDialog.Prompt(this, Font, "自動バックアップの間隔", "秒数 (10 - 3600):", settings.AutoSaveSeconds.ToString());
            int n;
            if (s == null || !int.TryParse(s, out n)) return;
            settings.AutoSaveSeconds = Clamp(n, 10, 3600);
            autoSaveTimer.Interval = settings.AutoSaveSeconds * 1000;
        }

        void ApplyWindowBounds()
        {
            Rectangle r = settings.WindowBounds;
            bool visible = false;
            if (r.Width >= 200 && r.Height >= 150)
            {
                foreach (Screen s in Screen.AllScreens)
                    if (s.WorkingArea.IntersectsWith(r)) { visible = true; break; }
            }
            if (visible)
            {
                StartPosition = FormStartPosition.Manual;
                Bounds = r;
            }
            else
            {
                StartPosition = FormStartPosition.CenterScreen;
                ClientSize = new Size(860, 600);
            }
            if (settings.Maximized) WindowState = FormWindowState.Maximized;
        }

        void StoreWindowBounds()
        {
            settings.WindowBounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            settings.Maximized = WindowState == FormWindowState.Maximized;
        }

        // =========================================================
        //  ステータスバー・タイトル
        // =========================================================
        void RequestStatus()
        {
            statusTimer.Stop();
            statusTimer.Start();
        }

        void UpdateStatus()
        {
            string t = editor.Text;
            int pos = Math.Min(editor.SelectionStart, t.Length);

            int line = 1, lineStart = 0, lines = 1;
            for (int i = 0; i < t.Length; i++)
            {
                if (t[i] == '\n')
                {
                    lines++;
                    if (i < pos) { line++; lineStart = i + 1; }
                }
            }

            posLabel.Text = string.Format("{0} 行, {1} 列", line, pos - lineStart + 1);
            string cnt = "文字数: " + CountChars(t, 0, t.Length);
            if (editor.SelectionLength > 0)
                cnt += " (選択: " + CountChars(t, pos, editor.SelectionLength) + ")";
            countLabel.Text = cnt + "   行数: " + lines;
            zoomLabel.Text = zoom + "%";
            newlineLabel.Text = TextEncodingUtil.NewlineName(currentNewline);
            encLabel.Text = TextEncodingUtil.DisplayName(currentEncoding);
        }

        // 改行を除き、サロゲートペア (絵文字など) は1文字として数える
        static int CountChars(string t, int start, int length)
        {
            int n = 0;
            int end = Math.Min(t.Length, start + length);
            for (int i = start; i < end; i++)
            {
                char c = t[i];
                if (c == '\r' || c == '\n' || char.IsLowSurrogate(c)) continue;
                n++;
            }
            return n;
        }

        bool IsDirty
        {
            get { return !undo.IsAtSavePoint || formatDirty; }
        }

        string DocName()
        {
            return currentPath != null ? Path.GetFileName(currentPath) : "無題";
        }

        void UpdateTitle()
        {
            Text = (IsDirty ? "*" : "") + DocName() + " - " + AppName;
        }

        static int Clamp(int v, int min, int max)
        {
            return v < min ? min : (v > max ? max : v);
        }
    }
}
