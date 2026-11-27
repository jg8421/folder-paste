using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;

internal sealed class ExplorerFolder
{
    private const uint InMenuOrMove = 0x1e;
    internal IntPtr Window;
    internal IntPtr Focus;
    internal IntPtr Tab;

    internal static ExplorerFolder FindFocusedView()
    {
        IntPtr window = GetForegroundWindow();
        if (ClassOf(window) != "CabinetWClass")
            return null;
        GuiThreadInfo info = new GuiThreadInfo();
        info.Size = Marshal.SizeOf(typeof(GuiThreadInfo));
        if (!GetGUIThreadInfo(0, ref info) || (info.Flags & InMenuOrMove) != 0 ||
            info.Focus == IntPtr.Zero || !IsChild(window, info.Focus))
            return null;

        bool folderView = false;
        IntPtr tab = IntPtr.Zero;
        for (IntPtr p = info.Focus; p != IntPtr.Zero && p != window; p = GetParent(p))
        {
            string name = ClassOf(p);
            if (name.Equals("Edit", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("RichEdit", StringComparison.OrdinalIgnoreCase))
                return null;
            if (name == "SHELLDLL_DefView")
                folderView = true;
            if (name == "ShellTabWindowClass")
                tab = p;
        }

        return folderView ? new ExplorerFolder { Window = window, Focus = info.Focus, Tab = tab } : null;
    }

    internal bool StillFocused()
    {
        ExplorerFolder current = FindFocusedView();
        return current != null && current.Window == Window && current.Focus == Focus && current.Tab == Tab;
    }

    internal bool IsFileListFocus()
    {
        AutomationElement element = AutomationElement.FocusedElement;
        bool inItems = false;
        for (int depth = 0; element != null && depth < 12; depth++)
        {
            var current = element.Current;
            if (current.ControlType == ControlType.Edit || current.ControlType == ControlType.ComboBox ||
                current.ControlType == ControlType.Tree || current.ControlType == ControlType.TreeItem ||
                current.ControlType == ControlType.Document || current.ControlType == ControlType.ToolBar)
                return false;

            if (current.ControlType == ControlType.List || current.ControlType == ControlType.DataGrid ||
                current.ControlType == ControlType.ListItem || current.ControlType == ControlType.DataItem)
                inItems = true;
            if (current.NativeWindowHandle == Window.ToInt64())
                break;
            element = TreeWalker.RawViewWalker.GetParent(element);
        }
        return inItems;
    }

    internal string PathForActiveTab()
    {
        Type shellType = Type.GetTypeFromProgID("Shell.Application");
        if (shellType == null)
            return null;
        dynamic shell = Activator.CreateInstance(shellType);
        dynamic windows = shell.Windows();
        for (int index = 0, count = (int)windows.Count; index < count; index++)
        {
            try
            {
                dynamic item = windows.Item(index);
                if (item == null || (long)item.HWND != Window.ToInt64())
                    continue;

                IntPtr browser = BrowserWindow((object)item);
                if (Tab != IntPtr.Zero ? browser != Tab : (browser != Window && browser != IntPtr.Zero))
                    continue;

                string path = (string)item.Document.Folder.Self.Path;
                if (!String.IsNullOrEmpty(path) && Path.IsPathRooted(path) && Directory.Exists(path))
                    return path;
            }
            catch (COMException) { }
            catch (Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { }
        }
        return null;
    }

    private static IntPtr BrowserWindow(object item)
    {
        var provider = item as ServiceProvider;
        if (provider == null)
            return IntPtr.Zero;
        Guid service = new Guid("4C96BE40-915C-11CF-99D3-00AA004AE837");
        Guid browser = new Guid("000214E2-0000-0000-C000-000000000046");
        IntPtr address;
        if (provider.QueryService(ref service, ref browser, out address) != 0 || address == IntPtr.Zero)
            return IntPtr.Zero;
        try
        {
            var window = Marshal.GetTypedObjectForIUnknown(address, typeof(OleWindow)) as OleWindow;
            IntPtr handle;
            return window != null && window.GetWindow(out handle) == 0 ? handle : IntPtr.Zero;
        }
        finally { Marshal.Release(address); }
    }

    private static string ClassOf(IntPtr window)
    {
        if (window == IntPtr.Zero)
            return "";
        var buffer = new StringBuilder(120);
        GetClassName(window, buffer, buffer.Capacity);
        return buffer.ToString();
    }

    [ComImport, Guid("6D5140C1-7436-11CE-8034-00AA006009FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ServiceProvider
    {
        [PreserveSig] int QueryService(ref Guid service, ref Guid iid, out IntPtr result);
    }

    [ComImport, Guid("00000114-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface OleWindow
    {
        [PreserveSig] int GetWindow(out IntPtr result);
        [PreserveSig] int ContextSensitiveHelp(int enterMode);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GuiThreadInfo
    {
        internal int Size;
        internal uint Flags;
        internal IntPtr Active, Focus, Capture, MenuOwner, MoveSize, Caret;
        internal int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]
    private static extern IntPtr GetParent(IntPtr window);
    [DllImport("user32.dll")]
    private static extern bool IsChild(IntPtr parent, IntPtr child);
    [DllImport("user32.dll")]
    private static extern bool GetGUIThreadInfo(uint thread, ref GuiThreadInfo info);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr window, StringBuilder output, int size);
}
