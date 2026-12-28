using System.IO;
using System.Windows.Media.Imaging;
using QRCoder;

namespace SnapCam.Windows.Services;

public static class QrCodeHelper
{
    public static BitmapImage GenerateQrBitmap(string payload, int pixelsPerModule = 10)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(payload, QRCodeGenerator.ECCLevel.M);
        var pngQr = new PngByteQRCode(data);
        // Dark slate (#0F172A) modules on crisp white (#FFFFFF) for Emerald Light Mode
        byte[] pngBytes = pngQr.GetGraphic(pixelsPerModule, new byte[] { 15, 23, 42 }, new byte[] { 255, 255, 255 });

        var image = new BitmapImage();
        using (var ms = new MemoryStream(pngBytes))
        {
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = ms;
            image.EndInit();
            image.Freeze();
        }
        return image;
    }
}
