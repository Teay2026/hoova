using System.Diagnostics;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.System.Memory;
using Windows.Win32.UI.Input.KeyboardAndMouse;

namespace Hoova.Reading;

/// <summary>
/// The Ctrl+C fallback, like SelectionCopier.swift on the Mac: copies the selection of the app in front, waits for
/// the clipboard to change (300 ms at most), then for the text (300 ms more: Chrome empties the clipboard first),
/// keeps 1 to 500 characters, and puts the clipboard back as it was, every format. When the clipboard holds
/// something that could not be put back, nothing is copied: the user's clipboard always comes back intact. What the app
/// marks as sensitive (a password manager's copy) is never used.
/// Hoova's keys are typed by software, so its own raw-input watcher ignores them.
/// </summary>
internal static unsafe class ClipboardCopier
{
    private const uint CF_BITMAP = 2;
    private const uint CF_METAFILEPICT = 3;
    private const uint CF_DIB = 8;
    private const uint CF_PALETTE = 9;
    private const uint CF_UNICODETEXT = 13;
    private const uint CF_ENHMETAFILE = 14;
    private const uint CF_DIBV5 = 17;
    private const uint CF_OWNERDISPLAY = 0x0080;
    private const uint CF_DSPBITMAP = 0x0082;
    private const uint CF_DSPMETAFILEPICT = 0x0083;
    private const uint CF_DSPENHMETAFILE = 0x008E;
    private const long MaxSavedBytes = 64L * 1024 * 1024;

    private static readonly TimeSpan Wait = TimeSpan.FromMilliseconds(300);
    private static readonly uint s_historyFormat = PInvoke.RegisterClipboardFormat("CanIncludeInClipboardHistory");
    private static readonly uint s_cloudFormat = PInvoke.RegisterClipboardFormat("CanUploadToCloudClipboard");

    // How password managers mark what they copy: kept out of clipboard viewers and monitors.
    private static readonly uint s_excludeFormat = PInvoke.RegisterClipboardFormat("ExcludeClipboardContentFromMonitorProcessing");
    private static readonly uint s_viewerIgnoreFormat = PInvoke.RegisterClipboardFormat("Clipboard Viewer Ignore");

    /// <summary>The copied selection, or null when nothing was copied, or more than 500 characters.</summary>
    /// <param name="owner">A window of Hoova's on a thread that handles its messages: the clipboard needs one.</param>
    public static string? CopySelection(HWND owner)
    {
        long start = Stopwatch.GetTimestamp();
        if (Save(owner) is not { } saved)
        {
            Debug.WriteLine("Ctrl+C: the clipboard could not be saved whole, so nothing is copied");
            return null;
        }

        uint before = PInvoke.GetClipboardSequenceNumber();
        PressCtrlC();

        // Without a selection nothing changes: no need to wait more than 300 ms.
        while (PInvoke.GetClipboardSequenceNumber() == before && Stopwatch.GetElapsedTime(start) < Wait)
        {
            Thread.Sleep(5);
        }

        if (PInvoke.GetClipboardSequenceNumber() == before)
        {
            Debug.WriteLine($"Ctrl+C: nothing copied in {Stopwatch.GetElapsedTime(start).TotalMilliseconds:F0} ms");
            return null;
        }

        string writer = Writer();

        // Chrome and Electron apps empty the clipboard first, then write a little later.
        string? copied = null;
        long written = Stopwatch.GetTimestamp();
        while (Stopwatch.GetElapsedTime(written) < Wait)
        {
            copied = ReadText(owner);
            if (!string.IsNullOrWhiteSpace(copied))
            {
                break;
            }

            Thread.Sleep(10);
        }

        bool sensitive = IsMarkedSensitive(owner);
        Restore(owner, saved);
        copied = copied?.Trim();

        // A copy is new text. The clipboard can change without the app copying anything, and Hoova must never explain
        // what the user had copied before.
        bool already = copied is not null && SavedText(saved)?.Trim() == copied;
        string what = sensitive ? "marked sensitive by the app: not used"
            : already ? "that were in the clipboard already: not a copy"
            : "copied";
        Debug.WriteLine(
            $"Ctrl+C: {copied?.Length ?? 0} characters {what} in {Stopwatch.GetElapsedTime(start).TotalMilliseconds:F0} ms, written by {writer}");
        return !sensitive && !already && copied is { Length: >= 1 and <= 500 } ? copied : null;
    }

