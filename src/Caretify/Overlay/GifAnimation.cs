using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace Caretify.Overlay;

/// <summary>読み込み済みのGIF。フレームは合成後の完全な画像として保持する。</summary>
internal sealed class GifAnimation : IDisposable
{
    private const int FrameDelayProperty = 0x5100;
    private const int MaxFrameHeight = 512;
    private const long MaxDecodedBytes = 256L * 1024 * 1024;

    private readonly Bitmap[] _frames;
    private readonly int[] _delays;

    private GifAnimation(Bitmap[] frames, int[] delays)
    {
        _frames = frames;
        _delays = delays;
        TotalMilliseconds = delays.Sum();
    }

    public int FrameCount => _frames.Length;
    public int TotalMilliseconds { get; }
    public Size Size => _frames[0].Size;
    public Bitmap Frame(int index) => _frames[index];
    public int Delay(int index) => _delays[index];

    public int FrameIndexAt(double milliseconds)
    {
        var t = milliseconds % TotalMilliseconds;
        for (var i = 0; i < _delays.Length; i++)
        {
            t -= _delays[i];
            if (t < 0) return i;
        }
        return _delays.Length - 1;
    }

    /// <summary>ループせず、最後のコマで止まる版。1回だけ再生する演出に使う。</summary>
    public int FrameIndexAtClamped(double milliseconds) =>
        milliseconds >= TotalMilliseconds ? _delays.Length - 1 : FrameIndexAt(Math.Max(0, milliseconds));

    public static GifAnimation Load(Stream stream)
    {
        Image image;
        try { image = Image.FromStream(stream); }
        catch (ArgumentException e) { throw new InvalidDataException("画像として読み込めません。", e); }

        using (image)
        {
            if (!image.RawFormat.Equals(ImageFormat.Gif)) throw new InvalidDataException("GIFファイルではありません。");

            var dimension = new FrameDimension(image.FrameDimensionsList[0]);
            var count = image.GetFrameCount(dimension);
            var shrink = Math.Min(1.0, (double)MaxFrameHeight / image.Height);
            var size = new Size(Math.Max(1, (int)(image.Width * shrink)), Math.Max(1, (int)(image.Height * shrink)));
            if ((long)size.Width * size.Height * 4 * count > MaxDecodedBytes)
                throw new InvalidDataException("GIFが大きすぎます。サイズかコマ数を減らしてください。");

            var rawDelays = image.PropertyIdList.Contains(FrameDelayProperty)
                ? image.GetPropertyItem(FrameDelayProperty)!.Value!
                : [];

            var frames = new Bitmap[count];
            var delays = new int[count];
            for (var i = 0; i < count; i++)
            {
                image.SelectActiveFrame(dimension, i);
                frames[i] = Resize(image, size);
                var hundredths = rawDelays.Length >= (i + 1) * 4 ? BitConverter.ToInt32(rawDelays, i * 4) : 0;
                // ブラウザと同じく、0や1は100msとして扱う。
                delays[i] = hundredths <= 1 ? 100 : hundredths * 10;
            }
            return new GifAnimation(frames, delays);
        }
    }

    public static Bitmap Resize(Image source, Size size)
    {
        var result = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
        using var graphics = Graphics.FromImage(result);
        graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        using var attributes = new ImageAttributes();
        attributes.SetWrapMode(WrapMode.TileFlipXY);
        graphics.DrawImage(source, new Rectangle(Point.Empty, size), 0, 0, source.Width, source.Height,
            GraphicsUnit.Pixel, attributes);
        return result;
    }

    public void Dispose()
    {
        foreach (var frame in _frames) frame.Dispose();
    }
}
