using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Ouroboros.Backoffice.Infrastructure.Session;

// Sessão BFF do backoffice (docs/architecture/backoffice.md#sessão-bff): cookie próprio, HttpOnly e SameSite=Strict,
// Secure fora do ambiente de desenvolvimento; tokens no store do servidor; renovação e logout pelo AdminGateway.
internal static class SessionServiceCollectionExtensions
{
    public static IServiceCollection AddBackofficeSession(this IServiceCollection services, IHostEnvironment environment)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<SessionTokenStore>();
        services.AddSingleton<AdminSessionApi>();
        services.AddSingleton<SessionRenewal>();
        services.AddScoped<BackofficeSignIn>();
        services.AddScoped<BackofficeSession>();

        services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
            .AddCookie(options =>
            {
                options.Cookie.Name = BackofficeSessionDefaults.CookieName;
                options.Cookie.HttpOnly = true;
                options.Cookie.SameSite = SameSiteMode.Strict;
                options.Cookie.SecurePolicy = environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
                options.LoginPath = BackofficeSessionDefaults.LoginPath;
                options.ReturnUrlParameter = BackofficeSessionDefaults.ReturnUrlParameter;
                options.SlidingExpiration = false;
                options.Events.OnValidatePrincipal = SessionCookieValidation.ValidateAsync;
            });
        services.AddAuthorization();
        services.AddCascadingAuthenticationState();
        services.AddScoped<AuthenticationStateProvider, SessionRevalidation>();
        return services;
    }

    // Logout por formulário (POST com token antiforgery), em resposta HTTP: é ela que apaga o cookie.
    public static IEndpointRouteBuilder MapBackofficeSession(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(BackofficeSessionDefaults.LogoutPath, async (HttpContext context, BackofficeSignIn signIn) =>
        {
            // O middleware de antiforgery só registra o resultado; quem recusa é o endpoint. O 400 sai sem a página de
            // status, cuja reexecução leria de novo o formulário recusado.
            if (context.Features.Get<IAntiforgeryValidationFeature>() is not { IsValid: true })
            {
                context.Features.Get<IStatusCodePagesFeature>()?.Enabled = false;
                return Results.BadRequest();
            }

            await signIn.SignOutAsync(context);
            return Results.LocalRedirect(BackofficeSessionDefaults.LoginPath);
        }).AllowAnonymous().WithMetadata(new RequireAntiforgeryTokenAttribute());
        return endpoints;
    }
}