    /// <summary>
    /// Whether the app marked what it copied as sensitive. A password manager does, and its Ctrl+C copies a password
    /// (KeePass): Hoova must neither show it on the card nor send it to a provider (30 November). Unsure, it says yes.
    /// </summary>
    private static bool IsMarkedSensitive(HWND owner)
    {
        if (PInvoke.IsClipboardFormatAvailable(s_excludeFormat) || PInvoke.IsClipboardFormatAvailable(s_viewerIgnoreFormat))
        {
            return true;
        }

        if (!Open(owner))
        {
            return true;
        }

        try
        {
            return IsZero(s_historyFormat) || IsZero(s_cloudFormat);
        }
        finally
        {
            PInvoke.CloseClipboard();
        }
    }

    /// <summary>Whether the clipboard, open, holds this format with a number set to 0: "not in the history", "not in the cloud".</summary>
    private static bool IsZero(uint format)
    {
        if (!PInvoke.IsClipboardFormatAvailable(format))
        {
            return false;
        }

        HANDLE handle = PInvoke.GetClipboardData(format);
        if (handle.Value is null)
        {
            return false;
        }

        var memory = new HGLOBAL(handle.Value);
        if (PInvoke.GlobalSize(memory) < sizeof(uint))
        {
            return false;
        }

        void* data = PInvoke.GlobalLock(memory);
        if (data is null)
        {
            return false;
        }

        try
        {
            return *(uint*)data == 0;
        }
        finally
        {
            PInvoke.GlobalUnlock(memory);
        }
    }

    /// <summary>The text the clipboard held before the copy, if any.</summary>
    private static string? SavedText(List<Saved> saved)
    {
        Saved? text = saved.Find(item => item.Format == CF_UNICODETEXT);
        return text is null ? null : System.Text.Encoding.Unicode.GetString(text.Data).TrimEnd('\0');
    }

    /// <summary>Who wrote the clipboard, for the log: the app in front, or another one by its process name.</summary>
    private static string Writer()
    {
        HWND clipboard = PInvoke.GetClipboardOwner();
        if (clipboard.Value is null)
        {
            return "no window";
        }

        uint process;
        PInvoke.GetWindowThreadProcessId(clipboard, &process);
        uint front;
        PInvoke.GetWindowThreadProcessId(PInvoke.GetForegroundWindow(), &front);
        if (process == front)
        {
            return "the app in front";
        }

        try
        {
            return $"another app ({Process.GetProcessById((int)process).ProcessName})";
        }
        catch (ArgumentException)
        {
            return "another app";
        }
    }

    /// <summary>Every format of the clipboard, or null when one of them could not be put back.</summary>
    private static List<Saved>? Save(HWND owner)
    {
        if (!Open(owner))
        {
            return null;
        }

        try
        {
            var formats = new List<uint>();
            for (uint format = PInvoke.EnumClipboardFormats(0); format != 0; format = PInvoke.EnumClipboardFormats(format))
            {
                formats.Add(format);
            }

            bool hasDib = formats.Contains(CF_DIB) || formats.Contains(CF_DIBV5);
            var saved = new List<Saved>();
            long total = 0;
            foreach (uint format in formats)
            {
                // Windows rebuilds these from the formats kept: a bitmap and a palette from a DIB, an old metafile
                // from an enhanced one.
                if ((format is CF_BITMAP or CF_PALETTE && hasDib) || (format == CF_METAFILEPICT && formats.Contains(CF_ENHMETAFILE)))
                {
                    continue;
                }

                if (format is CF_BITMAP or CF_PALETTE or CF_METAFILEPICT or CF_OWNERDISPLAY
                    or CF_DSPBITMAP or CF_DSPMETAFILEPICT or CF_DSPENHMETAFILE)
                {
                    return null; // a handle Hoova cannot copy: do not touch this clipboard
                }

                HANDLE handle = PInvoke.GetClipboardData(format);
                if (handle.Value is null)
                {
                    continue; // nothing to put back: its owner is gone
                }

                byte[]? data = format == CF_ENHMETAFILE ? MetafileBytes(handle) : MemoryBytes(handle);
                if (data is null)
                {
                    return null;
                }

                total += data.Length;
                if (total > MaxSavedBytes)
                {
                    return null;
                }

                saved.Add(new Saved(format, data));
            }

            return saved;
        }
        finally
        {
            PInvoke.CloseClipboard();
        }
    }

    private static void Restore(HWND owner, List<Saved> saved)
    {
        if (!Open(owner))
        {
            Debug.WriteLine("Ctrl+C: the clipboard could not be put back");
            return;
        }

        try
        {
            PInvoke.EmptyClipboard();
            if (saved.Count == 0)
            {
                return;
            }

            foreach (Saved item in saved)
            {
                if (item.Format == CF_ENHMETAFILE)
                {
                    fixed (byte* bytes = item.Data)
                    {
                        HENHMETAFILE metafile = PInvoke.SetEnhMetaFileBits((uint)item.Data.Length, bytes);
                        if (metafile.Value is not null && PInvoke.SetClipboardData(item.Format, new HANDLE(metafile.Value)).Value is null)
                        {
                            PInvoke.DeleteEnhMetaFile(metafile);
                        }
                    }
                }
                else
                {
                    SetBlock(item.Format, item.Data);
                }
            }

            // This content was the user's already: keep it out of the clipboard history and the cloud this time.
            SetBlock(s_historyFormat, BitConverter.GetBytes(0));
            SetBlock(s_cloudFormat, BitConverter.GetBytes(0));
        }
        finally
        {
            PInvoke.CloseClipboard();
        }
    }

