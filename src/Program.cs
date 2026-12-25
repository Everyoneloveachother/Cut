using System;
using System.Threading;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Security.Principal;
using System.Security.AccessControl;
using System.Text;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("Cut")]
[assembly: System.Reflection.AssemblyProduct("Cut")]
[assembly: System.Reflection.AssemblyDescription("View, capture and edit images")]
[assembly: System.Reflection.AssemblyVersion("1.4.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.4.0.0")]

namespace Cut
{
    internal static class Program
    {
        const string MutexName = "Local\\Cut-SingleInstance-5b1e9f2c";

        static string PipeName
        {
            get { return "Cut.Open.5b1e9f2c." + Process.GetCurrentProcess().SessionId; }
        }

        // Explorer can launch a process per file. Send each request to the
        // existing window on a pipe restricted to this Windows account.
        internal static void Forward(string name, string[] files)
        {
            using (var pipe = new NamedPipeClientStream(".", name, PipeDirection.Out,
                PipeOptions.None, TokenImpersonationLevel.Identification))
            {
                pipe.Connect(3500);
                using (var writer = new BinaryWriter(pipe, Encoding.UTF8))
                {
                    writer.Write(files.Length);
                    foreach (string file in files)
                    {
                        byte[] data = Encoding.UTF8.GetBytes(Path.GetFullPath(file));
                        writer.Write(data.Length);
                        writer.Write(data);
                    }
                }
            }
        }

        internal static void Listen(string name, MainForm form)
        {
            var acl = new PipeSecurity();
            acl.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User,
                PipeAccessRights.FullControl, AccessControlType.Allow));
            using (var server = new NamedPipeServerStream(name, PipeDirection.In, 1, PipeTransmissionMode.Byte,
                PipeOptions.None, 4096, 4096, acl))
            {
                while (!form.IsDisposed)
                {
                    server.WaitForConnection();
                    try
                    {
                        using (var input = new BinaryReader(server, Encoding.UTF8, true))
                        {
                            int count = input.ReadInt32();
                            if (count < 0 || count > 8192) throw new InvalidDataException();
                            var files = new string[count];
                            int remaining = 1024 * 1024;
                            for (int i = 0; i < count; i++)
                            {
                                int size = input.ReadInt32();
                                if (size < 1 || size > 131072 || size > remaining) throw new InvalidDataException();
                                remaining -= size;
                                byte[] data = input.ReadBytes(size);
                                if (data.Length != size) throw new EndOfStreamException();
                                files[i] = Encoding.UTF8.GetString(data);
                            }
                            form.BeginInvoke(new Action(() => form.OpenFromExplorer(files)));
                        }
                    }
                    catch (IOException) { }
                    catch (InvalidDataException) { }
                    finally { server.Disconnect(); }
                }
            }
        }

        [STAThread]
        static int Main(string[] args)
        {
#if SELFTEST
            if (args.Length > 0) return SelfTest.Run(args);
#endif
            if (args.Length == 1 && (args[0] == "--register-viewer" || args[0] == "--unregister-viewer"))
            {
                try
                {
                    if (args[0] == "--register-viewer") ViewerRegistration.Register();
                    else ViewerRegistration.Unregister();
                    return 0;
                }
                catch (Exception) { return 1; }
            }
            bool created;
            var mutex = new Mutex(false, MutexName, out created);
            if (!created)
            {
                try
                {
                    Native.AllowSetForegroundWindow(-1);
                    Forward(PipeName, args);
                    return 0;
                }
                catch (Exception)
                {
                    MessageBox.Show("Close the other copy of Cut and try again.", "Cut");
                    return 1;
                }
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) =>
                MessageBox.Show("Something went wrong:\n\n" + e.Exception.Message, "Cut",
                                MessageBoxButtons.OK, MessageBoxIcon.Warning);

            ThreadPool.QueueUserWorkItem(_ => ImageIO.CleanTemp());

            var form = new MainForm(Settings.Load(), args);
            IntPtr handle = form.Handle;
            var listener = new Thread(() =>
            {
                try { Listen(PipeName, form); }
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
