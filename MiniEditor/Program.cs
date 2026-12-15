using System;
using System.Threading;
using System.Windows.Forms;

namespace MiniEditorApp
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            // 想定外の例外でも黙って落ちず、内容を表示する
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs e)
            {
                MessageBox.Show(e.Exception.ToString(), "MiniEditor - エラー",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            };

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm(args.Length > 0 ? args[0] : null));
        }
    }
}
