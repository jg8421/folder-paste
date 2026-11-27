using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Folder Paste Setup")]
[assembly: AssemblyCompany("Jerry Gong")]
[assembly: AssemblyProduct("Folder Paste")]
[assembly: AssemblyVersion("1.0.0.0")]

internal static class Setup
{
    private const string Verb = "JerryGong.SaveClipboardAsTXT";
    private const string StartupName = "FolderPaste.JerryGong";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "JerryGong.ClipboardToTxt");
    private static readonly string Program = Path.Combine(Folder, "FolderPaste.exe");
    private static readonly string Legacy = Path.Combine(Folder, "SaveClipboardAsTxt.exe");
    private static readonly string[] Verbs = {
        @"Software\Classes\Directory\Background\shell\" + Verb, @"Software\Classes\Directory\shell\" + Verb
    };
    private static readonly string[] Targets = { "%V|", "%1|" };

    [STAThread]
    private static int Main(string[] args)
    {
#if UNINSTALLER
        bool uninstall = true;
#else
        bool uninstall = false;
#endif
        bool quiet = false;
        foreach (string argument in args)
        {
            if (argument == "--uninstall") uninstall = true;
            else if (argument == "--quiet") quiet = true;
            else if (argument != "--install") return 2;
        }
        try
        {
            bool ownSetup;
            using (var setup = new Mutex(true, @"Local\FolderPaste.JerryGong.Setup", out ownSetup))
            {
                if (!ownSetup)
                    throw new InvalidOperationException("Another Folder Paste setup is already running.");
                try
                {
                    if (uninstall) Uninstall();
                    else Install();
                }
                finally { setup.ReleaseMutex(); }
            }
            if (!quiet)
                MessageBox.Show(uninstall ?
                    "Folder Paste was removed. Your TXT and PNG files are still in their folders." :
                    "Folder Paste is active. Press Ctrl+V in an Explorer file list to save clipboard text or a screenshot.",
                    "Folder Paste", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return 0;
        }
        catch (Exception error)
        {
            if (!quiet)
                MessageBox.Show(error.Message, "Folder Paste", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }

#if !UNINSTALLER
    private static void Install()
    {
        string[] before = CheckCommands();
        string previousRun = ReadRun();
        Directory.CreateDirectory(Folder);
        string stage = Path.Combine(Folder, Guid.NewGuid().ToString("N") + ".tmp");
        string backup = Path.Combine(Folder, Guid.NewGuid().ToString("N") + ".bak");
        bool replaced = false;
        bool installed = false;
        try
        {
            using (Stream resource = Assembly.GetExecutingAssembly().GetManifestResourceStream("FolderPaste.exe"))
            using (var file = new FileStream(stage, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                resource.CopyTo(file);

            StopRunning();
            if (File.Exists(Program))
            {
                File.Replace(stage, Program, backup);
                replaced = true;
            }
            else
                File.Move(stage, Program);
            installed = true;

            for (int i = 0; i < Verbs.Length; i++)
                SetCommand(i, Command(i));
            SetRun(Quote(Program));
            StartAndCheck();
            RefreshExplorer();
        }
        catch
        {
            StopRunning();
            for (int i = 0; i < Verbs.Length; i++)
                SetCommand(i, before[i]);
            SetRun(previousRun);
            if (installed)
            {
                File.Delete(Program);
                if (replaced)
                    File.Move(backup, Program);
            }
            if (previousRun != null && File.Exists(Program))
                using (StartProgram("")) { }
            RefreshExplorer();
            throw;
        }
        finally
        {
            File.Delete(stage);
            if (File.Exists(Program))
                File.Delete(backup);
        }
    }
#else
    private static void Install() { throw new InvalidOperationException("Use Folder Paste Setup to install."); }
#endif

    private static void Uninstall()
    {
        CheckCommands();
        ReadRun();
        StopRunning();
        SetRun(null);
        for (int i = 0; i < Verbs.Length; i++)
            SetCommand(i, null);
        RefreshExplorer();
        File.Delete(Program);
        File.Delete(Legacy);
        if (Directory.Exists(Folder) && Directory.GetFileSystemEntries(Folder).Length == 0)
            Directory.Delete(Folder);
    }

    private static string[] CheckCommands()
    {
        var original = new string[Verbs.Length];
        for (int i = 0; i < Verbs.Length; i++)
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(Verbs[i]))
            {
                if (key == null)
                    continue;
                using (RegistryKey command = key.OpenSubKey("command"))
                    original[i] = command == null ? null : command.GetValue("") as string;
                if (original[i] != Command(i) && original[i] != Quote(Legacy) + " " + Quote(Targets[i]))
                    throw new InvalidOperationException("An existing menu item has a different command. Setup left it alone.");
            }
        }
        return original;
    }

    private static void SetCommand(int index, string value)
    {
        if (value == null)
        {
            Registry.CurrentUser.DeleteSubKeyTree(Verbs[index], false);
            return;
        }
        using (RegistryKey key = Registry.CurrentUser.CreateSubKey(Verbs[index]))
        using (RegistryKey command = key.CreateSubKey("command"))
        {
            key.SetValue("MUIVerb", "Save Clipboard as TXT");
            key.SetValue("NeverDefault", "");
            if (index == 1) key.SetValue("MultiSelectModel", "Single");
            command.SetValue("", value);
        }
    }

    private static string ReadRun()
    {
        using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey))
        {
            string value = key == null ? null : key.GetValue(StartupName) as string;
            if (value != null && value != Quote(Program))
                throw new InvalidOperationException("An existing startup entry has a different command.");
            return value;
        }
    }

    private static void SetRun(string value)
    {
        using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey))
        {
            if (value == null) key.DeleteValue(StartupName, false);
            else key.SetValue(StartupName, value);
        }
    }

    private static void StopRunning()
    {
        if (File.Exists(Program))
        {
            int session = Process.GetCurrentProcess().SessionId;
            using (Process control = StartProgram("--stop"))
                if (!control.WaitForExit(3000) || control.ExitCode != 0)
                    throw new InvalidOperationException("Folder Paste could not be stopped.");
            foreach (Process candidate in Process.GetProcessesByName("FolderPaste"))
            {
                using (candidate)
                {
                    string path;
                    try
                    {
                        if (candidate.HasExited || candidate.SessionId != session)
                            continue;
                        path = candidate.MainModule.FileName;
                    }
                    catch (InvalidOperationException) { continue; }
                    catch (System.ComponentModel.Win32Exception) { continue; }
                    if (String.Equals(path, Program, StringComparison.OrdinalIgnoreCase) &&
                        !candidate.WaitForExit(3000))
                        throw new InvalidOperationException("Folder Paste is still stopping. Try again in a moment.");
                }
            }
        }
    }

    private static void StartAndCheck()
    {
        using (Process worker = StartProgram(""))
        {
            for (int attempt = 0; attempt < 40; attempt++)
            {
                EventWaitHandle ready;
                if (EventWaitHandle.TryOpenExisting(@"Local\FolderPaste.JerryGong.Ready", out ready))
                    using (ready) { if (ready.WaitOne(0)) return; }
                if (worker.HasExited)
                    break;
                Thread.Sleep(100);
            }
        }
        throw new InvalidOperationException("Folder Paste could not start in this Windows session.");
    }

    private static Process StartProgram(string arguments)
    {
        return Process.Start(new ProcessStartInfo(Program, arguments) { UseShellExecute = false, CreateNoWindow = true });
    }

    private static string Quote(string value) { return "\"" + value + "\""; }
    private static string Command(int index) { return Quote(Program) + " --save-text " + Quote(Targets[index]); }
    private static void RefreshExplorer() { SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero); }

    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);
}
