using System.Windows.Input;
using LexiPop.Services;

// Win32 MOD_ALT=1, MOD_CONTROL=2, MOD_SHIFT=4, MOD_WIN=8。
Require(HotkeyParser.Parse("Ctrl+Alt+S") ==
    (3u, (uint)KeyInterop.VirtualKeyFromKey(Key.S)),
    "默认划词快捷键解析错误");
Require(HotkeyParser.Parse(" shift + win + F2 ") ==
    (12u, (uint)KeyInterop.VirtualKeyFromKey(Key.F2)),
    "修饰键和空格解析错误");
Require(HotkeyParser.Parse("Control+D1") ==
    (2u, (uint)KeyInterop.VirtualKeyFromKey(Key.D1)),
    "Control 别名或数字键解析错误");

foreach (var invalid in new[]
{
    "", "S", "Ctrl", "Ctrl+Alt+", "Ctrl++S", "Ctrl+Ctrl+S",
    "Ctrl+Bogus+S", "Ctrl+Alt+S+R", "Ctrl+LeftCtrl", "Ctrl+123",
})
{
    Require(HotkeyParser.Parse(invalid) is null, $"错误组合键被接受：{invalid}");
}

Console.WriteLine("快捷键解析检查通过。");

static void Require(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}
