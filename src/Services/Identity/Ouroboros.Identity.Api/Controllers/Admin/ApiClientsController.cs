using System.ComponentModel.DataAnnotations;
using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Ouroboros.Identity.Contracts;
using Ouroboros.Identity.Contracts.ApiClients;
using Ouroboros.Identity.Contracts.Pagination;

namespace Ouroboros.Identity.Api.Controllers.Admin;

[ApiController]
[ApiVersion(1)]
[Route("api/v{version:apiVersion}/admin/identity/api-clients")]
[Authorize(Policy = IdentityPolicies.ApiClientsManage)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ApiClientsController(IRegisterApiClient register, IGetApiClient query, IDeactivateApiClient deactivate,
    IListApiClients list) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] string? active = null, [FromQuery] int limit = 50, [FromQuery] string? after = null,
        CancellationToken cancellationToken = default)
    {
        if (!Guid.TryParse(User.FindFirst(IdentityClaims.Subject)?.Value, out var actor)) { return Unauthorized(); }
        if (Request.Query.ContainsKey("after") && after is null) { return Problem(statusCode: 400, title: "Cursor inválido."); }
        bool? filter = null;
        if (Request.Query.ContainsKey("active"))
        {
            // active= vazio não é "sem filtro": o cliente pediu um filtro que não existe.
            if (!bool.TryParse(active, out var parsed)) { return Problem(statusCode: 400, title: "Filtro de integradores inválido."); }
            filter = parsed;
        }
        try
        {
            var page = await list.ExecuteAsync(new(actor, filter, new(limit, after)), cancellationToken);
            return page is null ? Failure(ApiClientOutcome.Forbidden) : Ok(page);
        }
        catch (InvalidPageException) { return Problem(statusCode: 400, title: "Limite ou cursor inválido para esta consulta."); }
    }

    [HttpPost]
    [EnableRateLimiting(IdentityRateLimitPolicies.AdminActions)]
    public async Task<IActionResult> Post(RegisterApiClientBody body, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirst(IdentityClaims.Subject)?.Value, out var actor)) { return Unauthorized(); }
        var result = await register.ExecuteAsync(new(actor, body.Name, body.Description, body.CurrentPassword), cancellationToken);
        return result.Outcome == ApiClientOutcome.Registered
            ? CreatedAtAction(nameof(Get), new { clientId = result.Client!.ClientId }, new { client_id = result.Client.ClientId, client_secret = result.Secret })
            : Failure(result.Outcome);
    }

    [HttpGet("{clientId:guid}")]
    public async Task<IActionResult> Get(Guid clientId, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirst(IdentityClaims.Subject)?.Value, out var actor)) { return Unauthorized(); }
        var result = await query.ExecuteAsync(actor, clientId, cancellationToken);
        return result.Outcome == ApiClientOutcome.Found ? Ok(result.Client) : Failure(result.Outcome);
    }

    private IActionResult Failure(ApiClientOutcome outcome) => outcome switch
    {
        ApiClientOutcome.InvalidCredentials => Problem(statusCode: 401, type: IdentityErrors.InvalidCredentials, title: IdentityErrors.InvalidCredentialsTitle),
        ApiClientOutcome.Forbidden => Problem(statusCode: 403, title: "Ação não permitida."),
        ApiClientOutcome.NotFound => Problem(statusCode: 404, title: "Integrador não encontrado."),
        _ => Problem(statusCode: 400, title: "Dados do integrador inválidos."),
    };

    [HttpPost("{clientId:guid}/deactivation")]
    [EnableRateLimiting(IdentityRateLimitPolicies.AdminActions)]
    public async Task<IActionResult> Deactivate(Guid clientId, DeactivateApiClientBody body, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirst(IdentityClaims.Subject)?.Value, out var actor)) { return Unauthorized(); }
        var result = await deactivate.ExecuteAsync(new(actor, clientId, body.CurrentPassword), cancellationToken);
        return result.Outcome == ApiClientOutcome.Deactivated ? NoContent() : Failure(result.Outcome);
    }
}
public sealed record DeactivateApiClientBody([Required, MaxLength(1024)] string CurrentPassword);
public sealed record RegisterApiClientBody([Required, MaxLength(100)] string Name,
    [MaxLength(1000)] string? Description, [Required, MaxLength(1024)] string CurrentPassword);
