using QRCoder;

namespace TotpMfaDemo.Api.Features.Auth;

public sealed class QrCodeService : IQrCodeService
{
    public string CreatePngDataUrl(string payload)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(payload, QRCodeGenerator.ECCLevel.Q);
        var png = new PngByteQRCode(data).GetGraphic(pixelsPerModule: 8);
        return $"data:image/png;base64,{Convert.ToBase64String(png)}";
    }
}
