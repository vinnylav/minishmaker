using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace MinishMaker.Core
{
    /// <summary>Keeps the program open after an error, and writes what went wrong next to MinishMaker.exe.</summary>
    public static class CrashReport
    {
        public const string FileName = "crash-report.txt";
        static string last;

        public static void Install()
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) =>
            {
                var path = Write(e.Exception);
                MessageBox.Show("Something went wrong: " + e.Exception.Message + "\n\nThe program is still open, so save your work now."
                    + (path == null ? "" : "\n\nThe details are in " + path), "MinishMaker", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            };
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Write(e.ExceptionObject);
        }

        /// <summary>Adds the error to the report. Returns where the report is, or null if it could not be written.</summary>
        public static string Write(object error)
        {
            var text = Convert.ToString(error);
            foreach (var folder in new[] { AppDomain.CurrentDomain.BaseDirectory, Path.GetTempPath() })
            {
                var path = Path.Combine(folder, FileName);
                if (text == last) return path; // the same error on every redraw is written once
                try
                {
                    File.AppendAllText(path, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + Environment.OSVersion + "\r\n" + text + "\r\n\r\n");
                    last = text;
                    return path;
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            return null;
        }
    }
}
