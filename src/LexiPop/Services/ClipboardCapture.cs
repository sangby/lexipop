using System.Windows;
using LexiPop.Interop;

namespace LexiPop.Services;

/// <summary>
/// 取词第二级：模拟 Ctrl+C 后读剪贴板。
/// UIA 失败时兜底，几乎对所有应用有效；代价是会改写剪贴板内容。
/// </summary>
public static class ClipboardCapture
{
    private const int TimeoutMilliseconds = 500;
    private const int PollIntervalMilliseconds = 20;

    public static string? TryCapture(bool waitForKeyboardRelease = false)
    {
        var deadline = Environment.TickCount64 + TimeoutMilliseconds;

        // 主动热键可能在 Ctrl/Alt 尚未松开时触发；被动拖选则立即让出手动快捷键。
        if (waitForKeyboardRelease)
        {
            while (NativeMethods.AreCopyKeysDown() && Environment.TickCount64 < deadline)
                Thread.Sleep(PollIntervalMilliseconds);
        }
        if (NativeMethods.AreCopyKeysDown() || Environment.TickCount64 >= deadline) return null;

        var sequence = NativeMethods.GetClipboardSequenceNumber();

        if (!NativeMethods.TrySendCtrlC()) return null;

        while (Environment.TickCount64 < deadline)
        {
            Thread.Sleep(PollIntervalMilliseconds);

            if (NativeMethods.GetClipboardSequenceNumber() == sequence) continue;

            try
            {
                var text = Clipboard.GetText()?.Trim();
                return string.IsNullOrWhiteSpace(text) ? null : text;
            }
            catch
            {
                // 目标程序可能仍在短暂占用剪贴板；在现有时限内再试。
            }
        }

        return null;
    }
}
