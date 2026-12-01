namespace Hoova.Gesture;

/// <summary>
/// The key of the double tap (TriggerKey in Preferences.swift), with the keys of Windows: either Ctrl, only the left or
/// the right one (PowerToys' Find My Mouse takes the double left Ctrl), or Shift.
/// </summary>
internal enum TriggerKey
{
    Control,
    LeftControl,
    RightControl,
    Shift,
}

/// <summary>The modifiers of a shortcut, with the values of RegisterHotKey (MOD_ALT, MOD_CONTROL, MOD_SHIFT, MOD_WIN).</summary>
[Flags]
internal enum ShortcutModifiers
{
    None = 0,
    Alt = 0x1,
    Control = 0x2,
    Shift = 0x4,
    Windows = 0x8,
}

/// <summary>A classic shortcut, besides the double tap (KeyboardShortcuts on the Mac): modifiers and a key.</summary>
/// <param name="Key">A virtual-key code of Windows (VK_*).</param>
internal readonly record struct Shortcut(ShortcutModifiers Modifiers, ushort Key);
