namespace TotpMfaDemo.Api.Features.Auth;

public interface IAuthService
{
    (DemoUser? User, bool EmailAlreadyExists) Register(string email, string password);
    DemoUser? ValidateCredentials(string email, string password);
    DemoUser? FindById(Guid id);
}
