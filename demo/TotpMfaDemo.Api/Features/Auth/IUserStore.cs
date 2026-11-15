namespace TotpMfaDemo.Api.Features.Auth;

public interface IUserStore
{
    bool TryAdd(DemoUser user);
    void SaveChanges(DemoUser user);
    DemoUser? FindByEmail(string email);
    DemoUser? FindById(Guid id);
}
