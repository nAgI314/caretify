// どの方式でカレット位置が取れるかを0.5秒ごとに表示する。入力内容やウィンドウ名は記録しない。
using System.Diagnostics;
using Caretify;
using Caretify.Caret;

Native.SetProcessDpiAwarenessContext(-4);
var seconds = args.Length > 0 && int.TryParse(args[0], out var s) ? s : 60;
var log = Path.Combine(Directory.GetCurrentDirectory(), "caret-probe.log");
var uia = new UiaCaretSource();
var locator = new CaretLocator();
var last = "";

Console.WriteLine($"{seconds}秒間調査します。調べたいアプリの入力欄をクリックして、少し文字を打ってください。");
Console.WriteLine($"結果は {log} にも保存します。");

for (var clock = Stopwatch.StartNew(); clock.Elapsed.TotalSeconds < seconds; Thread.Sleep(500))
{
    if (CaretContext.Capture() is not { } context) continue;

    Native.GetWindowThreadProcessId(context.Foreground, out var pid);
    var name = new char[256];
    var length = Native.GetClassName(context.Focus, name, name.Length);
    var element = uia.FocusedElement();

    var line = $"{ProcessName(pid)} [{new string(name, 0, length)}] "
        + $"win32={Describe(Win32CaretSource.TryGet(context))} "
        + $"msaa={Describe(MsaaCaretSource.TryGet(context))} "
        + $"uia={Describe(element is null ? null : uia.TryGet(element))} "
        + $"readonly={(element is not null && uia.IsReadOnly(element))} "
        + $"=> {Describe(locator.Locate())}";

    if (line == last) continue;
    last = line;
    Console.WriteLine(line);
    File.AppendAllText(log, line + Environment.NewLine);
}

return;

static string Describe(Rectangle? r) => r is { } v ? $"({v.X},{v.Y},{v.Width}x{v.Height})" : "-";

static string ProcessName(uint pid)
{
    try { using var p = Process.GetProcessById((int)pid); return p.ProcessName; }
    catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return "?"; }
}
