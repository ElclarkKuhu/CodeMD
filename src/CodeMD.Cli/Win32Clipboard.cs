using System.Runtime.InteropServices;

namespace CodeMD.Cli;

internal static partial class Win32Clipboard
{
    private const uint CfUnicodeText = 13;
    private const uint GmemMoveable = 0x0002;

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool OpenClipboard(nint hWndNewOwner);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseClipboard();

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool EmptyClipboard();

    [LibraryImport("user32.dll", SetLastError = true)]
    private static partial nint SetClipboardData(uint uFormat, nint hMem);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial nint GlobalAlloc(uint uFlags, nuint dwBytes);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial nint GlobalLock(nint hMem);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GlobalUnlock(nint hMem);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial nint GlobalFree(nint hMem);

    public static bool TrySetText(string text, out string? error)
    {
        error = null;
        if (!OperatingSystem.IsWindows())
        {
            error = "Clipboard copy is only supported on Windows.";
            return false;
        }

        // Retry briefly if another app (e.g. clipboard history) holds the clipboard lock
        bool opened = false;
        for (int attempt = 0; attempt < 10; attempt++)
        {
            if (OpenClipboard(nint.Zero))
            {
                opened = true;
                break;
            }
            Thread.Sleep(15);
        }

        if (!opened)
        {
            error = "Failed to open Windows clipboard (locked by another process).";
            return false;
        }

        nint hGlobal = nint.Zero;
        try
        {
            EmptyClipboard();
            int byteCount = (text.Length + 1) * 2;
            hGlobal = GlobalAlloc(GmemMoveable, (nuint)byteCount);
            if (hGlobal == nint.Zero)
            {
                error = "GlobalAlloc failed while allocating clipboard memory.";
                return false;
            }

            nint ptr = GlobalLock(hGlobal);
            if (ptr == nint.Zero)
            {
                error = "GlobalLock failed.";
                return false;
            }

            try
            {
                Marshal.Copy(text.ToCharArray(), 0, ptr, text.Length);
                Marshal.WriteInt16(ptr, text.Length * 2, 0); // NUL terminator
            }
            finally
            {
                GlobalUnlock(hGlobal);
            }

            if (SetClipboardData(CfUnicodeText, hGlobal) == nint.Zero)
            {
                error = "SetClipboardData failed.";
                return false;
            }

            // Ownership transferred to the OS on success
            hGlobal = nint.Zero;
            return true;
        }
        finally
        {
            if (hGlobal != nint.Zero)
                GlobalFree(hGlobal);
            CloseClipboard();
        }
    }
}
