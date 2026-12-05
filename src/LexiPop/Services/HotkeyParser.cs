using System.Windows.Input;
using LexiPop.Interop;

namespace LexiPop.Services;

/// <summary>把 "Ctrl+Alt+D" 这类字符串转换成 RegisterHotKey 需要的修饰键和虚拟键。</summary>
public static class HotkeyParser
{
    public static (uint Modifiers, uint VirtualKey)? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;

        uint modifiers = 0;
        uint virtualKey = 0;
        var hasKey = false;

        foreach (var raw in text.Split('+', StringSplitOptions.TrimEntries))
        {
            if (raw.Length == 0) return null;

            uint modifier;
            switch (raw.ToLowerInvariant())
            {
                case "ctrl":
                case "control":
                    modifier = NativeMethods.MOD_CONTROL;
                    break;
                case "alt":
                    modifier = NativeMethods.MOD_ALT;
                    break;
                case "shift":
                    modifier = NativeMethods.MOD_SHIFT;
                    break;
                case "win":
                    modifier = NativeMethods.MOD_WIN;
                    break;
                default:
                    if (hasKey || !Enum.TryParse<Key>(raw, ignoreCase: true, out var key) ||
                        !Enum.IsDefined(key) || !char.IsLetter(raw[0]) ||
                        key is Key.None or Key.System or Key.DeadCharProcessed or
                            Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or
                            Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
                        return null;

                    virtualKey = (uint)KeyInterop.VirtualKeyFromKey(key);
                    if (virtualKey == 0) return null;
                    hasKey = true;
                    continue;
            }

            if (hasKey || (modifiers & modifier) != 0) return null;
            modifiers |= modifier;
        }

        return modifiers == 0 || !hasKey ? null : (modifiers, virtualKey);
    }
}
