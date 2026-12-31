using System;
using System.Windows.Forms;

namespace MinishMaker
{
    static class Program
    {
        /// <summary>
        /// The main entry point for the application.
        /// </summary>
        [STAThread]
        static void Main(string[] args)
        {
            Core.CrashReport.Install();
            Core.GamePack.Load();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            var main = new UI.MainWindow();
            main.Shown += (s, e) => main.OpenAfterUpdate(args);
            Application.Run(main);
            Core.Updater.Finish();
        }
    }
}
