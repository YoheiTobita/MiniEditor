using System;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace MiniEditorApp
{
    // メインフォーム: 編集操作 (履歴・インデント・行操作・検索置換)
    partial class MainForm
    {
        // =========================================================
        //  変更の記録 (元に戻す / やり直し)
        // =========================================================
        void OnEditorTextChanged(object sender, EventArgs e)
        {
            if (suppressChange) return;
            string now = editor.Text;
            RecordDiff(prevText, now);
            prevText = now;
            UpdateTitle();
            RequestStatus();
            RequestPreview();
        }

        void RecordDiff(string a, string b)
        {
            int max = Math.Min(a.Length, b.Length);
            int pre = 0;
            while (pre < max && a[pre] == b[pre]) pre++;

            // 同じ文字が続く箇所での入力・削除は、カーソル位置を基準に変更位置を決める
            int delta = b.Length - a.Length;
            int cap = editor.SelectionStart - Math.Max(delta, 0);
            if (cap >= 0 && cap < pre) pre = cap;

            int suf = 0;
            while (suf < a.Length - pre && suf < b.Length - pre &&
                   a[a.Length - 1 - suf] == b[b.Length - 1 - suf]) suf++;

            undo.Record(pre, a.Substring(pre, a.Length - pre - suf), b.Substring(pre, b.Length - pre - suf));
        }

        // 履歴に記録しない置き換え (元に戻す / やり直し用)
        void ApplyRaw(int pos, int len, string text)
        {
            suppressChange = true;
            try
            {
                editor.Select(pos, len);
                editor.SelectedText = text;
            }
            finally
            {
                suppressChange = false;
            }
            prevText = editor.Text;
            RequestPreview();
        }

        // 履歴に1ステップとして記録される置き換え
        void ReplaceRange(int pos, int len, string text)
        {
            undo.BreakMerge();
            editor.Select(pos, len);
            editor.SelectedText = text;
            undo.BreakMerge();
        }

        // テキスト全体を置き換える (変化した範囲だけ書き換えてスクロール位置を保つ)
        void ReplaceWholeText(string newText)
        {
            string a = editor.Text;
            int max = Math.Min(a.Length, newText.Length);
            int pre = 0;
            while (pre < max && a[pre] == newText[pre]) pre++;
            int suf = 0;
            while (suf < a.Length - pre && suf < newText.Length - pre &&
                   a[a.Length - 1 - suf] == newText[newText.Length - 1 - suf]) suf++;
            ReplaceRange(pre, a.Length - pre - suf, newText.Substring(pre, newText.Length - pre - suf));
        }

        void DoUndo()
        {
            UndoManager.Edit e = undo.PopUndo();
            if (e == null) return;
            ApplyRaw(e.Pos, e.Inserted.Length, e.Removed);
            editor.Select(e.Pos, e.Removed.Length);
            editor.ScrollToCaret();
            UpdateTitle();
            RequestStatus();
        }

        void DoRedo()
        {
            UndoManager.Edit e = undo.PopRedo();
            if (e == null) return;
            ApplyRaw(e.Pos, e.Removed.Length, e.Inserted);
            editor.Select(e.Pos + e.Inserted.Length, 0);
            editor.ScrollToCaret();
            UpdateTitle();
            RequestStatus();
        }

        void DoCut()
        {
            if (editor.SelectionLength == 0) return;
            undo.BreakMerge();
            editor.Cut();
            undo.BreakMerge();
        }

        void DoPaste()
        {
            string s;
            try
            {
                if (!Clipboard.ContainsText()) return;
                s = Clipboard.GetText();
            }
            catch (Exception)
            {
                return;   // クリップボードを他のアプリが使用中
            }
            ReplaceRange(editor.SelectionStart, editor.SelectionLength, TextEncodingUtil.ToCrLf(s));
            editor.ScrollToCaret();
        }

        void DoDelete()
        {
            if (editor.SelectionLength > 0)
                ReplaceRange(editor.SelectionStart, editor.SelectionLength, "");
        }

        void InsertDateTime()
        {
            ReplaceRange(editor.SelectionStart, editor.SelectionLength, DateTime.Now.ToString("yyyy/MM/dd HH:mm"));
        }

        // =========================================================
        //  キー操作 (自動インデント・Tab)
        // =========================================================
        void OnEditorKeyDown(object sender, KeyEventArgs e)
        {
            switch (e.KeyCode)
            {
                case Keys.Left: case Keys.Right: case Keys.Up: case Keys.Down:
                case Keys.Home: case Keys.End: case Keys.PageUp: case Keys.PageDown:
                    undo.BreakMerge();
                    break;
            }

            if (e.KeyCode == Keys.Enter && !e.Control && !e.Alt)
            {
                if (settings.AutoIndent)
                {
                    InsertNewlineWithIndent();
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                }
                return;
            }

            if (e.KeyCode == Keys.Tab && !e.Control && !e.Alt)
            {
                if (e.Shift)
                {
                    IndentLines(false);
                    e.Handled = true; e.SuppressKeyPress = true;
                }
                else if (editor.SelectionLength > 0 && editor.SelectedText.IndexOf('\n') >= 0)
                {
                    IndentLines(true);
                    e.Handled = true; e.SuppressKeyPress = true;
                }
                else if (settings.IndentWithSpaces)
                {
                    InsertSpacesTab();
                    e.Handled = true; e.SuppressKeyPress = true;
                }
            }
        }

        // 改行し、前の行の先頭の空白 (半角・全角スペース、タブ) を引き継ぐ
        void InsertNewlineWithIndent()
        {
            string t = editor.Text;
            int caret = editor.SelectionStart;
            int ls = LineStart(t, caret);
            int i = ls;
            while (i < caret && IsIndentChar(t[i])) i++;
            string indent = t.Substring(ls, i - ls);
            ReplaceRange(caret, editor.SelectionLength, "\r\n" + indent);
            editor.ScrollToCaret();
        }

        static bool IsIndentChar(char c)
        {
            return c == ' ' || c == '\t' || c == '　';
        }

        void InsertSpacesTab()
        {
            string t = editor.Text;
            int caret = editor.SelectionStart;
            int col = caret - LineStart(t, caret);
            int n = settings.IndentSize - (col % settings.IndentSize);
            ReplaceRange(caret, editor.SelectionLength, new string(' ', n));
        }

        void IndentLines(bool increase)
        {
            string t = editor.Text;
            int selStart = editor.SelectionStart;
            int selLen = editor.SelectionLength;
            int start, end;
            GetSelectedLineRange(t, out start, out end);

            string block = t.Substring(start, end - start);
            string[] lines = block.Split(new string[] { "\r\n" }, StringSplitOptions.None);
            string unit = settings.IndentWithSpaces ? new string(' ', settings.IndentSize) : "\t";

            for (int i = 0; i < lines.Length; i++)
            {
                string l = lines[i];
                if (increase)
                {
                    if (l.Length > 0 || lines.Length == 1) lines[i] = unit + l;
                }
                else if (l.StartsWith("\t") || l.StartsWith("　"))
                {
                    lines[i] = l.Substring(1);
                }
                else
                {
                    int n = 0;
                    while (n < l.Length && n < settings.IndentSize && l[n] == ' ') n++;
                    lines[i] = l.Substring(n);
                }
            }

            string nb = string.Join("\r\n", lines);
            if (nb == block) return;
            ReplaceRange(start, end - start, nb);

            if (selLen > 0)
                editor.Select(start, nb.Length);
            else
                editor.Select(Math.Max(start, selStart + nb.Length - block.Length), 0);
            RequestStatus();
        }

        // =========================================================
        //  行操作
        // =========================================================
        static int LineStart(string t, int pos)
        {
            if (pos <= 0) return 0;
            return t.LastIndexOf('\n', pos - 1) + 1;
        }

        // 行末 (改行文字の手前) の位置
        static int LineEnd(string t, int pos)
        {
            int i = t.IndexOf('\n', pos);
            if (i < 0) return t.Length;
            if (i > 0 && t[i - 1] == '\r') i--;
            return i;
        }

        static int NextLineStart(string t, int pos)
        {
            int i = t.IndexOf('\n', pos);
            return i < 0 ? t.Length : i + 1;
        }

        // 選択範囲を含む行全体 (末尾の改行は含まない)
        void GetSelectedLineRange(string t, out int start, out int end)
        {
            int s = editor.SelectionStart;
            int e = s + editor.SelectionLength;
            // 選択が次の行の先頭で終わっている場合、その行は含めない
            if (e > s && e > 0 && LineStart(t, e) == e) e--;
            start = LineStart(t, s);
            end = LineEnd(t, Math.Max(e, start));
        }

        void DuplicateLine()
        {
            string t = editor.Text;
            int s = editor.SelectionStart;
            int l = editor.SelectionLength;
            if (l > 0)
            {
                string sel = editor.SelectedText;
                ReplaceRange(s + l, 0, sel);
                editor.Select(s + l, sel.Length);
            }
            else
            {
                int ls = LineStart(t, s);
                int le = LineEnd(t, s);
                string line = t.Substring(ls, le - ls);
                ReplaceRange(le, 0, "\r\n" + line);
                editor.Select(s + line.Length + 2, 0);
            }
            editor.ScrollToCaret();
        }

        void MoveLines(int dir)
        {
            string t = editor.Text;
            int selS = editor.SelectionStart;
            int selL = editor.SelectionLength;
            int start, end;
            GetSelectedLineRange(t, out start, out end);
            string block = t.Substring(start, end - start);

            if (dir < 0)
            {
                if (start == 0) return;
                int prevEnd = start - (start >= 2 && t[start - 2] == '\r' ? 2 : 1);
                int prevStart = LineStart(t, prevEnd);
                string prev = t.Substring(prevStart, prevEnd - prevStart);
                string nl = t.Substring(prevEnd, start - prevEnd);
                ReplaceRange(prevStart, end - prevStart, block + nl + prev);
                editor.Select(selS - (start - prevStart), selL);
            }
            else
            {
                if (end >= t.Length) return;
                int nextStart = NextLineStart(t, end);
                int nextEnd = LineEnd(t, nextStart);
                string nl = t.Substring(end, nextStart - end);
                string next = t.Substring(nextStart, nextEnd - nextStart);
                ReplaceRange(start, nextEnd - start, next + nl + block);
                editor.Select(selS + next.Length + nl.Length, selL);
            }
            editor.ScrollToCaret();
            RequestStatus();
        }

        void GoToLine()
        {
            string t = editor.Text;
            int total = 1, current = 1;
            int caret = editor.SelectionStart;
            for (int i = 0; i < t.Length; i++)
            {
                if (t[i] == '\n')
                {
                    total++;
                    if (i < caret) current++;
                }
            }

            string s = InputDialog.Prompt(this, Font, "行へ移動", "行番号 (1 - " + total + "):", current.ToString());
            int n;
            if (s == null || !int.TryParse(s.Trim(), out n)) return;
            n = Clamp(n, 1, total);

            int pos = 0;
            for (int k = 1; k < n; k++) pos = NextLineStart(t, pos);
            editor.Select(pos, 0);
            editor.ScrollToCaret();
            editor.Focus();
            RequestStatus();
        }

        // =========================================================
        //  検索・置換
        // =========================================================
        void ShowFindDialog(bool replace)
        {
            if (findDialog == null || findDialog.IsDisposed)
                findDialog = new FindReplaceDialog(this, lastSearch);
            string init = null;
            if (editor.SelectionLength > 0 && editor.SelectedText.IndexOf('\n') < 0)
                init = editor.SelectedText;
            findDialog.ShowFor(replace, init);
        }

        void FindNextCommand(bool forward)
        {
            if (lastSearch.Pattern.Length == 0) { ShowFindDialog(false); return; }
            DoFind(forward, findDialog);
        }

        public void FindFromDialog(bool forward)
        {
            lastSearch = findDialog.GetOptions();
            DoFind(forward, findDialog);
        }

        bool DoFind(bool forward, FindReplaceDialog dlg)
        {
            string err = Searcher.Validate(lastSearch);
            if (err != null) { Report(dlg, err, true); return false; }

            int start = forward ? editor.SelectionStart + editor.SelectionLength : editor.SelectionStart;
            int idx, len;
            try
            {
                if (!Searcher.Find(editor.Text, lastSearch, start, forward, true, out idx, out len))
                {
                    Report(dlg, "「" + lastSearch.Pattern + "」が見つかりません。", false);
                    return false;
                }
            }
            catch (RegexMatchTimeoutException)
            {
                Report(dlg, "検索がタイムアウトしました。正規表現を見直してください。", true);
                return false;
            }

            undo.BreakMerge();
            editor.Select(idx, len);
            editor.ScrollToCaret();
            RequestStatus();
            Report(dlg, "", false);
            return true;
        }

        public void ReplaceFromDialog()
        {
            lastSearch = findDialog.GetOptions();
            string err = Searcher.Validate(lastSearch);
            if (err != null) { Report(findDialog, err, true); return; }

            try
            {
                // 現在の選択が検索にマッチしていれば置換する
                string t = editor.Text;
                int s = editor.SelectionStart, l = editor.SelectionLength;
                int idx, len;
                if (l > 0 && Searcher.Find(t, lastSearch, s, true, false, out idx, out len) && idx == s && len == l)
                {
                    string rep = Searcher.GetReplacement(t, lastSearch, idx, len);
                    if (rep != null)
                    {
                        ReplaceRange(s, l, rep);
                        editor.Select(s + rep.Length, 0);
                    }
                }
            }
            catch (RegexMatchTimeoutException)
            {
                Report(findDialog, "置換がタイムアウトしました。正規表現を見直してください。", true);
                return;
            }
            DoFind(true, findDialog);
        }

        public void ReplaceAllFromDialog()
        {
            lastSearch = findDialog.GetOptions();
            string err = Searcher.Validate(lastSearch);
            if (err != null) { Report(findDialog, err, true); return; }

            int count;
            string result;
            try
            {
                result = Searcher.ReplaceAll(editor.Text, lastSearch, out count);
            }
            catch (RegexMatchTimeoutException)
            {
                Report(findDialog, "置換がタイムアウトしました。正規表現を見直してください。", true);
                return;
            }

            if (count == 0)
            {
                Report(findDialog, "「" + lastSearch.Pattern + "」が見つかりません。", false);
                return;
            }

            int caret = editor.SelectionStart;
            ReplaceWholeText(result);
            editor.Select(Math.Min(caret, editor.TextLength), 0);
            editor.ScrollToCaret();
            RequestStatus();
            Report(findDialog, count + " 件置換しました。(Ctrl+Z で元に戻せます)", false);
        }

        void Report(FindReplaceDialog dlg, string msg, bool isError)
        {
            if (dlg != null && !dlg.IsDisposed && dlg.Visible)
                dlg.SetMessage(msg);
            else if (msg.Length > 0)
                MessageBox.Show(this, msg, AppName, MessageBoxButtons.OK,
                    isError ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
        }
    }
}
