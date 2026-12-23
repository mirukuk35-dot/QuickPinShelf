using System;
using System.Windows.Forms;

namespace QuickPinShelf
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) => Fatal(e.Exception);
            try { Application.Run(new MainForm()); }
            catch (Exception ex) { Fatal(ex); }
        }

        static void Fatal(Exception ex)
        {
            MessageBox.Show("予期しないエラーが発生しました。\n\n" + ex.Message, "QuickPinShelf",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
