namespace Caretify;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        using var mutex = new Mutex(initiallyOwned: true, @"Local\Caretify.SingleInstance", out var first);
        ApplicationConfiguration.Initialize();
        if (!first)
        {
            MessageBox.Show("Caretifyはすでに起動しています。タスクトレイを確認してください。", "Caretify");
            return;
        }
        Application.Run(new TrayApp());
    }
}
