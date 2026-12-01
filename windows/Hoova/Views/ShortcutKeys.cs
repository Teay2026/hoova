using System.Globalization;
using System.Runtime.InteropServices;
using Hoova.Gesture;
using Windows.System;

namespace Hoova.Views;

/// <summary>
/// The names of the keys of a shortcut, in the order of Windows (Win, Ctrl, Alt, Shift, the key), as Windows names the keys
/// of this keyboard (« Espace », « Maj » on a French one): Hoova has no names of its own for them, only « Win ».
/// </summary>
internal static unsafe partial class ShortcutKeys
{
    private const uint MAPVK_VK_TO_VSC_EX = 4;

    public static IEnumerable<string> Names(ShortcutModifiers modifiers, ushort? key)
    {
        if (modifiers.HasFlag(ShortcutModifiers.Windows))
        {
            yield return "Win";
        }

        if (modifiers.HasFlag(ShortcutModifiers.Control))
        {
            yield return Name(0x11); // VK_CONTROL
        }

        if (modifiers.HasFlag(ShortcutModifiers.Alt))
        {
            yield return Name(0x12); // VK_MENU
        }

        if (modifiers.HasFlag(ShortcutModifiers.Shift))
        {
            yield return Name(0x10); // VK_SHIFT
        }

        if (key is { } code)
        {
            yield return Name(code);
        }
    }

    /// <summary>The modifier that a key is, if it is one.</summary>
    public static ShortcutModifiers? Modifier(VirtualKey key) => key switch
    {
        VirtualKey.Control or VirtualKey.LeftControl or VirtualKey.RightControl => ShortcutModifiers.Control,
        VirtualKey.Menu or VirtualKey.LeftMenu or VirtualKey.RightMenu => ShortcutModifiers.Alt,
        VirtualKey.Shift or VirtualKey.LeftShift or VirtualKey.RightShift => ShortcutModifiers.Shift,
        VirtualKey.LeftWindows or VirtualKey.RightWindows => ShortcutModifiers.Windows,
        _ => null,
    };

    /// <summary>A key as Windows names it on this keyboard, with a capital on the first letter only; letters and digits as they are.</summary>
    public static string Name(ushort key)
    {
        if (key is >= 0x41 and <= 0x5A or >= 0x30 and <= 0x39)
        {
            return ((char)key).ToString();
        }

        uint scan = MapVirtualKey(key, MAPVK_VK_TO_VSC_EX);
        if (scan != 0)
        {
            int position = (int)((scan & 0xFF) << 16);
            if ((scan & 0xFF00) is 0xE000 or 0xE100)
            {
                position |= 1 << 24; // an extended key: the arrows, Insert, Delete, Home, End, Page up and down
            }

            char* buffer = stackalloc char[64];
            int length = GetKeyNameText(position, buffer, 64);
            if (length > 0)
            {
                string name = new(buffer, 0, length);
                return name.Length == 1
                    ? name.ToUpper(CultureInfo.CurrentCulture)
                    : char.ToUpper(name[0], CultureInfo.CurrentCulture) + name[1..].ToLower(CultureInfo.CurrentCulture);
            }
        }

        return $"#{key}";
    }

    [LibraryImport("user32.dll", EntryPoint = "MapVirtualKeyW")]
    private static partial uint MapVirtualKey(uint code, uint type);

    [LibraryImport("user32.dll", EntryPoint = "GetKeyNameTextW")]
    private static partial int GetKeyNameText(int position, char* buffer, int size);
}
