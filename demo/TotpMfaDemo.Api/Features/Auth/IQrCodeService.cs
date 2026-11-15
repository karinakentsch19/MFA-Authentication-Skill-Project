namespace TotpMfaDemo.Api.Features.Auth;

public interface IQrCodeService
{
    string CreatePngDataUrl(string payload);
}