    private static string? ReadText(HWND owner)
    {
        if (!Open(owner))
        {
            return null;
        }

        try
        {
            HANDLE handle = PInvoke.GetClipboardData(CF_UNICODETEXT);
            if (handle.Value is null)
            {
                return null;
            }

            var memory = new HGLOBAL(handle.Value);
            var text = (char*)PInvoke.GlobalLock(memory);
            if (text is null)
            {
                return null;
            }

            try
            {
                int maxLength = (int)Math.Min((long)(PInvoke.GlobalSize(memory) / sizeof(char)), int.MaxValue);
                return new string(text, 0, new ReadOnlySpan<char>(text, maxLength).IndexOf('\0') is int end and >= 0 ? end : maxLength);
            }
            finally
            {
                PInvoke.GlobalUnlock(memory);
            }
        }
        finally
        {
            PInvoke.CloseClipboard();
        }
    }

    private static byte[]? MemoryBytes(HANDLE handle)
    {
        var memory = new HGLOBAL(handle.Value);
        nuint size = PInvoke.GlobalSize(memory);
        void* data = PInvoke.GlobalLock(memory);
        if (data is null || size > MaxSavedBytes)
        {
            if (data is not null)
            {
                PInvoke.GlobalUnlock(memory);
            }

            return null;
        }

        try
        {
            return new ReadOnlySpan<byte>(data, (int)size).ToArray();
        }
        finally
        {
            PInvoke.GlobalUnlock(memory);
        }
    }

    private static byte[]? MetafileBytes(HANDLE handle)
    {
        var metafile = new HENHMETAFILE(handle.Value);
        uint size = PInvoke.GetEnhMetaFileBits(metafile, 0, null);
        if (size == 0 || size > MaxSavedBytes)
        {
            return null;
        }

        var data = new byte[size];
        fixed (byte* bytes = data)
        {
            return PInvoke.GetEnhMetaFileBits(metafile, size, bytes) == size ? data : null;
        }
    }

    private static void SetBlock(uint format, byte[] data)
    {
        HGLOBAL memory = PInvoke.GlobalAlloc(GLOBAL_ALLOC_FLAGS.GMEM_MOVEABLE, (nuint)Math.Max(1, data.Length));
        if (memory.Value is null)
        {
            return;
        }

        void* target = PInvoke.GlobalLock(memory);
        if (target is null)
        {
            PInvoke.GlobalFree(memory);
            return;
        }

        data.CopyTo(new Span<byte>(target, data.Length));
        PInvoke.GlobalUnlock(memory);
        if (PInvoke.SetClipboardData(format, new HANDLE(memory.Value)).Value is null)
        {
            PInvoke.GlobalFree(memory); // the clipboard did not take it
        }
    }

    private static bool Open(HWND owner)
    {
        for (int attempt = 0; attempt < 10; attempt++)
        {
            if (PInvoke.OpenClipboard(owner))
            {
                return true;
            }

            Thread.Sleep(10); // another app has it open
        }

        return false;
    }

    private static void PressCtrlC()
    {
        const ushort VK_CONTROL = 0x11;
        const ushort VK_C = 0x43; // the C key, wherever the layout puts it
        Span<INPUT> inputs = stackalloc INPUT[4];
        SetKey(ref inputs[0], VK_CONTROL, up: false);
        SetKey(ref inputs[1], VK_C, up: false);
        SetKey(ref inputs[2], VK_C, up: true);
        SetKey(ref inputs[3], VK_CONTROL, up: true);
        PInvoke.SendInput(inputs, sizeof(INPUT));
    }

    private static void SetKey(ref INPUT input, ushort key, bool up)
    {
        input.type = INPUT_TYPE.INPUT_KEYBOARD;
        input.Anonymous.ki.wVk = (VIRTUAL_KEY)key;
        input.Anonymous.ki.wScan = (ushort)PInvoke.MapVirtualKey(key, MAP_VIRTUAL_KEY_TYPE.MAPVK_VK_TO_VSC);
        input.Anonymous.ki.dwFlags = up ? KEYBD_EVENT_FLAGS.KEYEVENTF_KEYUP : 0;
    }

    private sealed record Saved(uint Format, byte[] Data);
}
