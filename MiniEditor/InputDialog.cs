using System;
using System.Drawing;
using System.Windows.Forms;

namespace MiniEditorApp
{
    // 簡単な入力・選択ダイアログ
    static class InputDialog
    {
        // キャンセル時は null
        public static string Prompt(IWin32Window owner, Font font, string title, string label, string initial)
        {
            using (Form f = NewDialog(title, font, 330, 110))
            {
                Label l = new Label();
                l.Text = label;
                l.AutoSize = true;
                l.Location = new Point(12, 12);

                TextBox tb = new TextBox();
                tb.SetBounds(12, 36, 306, 25);
                tb.Text = initial ?? "";

                f.Controls.Add(l);
                f.Controls.Add(tb);
                AddButtons(f, 74);
                f.Shown += delegate { tb.Focus(); tb.SelectAll(); };

                return f.ShowDialog(owner) == DialogResult.OK ? tb.Text : null;
            }
        }

        // キャンセル時は -1
        public static int Choose(IWin32Window owner, Font font, string title, string label, string[] items, int selected)
        {
            using (Form f = NewDialog(title, font, 330, 110))
            {
                Label l = new Label();
                l.Text = label;
                l.AutoSize = true;
                l.Location = new Point(12, 12);

                ComboBox cb = new ComboBox();
                cb.DropDownStyle = ComboBoxStyle.DropDownList;
                cb.Items.AddRange(items);
                cb.SelectedIndex = Math.Max(0, Math.Min(selected, items.Length - 1));
                cb.SetBounds(12, 36, 306, 25);

                f.Controls.Add(l);
                f.Controls.Add(cb);
                AddButtons(f, 74);

                return f.ShowDialog(owner) == DialogResult.OK ? cb.SelectedIndex : -1;
            }
        }

        // 2つのドロップダウンから選ぶ。キャンセル時は false
        public static bool ChooseTwo(IWin32Window owner, Font font, string title,
            string label1, string[] items1, int selected1,
            string label2, string[] items2, int selected2,
            out int result1, out int result2)
        {
            result1 = -1;
            result2 = -1;
            using (Form f = NewDialog(title, font, 330, 150))
            {
                Label l1 = new Label();
                l1.Text = label1;
                l1.SetBounds(12, 17, 100, 20);
                ComboBox cb1 = new ComboBox();
                cb1.DropDownStyle = ComboBoxStyle.DropDownList;
                cb1.Items.AddRange(items1);
                cb1.SelectedIndex = Math.Max(0, Math.Min(selected1, items1.Length - 1));
                cb1.SetBounds(115, 14, 203, 25);

                Label l2 = new Label();
                l2.Text = label2;
                l2.SetBounds(12, 53, 100, 20);
                ComboBox cb2 = new ComboBox();
                cb2.DropDownStyle = ComboBoxStyle.DropDownList;
                cb2.Items.AddRange(items2);
                cb2.SelectedIndex = Math.Max(0, Math.Min(selected2, items2.Length - 1));
                cb2.SetBounds(115, 50, 203, 25);

                f.Controls.AddRange(new Control[] { l1, cb1, l2, cb2 });
                AddButtons(f, 110);

                if (f.ShowDialog(owner) != DialogResult.OK) return false;
                result1 = cb1.SelectedIndex;
                result2 = cb2.SelectedIndex;
                return true;
            }
        }

        static Form NewDialog(string title, Font font, int w, int h)
        {
            Form f = new Form();
            f.Text = title;
            f.FormBorderStyle = FormBorderStyle.FixedDialog;
            f.StartPosition = FormStartPosition.CenterParent;
            f.MinimizeBox = false;
            f.MaximizeBox = false;
            f.ShowInTaskbar = false;
            f.Font = font;
            f.ClientSize = new Size(w, h);
            return f;
        }

        static void AddButtons(Form f, int y)
        {
            Button ok = new Button();
            ok.Text = "OK";
            ok.DialogResult = DialogResult.OK;
            ok.SetBounds(f.ClientSize.Width - 184, y, 84, 28);

            Button cancel = new Button();
            cancel.Text = "キャンセル";
            cancel.DialogResult = DialogResult.Cancel;
            cancel.SetBounds(f.ClientSize.Width - 94, y, 84, 28);

            f.Controls.Add(ok);
            f.Controls.Add(cancel);
            f.AcceptButton = ok;
            f.CancelButton = cancel;
        }
    }
}
