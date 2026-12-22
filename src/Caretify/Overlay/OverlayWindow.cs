using System.ComponentModel;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Caretify.Overlay;

/// <summary>クリックを透過し、フォーカスを奪わない最前面のレイヤードウィンドウ。</summary>
internal sealed class OverlayWindow : NativeWindow, IDisposable
{
    private const int WsPopup = unchecked((int)0x80000000);
    private const int ExTopmost = 0x8, ExTransparent = 0x20, ExToolWindow = 0x80, ExLayered = 0x80000,
        ExNoActivate = 0x08000000;

    private readonly Dictionary<(GifAnimation Animation, int Frame, bool Flipped), IntPtr> _bitmaps = [];
    private Size _bitmapSize;
    private (GifAnimation Animation, Rectangle Bounds, int Frame, bool Flipped, int Opacity)? _shown;

    public OverlayWindow()
    {
        CreateHandle(new CreateParams
        {
            Caption = "Caretify overlay",
            Style = WsPopup,
            ExStyle = ExLayered | ExTransparent | ExTopmost | ExToolWindow | ExNoActivate,
        });
    }

    /// <summary>GIFを差し替えたり破棄したりする前に呼ぶ。作成済みの画像を捨てる。</summary>
    public void Invalidate()
    {
        Hide();
        ClearCache();
    }

    public void Render(GifAnimation animation, Rectangle bounds, int frame, bool flipped, int opacity)
    {
        if (_shown == (animation, bounds, frame, flipped, opacity)) return;

        if (_bitmapSize != bounds.Size)
        {
            ClearCache();
            _bitmapSize = bounds.Size;
        }
        var key = (animation, frame, flipped);
        if (!_bitmaps.TryGetValue(key, out var bitmap))
            _bitmaps[key] = bitmap = CreateBitmap(animation.Frame(frame), bounds.Size, flipped);

        var screen = Native.GetDC(IntPtr.Zero);
        var memory = Native.CreateCompatibleDC(screen);
        var old = Native.SelectObject(memory, bitmap);
        try
        {
            var position = new Native.POINT { X = bounds.X, Y = bounds.Y };
            var size = new Native.SIZE { Width = bounds.Width, Height = bounds.Height };
            var source = new Native.POINT();
            var blend = new Native.BLENDFUNCTION
            {
                SourceConstantAlpha = (byte)(opacity * 255 / 100),
                AlphaFormat = 1, // AC_SRC_ALPHA
            };
            Native.UpdateLayeredWindow(Handle, screen, ref position, ref size, memory, ref source, 0, ref blend, 2);
        }
        finally
        {
            Native.SelectObject(memory, old);
            Native.DeleteDC(memory);
            Native.ReleaseDC(IntPtr.Zero, screen);
        }

        if (_shown is null || _shown.Value.Bounds != bounds)
        {
            // HWND_TOPMOST, SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE
            Native.SetWindowPos(Handle, -1, 0, 0, 0, 0, 0x13);
            Native.ShowWindow(Handle, 8); // SW_SHOWNA
        }
        _shown = (animation, bounds, frame, flipped, opacity);
    }

    public void Hide()
    {
        if (_shown is null) return;
        Native.ShowWindow(Handle, 0);
        _shown = null;
    }

    private static IntPtr CreateBitmap(Bitmap frame, Size size, bool flipped)
    {
        using var scaled = GifAnimation.Resize(frame, size);
        if (flipped) scaled.RotateFlip(RotateFlipType.RotateNoneFlipX);
        var header = new Native.BITMAPINFOHEADER
        {
            biSize = Marshal.SizeOf<Native.BITMAPINFOHEADER>(),
            biWidth = size.Width,
            biHeight = -size.Height, // 上から下へ
            biPlanes = 1,
            biBitCount = 32,
        };
        var bitmap = Native.CreateDIBSection(IntPtr.Zero, ref header, 0, out var bits, IntPtr.Zero, 0);
        if (bitmap == IntPtr.Zero) throw new Win32Exception("画像を作成できません。");

        var data = scaled.LockBits(new Rectangle(Point.Empty, size), ImageLockMode.ReadOnly,
            PixelFormat.Format32bppPArgb);
        try
        {
            var row = new byte[size.Width * 4];
            for (var y = 0; y < size.Height; y++)
            {
                Marshal.Copy(data.Scan0 + y * data.Stride, row, 0, row.Length);
                Marshal.Copy(row, 0, bits + y * row.Length, row.Length);
            }
        }
        finally { scaled.UnlockBits(data); }
        return bitmap;
    }

    private void ClearCache()
    {
        foreach (var bitmap in _bitmaps.Values) Native.DeleteObject(bitmap);
        _bitmaps.Clear();
    }

    public void Dispose()
    {
        ClearCache();
        DestroyHandle();
    }
}
