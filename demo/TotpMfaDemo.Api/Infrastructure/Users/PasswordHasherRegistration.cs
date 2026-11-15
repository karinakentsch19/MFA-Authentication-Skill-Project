using Microsoft.AspNetCore.Identity;
using TotpMfaDemo.Api.Features.Auth;

namespace TotpMfaDemo.Api.Infrastructure.Users;

public static class PasswordHasherRegistration
{
    public static IServiceCollection AddDemoPasswordHasher(this IServiceCollection services)
    {
        services.AddScoped<IPasswordHasher<DemoUser>, PasswordHasher<DemoUser>>();
        return services;
    }
}
