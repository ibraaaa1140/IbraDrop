using System.IO;
using System.Windows.Media.Imaging;
using QRCoder;

namespace IbraDrop.Services;

public static class QrHelper
{
    public static byte[] GeneratePngBytes(string payload, int pixelsPerModule = 10)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(payload, QRCodeGenerator.ECCLevel.M);
        var pngQr = new PngByteQRCode(data);
        return pngQr.GetGraphic(pixelsPerModule);
    }

    public static BitmapImage GenerateBitmapImage(string payload, int pixelsPerModule = 12)
    {
        byte[] bytes = GeneratePngBytes(payload, pixelsPerModule);
        using var ms = new MemoryStream(bytes);
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = ms;
        image.EndInit();
        image.Freeze();
        return image;
    }
}
