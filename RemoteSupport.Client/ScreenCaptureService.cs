using System.Drawing.Imaging;

namespace RemoteSupport.Client;

/// <summary>
/// Простой захват экрана через GDI BitBlt (Graphics.CopyFromScreen).
/// Для продакшна стоит заменить на Desktop Duplication API (DXGI) —
/// он эффективнее по CPU и даёт честный кадр без курсора "запечённого" через GDI,
/// но для рабочего MVP этого достаточно.
/// </summary>
public sealed class ScreenCaptureService
{
    private readonly long _jpegQuality;
    private readonly ImageCodecInfo _jpegEncoder;

    public ScreenCaptureService(long jpegQuality = 60)
    {
        _jpegQuality = jpegQuality;
        _jpegEncoder = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);
    }

    public byte[] CaptureJpeg()
    {
        var bounds = GetVirtualScreenBounds();
        using var bmp = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.CopyFromScreen(bounds.Left, bounds.Top, 0, 0, bounds.Size, CopyPixelOperation.SourceCopy);
        }

        using var ms = new MemoryStream();
        var encParams = new EncoderParameters(1);
        encParams.Param[0] = new EncoderParameter(Encoder.Quality, _jpegQuality);
        bmp.Save(ms, _jpegEncoder, encParams);
        return ms.ToArray();
    }

    public static Rectangle GetVirtualScreenBounds() => SystemInformation.VirtualScreen;
}
