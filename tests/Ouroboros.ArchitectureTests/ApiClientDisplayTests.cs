extern alias backoffice;
using System.ComponentModel.DataAnnotations;
using System.Reflection;
using backoffice::Ouroboros.Backoffice.Features.Identity.Components;
using backoffice::Ouroboros.Backoffice.Features.Identity.Models;
using backoffice::Ouroboros.Backoffice.Features.Identity.Pages;
using backoffice::Ouroboros.Backoffice.Infrastructure;

namespace Ouroboros.ArchitectureTests;

// Apresentação e estado da tela de integradores (#139): filtro e contagem na página carregada, senha fora do estado a
// cada tentativa, secret solto ao fechar o painel e ausente do estado que o Blazor persiste.
public sealed class ApiClientDisplayTests
{
    private static readonly DateTimeOffset Created = new(2026, 12, 5, 13, 0, 0, TimeSpan.Zero);
    private static readonly ApiClient Mobile = Client("0192e0b4-0000-7000-8000-00000000c1d7", "app-mobile");
    private static readonly ApiClient Antifraud = Client("0192f3a1-0000-7000-8000-0000000088e2", "antifraude-score");
    private static readonly ApiClient Erp = Client("0192f9c0-0000-7000-8000-000000007a0b", "erp-legado", active: false);
    private static readonly ApiClient[] All = [Mobile, Antifraud, Erp];

    [Theory]
    [InlineData(null, 3)]
    [InlineData("", 3)]
    [InlineData("   ", 3)]
    [InlineData("MOBILE", 1)]
    [InlineData("  erp ", 1)]
    [InlineData("0192f", 2)]
    [InlineData("0192F9C0-0000", 1)]
    [InlineData("88e2", 1)]
    [InlineData("chatbot", 0)]
    public void Filter_matches_name_or_client_id_ignoring_case(string? filter, int expected) =>
        Assert.Equal(expected, ApiClientDisplay.Filter(All, filter).Count);

    [Fact]
    public void Filter_keeps_the_listing_order()
    {
        Assert.Equal([Antifraud, Erp], ApiClientDisplay.Filter(All, "0192f"));
    }

    [Fact]
    public void Summary_counts_active_and_deactivated_with_singular_and_plural()
    {
        Assert.Equal("2 ativos · 1 desativado", ApiClientDisplay.Summary(All));
        Assert.Equal("1 ativo · 0 desativados", ApiClientDisplay.Summary([Mobile]));
    }

    [Fact]
    public void Badge_reflects_the_active_flag()
    {
        Assert.Equal(("Ativo", BadgeTone.Success), (ApiClientDisplay.Badge(Mobile).Text, ApiClientDisplay.Badge(Mobile).Tone));
        Assert.Equal(("Desativado", BadgeTone.Neutral), (ApiClientDisplay.Badge(Erp).Text, ApiClientDisplay.Badge(Erp).Tone));
    }

    [Fact]
    public void New_client_form_clears_the_password_on_each_attempt_and_keeps_name_and_description()
    {
        var form = new NewApiClient();
        form.Input.Name = "app-mobile";
        form.Input.Description = "Aplicativo do cliente";
        form.Input.CurrentPassword = "senha-de-teste";

        var request = form.Begin();
        form.Refused(new GatewayProblem(401, "E-mail ou senha inválidos.", null, false));

        Assert.Equal(("app-mobile", "Aplicativo do cliente", "senha-de-teste"), (request.Name, request.Description, request.CurrentPassword));
        Assert.Equal(("app-mobile", "Aplicativo do cliente", ""), (form.Input.Name, form.Input.Description, form.Input.CurrentPassword));
        Assert.False(form.IsSending);
        Assert.Equal("E-mail ou senha inválidos.", form.Problem?.Title);
        Assert.DoesNotContain("senha-de-teste", request.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Deactivation_clears_the_password_and_takes_the_reread_client_on_refusal()
    {
        var deactivation = new ApiClientDeactivation(Mobile);
        deactivation.Input.CurrentPassword = "senha-de-teste";

        var request = deactivation.Begin();
        deactivation.Refused(new GatewayProblem(404, "Integrador não encontrado.", null, false), Mobile with { IsActive = false });

        Assert.Equal((Mobile.ClientId, "senha-de-teste"), (request.ClientId, request.CurrentPassword));
        Assert.Equal("", deactivation.Input.CurrentPassword);
        Assert.False(deactivation.Client.IsActive);
        Assert.DoesNotContain("senha-de-teste", request.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Closing_the_issued_secret_drops_the_credentials()
    {
        var issued = new IssuedSecret("app-mobile", new IssuedCredentials(Mobile.ClientId, "secret-de-teste"));
        issued.CopyFinished("secret", true);

        issued.Close();

        Assert.Null(issued.Credentials);
        Assert.Null(issued.Copied);
    }

    // O estado que o Blazor persiste (pré-renderização e pausa do circuito) leva só a lista lida, sem tipo capaz de
    // carregar o secret.
    [Fact]
    public void Persisted_page_state_holds_only_the_loaded_listing()
    {
        var state = typeof(ApiClients).GetNestedType("PrerenderedState", BindingFlags.NonPublic)!;

        var property = Assert.Single(state.GetProperties());
        Assert.Equal(typeof(CursorPage<ApiClient>), property.PropertyType);
        Assert.DoesNotContain(typeof(ApiClient).GetProperties(), item => item.PropertyType == typeof(IssuedCredentials) || item.Name.Contains("Secret", StringComparison.Ordinal));
    }

    // Validação de conveniência do cadastro (QA da #139): o cliente barra só nome vazio ou acima de 100 caracteres; nome
    // só com espaços passa e é recusado pelo serviço, cuja mensagem a tela mostra.
    [Theory]
    [InlineData("", false)]
    [InlineData("   ", true)]
    [InlineData("qa-alfa", true)]
    public void New_client_input_blocks_an_empty_name_and_leaves_a_blank_name_to_the_service(string name, bool valid) =>
        Assert.Equal(valid, IsValid(new NewApiClientInput { Name = name, CurrentPassword = "senha-de-teste" }));

    [Theory]
    [InlineData(100, true)]
    [InlineData(101, false)]
    public void New_client_input_limits_the_name_to_100_characters(int length, bool valid) =>
        Assert.Equal(valid, IsValid(new NewApiClientInput { Name = new string('a', length), CurrentPassword = "senha-de-teste" }));

    [Theory]
    [InlineData(null, true)]
    [InlineData(1000, true)]
    [InlineData(1001, false)]
    public void New_client_input_accepts_an_absent_description_and_limits_it_to_1000_characters(int? length, bool valid) =>
        Assert.Equal(valid, IsValid(new NewApiClientInput
        {
            Name = "qa-alfa",
            Description = length is { } size ? new string('d', size) : null,
            CurrentPassword = "senha-de-teste",
        }));

    [Fact]
    public void New_client_input_requires_the_current_password() =>
        Assert.False(IsValid(new NewApiClientInput { Name = "qa-alfa" }));

    private static bool IsValid(object input) =>
        Validator.TryValidateObject(input, new ValidationContext(input), validationResults: null, validateAllProperties: true);

    private static ApiClient Client(string id, string name, bool active = true) => new(
        Guid.Parse(id),
        name,
        "",
        active,
        Guid.Parse("0193b0e0-11aa-7b10-8c3d-5e6f7a8b9c0d"),
        Created,
        active ? null : Guid.Parse("0193b0e0-11aa-7b10-8c3d-5e6f7a8b9c0d"),
        active ? null : Created.AddHours(2));
}
