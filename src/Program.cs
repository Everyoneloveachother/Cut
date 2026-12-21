using System;
using System.Threading;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("Cut")]
[assembly: System.Reflection.AssemblyProduct("Cut")]
[assembly: System.Reflection.AssemblyDescription("Capture a part of your screen")]
[assembly: System.Reflection.AssemblyVersion("1.2.1.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.2.1.0")]

namespace Cut
{
    internal static class Program
    {
        const string MutexName = "Local\\Cut-SingleInstance-5b1e9f2c";
        const string EventName = "Local\\Cut-Activate-5b1e9f2c";

        [STAThread]
        static int Main(string[] args)
        {
#if SELFTEST
            if (args.Length > 0) return SelfTest.Run(args);
#endif
            bool created;
            var mutex = new Mutex(false, MutexName, out created);
            if (!created)
            {
                // Already running: bring that window forward instead of opening a second one.
                try
                {
                    Native.AllowSetForegroundWindow(-1);
                    using (var ev = EventWaitHandle.OpenExisting(EventName)) ev.Set();
                }
                catch (Exception) { }
                return 0;
            }

            var activate = new EventWaitHandle(false, EventResetMode.AutoReset, EventName);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) =>
                MessageBox.Show("Something went wrong:\n\n" + e.Exception.Message, "Cut",
                                MessageBoxButtons.OK, MessageBoxIcon.Warning);

            ThreadPool.QueueUserWorkItem(_ => ImageIO.CleanTemp());

            var form = new MainForm(Settings.Load());
            var listener = new Thread(() =>
            {
                try
                {
                    while (activate.WaitOne())
                    {
                        if (form.IsDisposed) return;
                        form.BeginInvoke(new Action(form.ActivateFromOtherInstance));
                    }
                }
                catch (Exception) { }
            });
            listener.IsBackground = true;
            listener.Start();

            Application.Run(form);
            GC.KeepAlive(mutex);
            return 0;
        }
    }
}
