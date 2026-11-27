using System;
using System.Collections.Concurrent;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Folder Paste")]
[assembly: AssemblyCompany("Jerry Gong")]
[assembly: AssemblyProduct("Folder Paste")]
[assembly: AssemblyVersion("1.0.0.0")]

internal static class Program
{
    internal const string StopSignal = @"Local\FolderPaste.JerryGong.Stop";
    internal const string ReadySignal = @"Local\FolderPaste.JerryGong.Ready";
    private const string InstanceName = @"Local\FolderPaste.JerryGong.Instance";
    private static readonly BlockingCollection<PasteRequest> Requests = new BlockingCollection<PasteRequest>(16);
    private static readonly KeyboardHook Hook = OnKey;
    private static IntPtr installed;
    private static bool vDown;

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--stop")
        {
            EventWaitHandle signal;
            if (EventWaitHandle.TryOpenExisting(StopSignal, out signal))
                using (signal) { signal.Set(); }
            return 0;
        }
        if (args.Length == 1 && args[0] == "--status")
        {
            EventWaitHandle signal;
            if (!EventWaitHandle.TryOpenExisting(ReadySignal, out signal))
                return 1;
            using (signal) { return signal.WaitOne(0) ? 0 : 1; }
        }
        if (args.Length == 2 && args[0] == "--save-text" && args[1].EndsWith("|", StringComparison.Ordinal))
        {
            try
            {
                string folder = args[1].Substring(0, args[1].Length - 1);
                if (!Directory.Exists(folder))
                    throw new DirectoryNotFoundException();
                ClipboardFiles.SaveClipboard(folder, true);
                return 0;
            }
            catch (Exception)
            {
                ShowError();
                return 1;
            }
        }
        if (args.Length != 0)
            return 2;

        bool ownsInstance;
        using (var singleton = new Mutex(true, InstanceName, out ownsInstance))
        {
            if (!ownsInstance)
                return 0;
            try { return Listen(); }
            finally { singleton.ReleaseMutex(); }
        }
    }

    private static int Listen()
    {
        using (var stop = new EventWaitHandle(false, EventResetMode.ManualReset, StopSignal))
        using (var ready = new EventWaitHandle(false, EventResetMode.ManualReset, ReadySignal))
        using (var pump = new System.Windows.Forms.Timer())
        {
            var worker = new Thread(Work) { IsBackground = true, Name = "Folder Paste file writer" };
            worker.SetApartmentState(ApartmentState.STA);
            worker.Start();
            installed = SetWindowsHookEx(13, Hook, GetModuleHandle(null), 0);
            if (installed == IntPtr.Zero)
                return 1;
            pump.Interval = 200;
            pump.Tick += delegate { if (stop.WaitOne(0)) Application.ExitThread(); };
            pump.Start();
            ready.Set();
            try { Application.Run(); }
            finally
            {
                ready.Reset();
                UnhookWindowsHookEx(installed);
                Requests.CompleteAdding();
            }
        }
        return 0;
    }

    private static IntPtr OnKey(int code, IntPtr message, IntPtr data)
    {
        if (code == 0 && Marshal.ReadInt32(data) == 0x56)
        {
            try
            {
                int kind = message.ToInt32();
                if (kind == 0x101 || kind == 0x105)
                    vDown = false;
                else if ((kind == 0x100 || kind == 0x104) && !vDown)
                {
                    vDown = true;
                    if (Down(0x11) && !Down(0x10) && !Down(0x12) && !Down(0x5b) && !Down(0x5c))
                    {
                        ExplorerFolder folder = ExplorerFolder.FindFocusedView();
                        if (folder != null)
                            Requests.TryAdd(new PasteRequest(folder, GetClipboardSequenceNumber()), 0);
                    }
                }
            }
            catch (InvalidOperationException) { }
        }

        // Native paste always receives the original keyboard event.
        return CallNextHookEx(installed, code, message, data);
    }

    private static void Work()
    {
        foreach (PasteRequest request in Requests.GetConsumingEnumerable())
        {
            bool saving = false;
            try
            {
                if (!request.Folder.StillFocused() || !ClipboardFiles.CanPasteAsFile() ||
                    !request.Folder.IsFileListFocus())
                    continue;
                string path = request.Folder.PathForActiveTab();
                if (path == null || !request.Folder.StillFocused() ||
                    GetClipboardSequenceNumber() != request.ClipboardSequence || !ClipboardFiles.CanPasteAsFile())
                    continue;
                saving = true;
                ClipboardFiles.SaveClipboard(path, false, request.ClipboardSequence);
            }
            catch (Exception)
            {
                if (saving)
                    ShowError();
            }
        }
    }

    private static void ShowError()
    {
        MessageBox.Show("Folder Paste could not save this item. Check that the folder is writable and try again.",
            "Folder Paste", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    private static bool Down(int key) { return (GetAsyncKeyState(key) & 0x8000) != 0; }

    private sealed class PasteRequest
    {
        internal readonly ExplorerFolder Folder;
        internal readonly uint ClipboardSequence;
        internal PasteRequest(ExplorerFolder folder, uint sequence)
        {
            Folder = folder;
            ClipboardSequence = sequence;
        }
    }

    private delegate IntPtr KeyboardHook(int code, IntPtr message, IntPtr data);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int id, KeyboardHook callback, IntPtr module, uint thread);
    [DllImport("user32.dll")]
    private static extern bool UnhookWindowsHookEx(IntPtr handle);
    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr handle, int code, IntPtr message, IntPtr data);
    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")]
    private static extern uint GetClipboardSequenceNumber();
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string name);
}
