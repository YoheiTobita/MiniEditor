using System;
using System.Drawing;
using System.Windows.Forms;

namespace MiniEditorApp
{
    // 検索と置換 (モードレス)。閉じても破棄せず非表示にして再利用する。
    class FindReplaceDialog : Form
    {
        readonly MainForm owner;
        readonly TextBox findBox;
        readonly TextBox replaceBox;
        readonly CheckBox caseBox;
        readonly CheckBox regexBox;
        readonly Label msgLabel;

        public FindReplaceDialog(MainForm owner, SearchOptions initial)
        {
            this.owner = owner;
            Text = "検索と置換";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Font = owner.Font;
            ClientSize = new Size(470, 172);
            KeyPreview = true;

            Label l1 = new Label(); l1.Text = "検索:"; l1.SetBounds(12, 15, 65, 20);
            findBox = new TextBox(); findBox.SetBounds(80, 12, 250, 25);
            Label l2 = new Label(); l2.Text = "置換後:"; l2.SetBounds(12, 47, 65, 20);
            replaceBox = new TextBox(); replaceBox.SetBounds(80, 44, 250, 25);

            caseBox = new CheckBox(); caseBox.Text = "大文字と小文字を区別"; caseBox.SetBounds(12, 76, 180, 24);
            regexBox = new CheckBox(); regexBox.Text = "正規表現"; regexBox.SetBounds(200, 76, 130, 24);

            msgLabel = new Label();
            msgLabel.SetBounds(12, 106, 320, 60);
            msgLabel.ForeColor = Color.DimGray;

            Button next = Btn("次を検索", 8);
            Button prev = Btn("前を検索", 40);
            Button rep = Btn("置換", 72);
            Button all = Btn("すべて置換", 104);
            Button close = Btn("閉じる", 136);

            next.Click += delegate { owner.FindFromDialog(true); };
            prev.Click += delegate { owner.FindFromDialog(false); };
            rep.Click += delegate { owner.ReplaceFromDialog(); };
            all.Click += delegate { owner.ReplaceAllFromDialog(); };
            close.Click += delegate { Hide(); };

            AcceptButton = next;
            CancelButton = close;

            Controls.AddRange(new Control[] { l1, findBox, l2, replaceBox, caseBox, regexBox, msgLabel, next, prev, rep, all, close });

            if (initial != null)
            {
                findBox.Text = initial.Pattern;
                replaceBox.Text = initial.Replacement;
                caseBox.Checked = initial.MatchCase;
                regexBox.Checked = initial.UseRegex;
            }
        }

        Button Btn(string text, int y)
        {
            Button b = new Button();
            b.Text = text;
            b.SetBounds(345, y, 113, 28);
            return b;
        }

        public SearchOptions GetOptions()
        {
            SearchOptions o = new SearchOptions();
            o.Pattern = findBox.Text;
            o.Replacement = replaceBox.Text;
            o.MatchCase = caseBox.Checked;
            o.UseRegex = regexBox.Checked;
            return o;
        }

        public void SetMessage(string s)
        {
            msgLabel.Text = s;
        }

        public void ShowFor(bool replaceMode, string initialText)
        {
            if (!string.IsNullOrEmpty(initialText)) findBox.Text = initialText;
            msgLabel.Text = "";
            if (!Visible)
            {
                Rectangle r = owner.Bounds;
                Location = new Point(Math.Max(0, r.Right - Width - 30), r.Top + 80);
                Show(owner);
            }
            Activate();
            if (replaceMode && findBox.Text.Length > 0)
            {
                replaceBox.Focus();
                replaceBox.SelectAll();
            }
            else
            {
                findBox.Focus();
                findBox.SelectAll();
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.F3)
            {
                owner.FindFromDialog(!e.Shift);
                e.Handled = true;
            }
            base.OnKeyDown(e);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
            }
            base.OnFormClosing(e);
        }
    }
}
