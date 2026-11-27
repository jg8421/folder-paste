using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

internal static class ClipboardFiles
{
    private static readonly uint[] FileFormats = { 15, Format("Shell IDList Array"),
        Format("FileGroupDescriptor"), Format("FileGroupDescriptorW"), Format("FileContents"),
        Format("FileName"), Format("FileNameW") };
    private static readonly uint PngFormat = Format("PNG");

    internal static bool CanPasteAsFile()
    {
        foreach (uint format in FileFormats)
            if (format != 0 && IsClipboardFormatAvailable(format))
                return false;
        return IsClipboardFormatAvailable(13) || IsClipboardFormatAvailable(PngFormat) ||
            IsClipboardFormatAvailable(2) || IsClipboardFormatAvailable(8) || IsClipboardFormatAvailable(17);
    }

    internal static void SaveClipboard(string folder, bool textOnly, uint? expectedSequence = null)
    {
        using (Snapshot data = Capture(textOnly, expectedSequence))
        {
            if (!String.IsNullOrEmpty(data.Text))
            {
                Save(folder, "Clipboard", ".txt", delegate(Stream stream)
                {
                    using (var writer = new StreamWriter(stream, new UTF8Encoding(false, true), 4096, true))
                        writer.Write(data.Text);
                });
            }
            else if (textOnly)
                MessageBox.Show("No text on the clipboard.", "Folder Paste", MessageBoxButtons.OK, MessageBoxIcon.Information);
            else if (data.Png != null)
                Save(folder, "Screenshot", ".png", delegate(Stream stream) { stream.Write(data.Png, 0, data.Png.Length); });
            else if (data.Bitmap != null)
                Save(folder, "Screenshot", ".png", delegate(Stream stream) { data.Bitmap.Save(stream, ImageFormat.Png); });
        }
    }

    private static Snapshot Capture(bool textOnly, uint? expectedSequence)
    {
        for (int retry = 0; retry < 5; retry++)
        {
            if (OpenClipboard(IntPtr.Zero))
            {
                try
                {
                    if ((expectedSequence.HasValue && expectedSequence.Value != GetClipboardSequenceNumber()) ||
                        (!textOnly && !CanPasteAsFile()))
                        return new Snapshot();
                    string text = ReadText();
                    if (!String.IsNullOrEmpty(text) || textOnly)
                        return new Snapshot { Text = text };

                    byte[] png = ReadPng();
                    if (png != null)
                        return new Snapshot { Png = png };
                    IntPtr bitmap = GetClipboardData(2);
                    if (bitmap != IntPtr.Zero)
                        return new Snapshot { Bitmap = Image.FromHbitmap(bitmap) };
                    return new Snapshot();
                }
                finally { CloseClipboard(); }
            }
            Thread.Sleep(20);
        }
        throw new IOException("The clipboard is busy.");
    }

    private static string ReadText()
    {
        if (!IsClipboardFormatAvailable(13))
            return null;
        IntPtr memory = GetClipboardData(13);
        ulong size = GlobalSize(memory).ToUInt64();
        if (size < 2 || size > Int32.MaxValue)
            return null;
        IntPtr address = GlobalLock(memory);
        if (address == IntPtr.Zero)
            return null;
        try
        {
            for (int i = 0; i < (int)size - 1; i += 2)
                if (Marshal.ReadInt16(address, i) == 0)
                    return Marshal.PtrToStringUni(address, i / 2);
            return null;
        }
        finally { GlobalUnlock(memory); }
    }

    private static byte[] ReadPng()
    {
        if (PngFormat == 0 || !IsClipboardFormatAvailable(PngFormat))
            return null;
        IntPtr memory = GetClipboardData(PngFormat);
        ulong size = GlobalSize(memory).ToUInt64();
        if (size < 8 || size > Int32.MaxValue)
            return null;
        IntPtr address = GlobalLock(memory);
        if (address == IntPtr.Zero)
            return null;
        byte[] bytes;
        try
        {
            if (Marshal.ReadInt64(address) != 0x0a1a0a0d474e5089L)
                return null;
            bytes = new byte[(int)size];
            Marshal.Copy(address, bytes, 0, bytes.Length);
        }
        finally { GlobalUnlock(memory); }

        // The global allocation may contain unused bytes after the IEND chunk.
        for (int offset = 8; offset <= bytes.Length - 12;)
        {
            long length = ((long)bytes[offset] << 24) | ((long)bytes[offset + 1] << 16) |
                ((long)bytes[offset + 2] << 8) | bytes[offset + 3];
            long next = offset + 12L + length;
            if (next > bytes.Length)
                return null;
            if (length == 0 && bytes[offset + 4] == 'I' && bytes[offset + 5] == 'E' &&
                bytes[offset + 6] == 'N' && bytes[offset + 7] == 'D')
            {
                Array.Resize(ref bytes, (int)next);
                return bytes;
            }
            offset = (int)next;
        }
        return null;
    }

    private sealed class Snapshot : IDisposable
    {
        internal string Text;
        internal byte[] Png;
        internal Image Bitmap;

        public void Dispose()
        {
            if (Bitmap != null)
                Bitmap.Dispose();
        }
    }

    private static void Save(string folder, string prefix, string extension, Action<Stream> write)
    {
        string stem = prefix + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
        string temporary = Path.Combine(folder, ".folder-paste-" + Guid.NewGuid().ToString("N") + ".tmp");
        bool temporaryCreated = false;
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                temporaryCreated = true;
                write(stream);
            }
            for (int index = 0; ; index++)
            {
                string suffix = index == 0 ? "" : "_" + index.ToString(CultureInfo.InvariantCulture);
                string target = Path.Combine(folder, stem + suffix + extension);
                try
                {
                    File.Move(temporary, target);
                    return;
                }
                catch (IOException error)
                {
                    int code = error.HResult & 0xffff;
                    if (code != 80 && code != 183 && !File.Exists(target) && !Directory.Exists(target))
                        throw;
                }
            }
        }
        finally
        {
            if (temporaryCreated && File.Exists(temporary))
            {
                try { File.Delete(temporary); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }

    private static uint Format(string name) { return RegisterClipboardFormat(name); }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterClipboardFormat(string name);
    [DllImport("user32.dll")]
    private static extern bool IsClipboardFormatAvailable(uint format);
    [DllImport("user32.dll")]
    private static extern bool OpenClipboard(IntPtr owner);
    [DllImport("user32.dll")]
    private static extern bool CloseClipboard();
    [DllImport("user32.dll")]
    private static extern IntPtr GetClipboardData(uint format);
    [DllImport("user32.dll")]
    private static extern uint GetClipboardSequenceNumber();
    [DllImport("kernel32.dll")]
    private static extern UIntPtr GlobalSize(IntPtr memory);
    [DllImport("kernel32.dll")]
    private static extern IntPtr GlobalLock(IntPtr memory);
    [DllImport("kernel32.dll")]
    private static extern bool GlobalUnlock(IntPtr memory);
}
