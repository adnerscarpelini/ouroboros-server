extern alias backoffice;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using backoffice::Ouroboros.Backoffice;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Ouroboros.ArchitectureTests.Dependencies;

namespace Ouroboros.ArchitectureTests;

// Fronteiras do backoffice (docs/architecture/backoffice.md) no código real: projeto em src/Clients que só referencia a
// observabilidade, pastas classificadas pelas regras de área, subida recusada sem gateway válido ou com connection
// strings, health sanitizado refletindo o gateway e artefatos de implantação.
public sealed class BackofficeArchitectureTests
{
    private const string BackofficeAssembly = "Ouroboros.Backoffice";
    private const string GatewayBaseUrlKey = "Backoffice:Gateway:BaseUrl";
    private static readonly string Root = SourceProjects.Current.Root;
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public void Backoffice_is_a_client_outside_services_that_references_only_observability()
    {
        var project = Assert.Single(SourceProjects.Current.Projects, project => project.Name == BackofficeAssembly);

        Assert.Equal(ProjectKind.Client, project.Kind);
        Assert.Null(project.Service);
        Assert.Equal(["Ouroboros.Observability"], project.References);
        Assert.DoesNotContain(SourceProjects.Current.Projects, other => other.References.Contains(BackofficeAssembly));
    }

    // As regras de pasta só valem se o código real for classificado: cada área existente tem tipos localizados nela.
    [Theory]
    [InlineData("Shell")]
    [InlineData("Shared")]
    [InlineData("Infrastructure")]
    [InlineData("Components")]
    [InlineData("Features.Identity")]
    public void Backoffice_folders_are_classified_as_areas(string area)
    {
        var tree = SourceTree.Current;
        var scan = tree.Scans.Single(scan => scan.Name == BackofficeAssembly);

        Assert.Contains(scan.Types, type => tree.Locate(type.Id).ClientArea == area);
    }

    // A área vem do namespace; por isso o namespace de cada arquivo C# precisa ser o da pasta, e os componentes Razor
    // não podem redefini-lo com @namespace. Program.cs (top-level) é o único arquivo sem namespace.
    [Fact]
    public void Backoffice_namespaces_match_their_folders()
    {
        var projectDirectory = Path.Combine(Root, "src", "Clients", BackofficeAssembly);
        var sources = Directory.EnumerateFiles(projectDirectory, "*.*", SearchOption.AllDirectories)
            .Where(file => file.EndsWith(".cs", StringComparison.Ordinal) || file.EndsWith(".razor", StringComparison.Ordinal))
            .Where(file => !IsBuildOutput(Path.GetRelativePath(projectDirectory, file)))
            .ToList();
        Assert.NotEmpty(sources);

        var mismatches = new List<string>();
        foreach (var file in sources)
        {
            var relative = Path.GetRelativePath(projectDirectory, file).Replace('\\', '/');
            var content = File.ReadAllText(file);
            if (file.EndsWith(".razor", StringComparison.Ordinal))
            {
                if (content.Contains("@namespace", StringComparison.Ordinal))
                {
                    mismatches.Add($"{relative}: @namespace redefine a área do componente");
                }

                continue;
            }

            var declared = Regex.Matches(content, @"(?m)^\s*namespace\s+([\w.]+)").Select(match => match.Groups[1].Value).ToList();
            var folder = Path.GetDirectoryName(relative)!.Replace('/', '.').Replace('\\', '.');
            var expected = folder.Length == 0 ? BackofficeAssembly : $"{BackofficeAssembly}.{folder}";
            if (relative == "Program.cs" ? declared.Count != 0 : declared.Count != 1 || declared[0] != expected)
            {
                mismatches.Add($"{relative}: namespace {string.Join(", ", declared)}; esperado {(relative == "Program.cs" ? "nenhum" : expected)}");
            }
        }

        Assert.Empty(mismatches);
    }

    // A imagem do backoffice (aspnet Alpine) roda em modo de globalização invariante: pedir uma cultura pelo nome, como
    // pt-BR, lança CultureNotFoundException em produção, embora funcione no Windows dos testes. Formatos são fixos.
    [Fact]
    public void Backoffice_code_does_not_look_up_named_cultures()
    {
        var projectDirectory = Path.Combine(Root, "src", "Clients", BackofficeAssembly);
        var offenders = Directory.EnumerateFiles(projectDirectory, "*.*", SearchOption.AllDirectories)
            .Where(file => file.EndsWith(".cs", StringComparison.Ordinal) || file.EndsWith(".razor", StringComparison.Ordinal))
            .Where(file => !IsBuildOutput(Path.GetRelativePath(projectDirectory, file)))
            .Where(file => Regex.IsMatch(File.ReadAllText(file), @"CultureInfo\.GetCultureInfo\(|new\s+CultureInfo\(|CultureInfo\.CreateSpecificCulture\("))
            .Select(file => Path.GetRelativePath(projectDirectory, file).Replace('\\', '/'))
            .ToList();

        Assert.Empty(offenders);
    }

    private static bool IsBuildOutput(string relativePath) =>
        relativePath.Split('/', '\\')[0] is "bin" or "obj";

    [Theory]
    [InlineData("http://gateway.local:5152/api")]
    [InlineData("http://user:secret@gateway.local:5152")]
    [InlineData("http://gateway.local:5152/?x=1")]
    [InlineData("ftp://gateway.local")]
    [InlineData("gateway.local:5152")]
    [InlineData("")]
    public void Startup_fails_without_a_valid_gateway_origin(string baseUrl)
    {
        using var factory = CreateFactory(new() { [GatewayBaseUrlKey] = baseUrl });

        var exception = Assert.Throws<OptionsValidationException>(() => factory.CreateClient());
        Assert.Contains("Backoffice:Gateway:BaseUrl", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Startup_fails_when_connection_strings_are_configured()
    {
        using var factory = CreateFactory(new() { ["ConnectionStrings:Identity"] = "Host=localhost;Database=identity" });

        var exception = Assert.Throws<OptionsValidationException>(() => factory.CreateClient());
        Assert.Contains("ConnectionStrings", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Login_page_renders_with_the_shell()
    {
        using var factory = CreateFactory(gateway: new StubGateway(HttpStatusCode.OK));
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/login", Cancellation);
        var body = await response.Content.ReadAsStringAsync(Cancellation);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("<html lang=\"pt-BR\" data-theme=\"dark\">", body, StringComparison.Ordinal);
        Assert.Contains("Ouroboros", body, StringComparison.Ordinal);
    }

    // Identidade visual (#124) mantida pelo backoffice (#134): a página inicial é o login, e a fonte é servida pelo
    // próprio backoffice, sem CDN de fontes em tempo de execução.
    [Fact]
    public async Task Login_page_uses_the_self_hosted_font()
    {
        using var factory = CreateFactory(gateway: new StubGateway(HttpStatusCode.OK));
        using var client = factory.CreateClient();

        var body = await client.GetStringAsync("/login", Cancellation);

        Assert.Contains("class=\"o-login\"", body, StringComparison.Ordinal);
        Assert.Matches("href=\"fonts/InterVariable[^\"]*\\.woff2\"", body);
        foreach (var cdn in new[] { "fonts.googleapis.com", "fonts.gstatic.com", "rsms.me" })
        {
            Assert.DoesNotContain(cdn, body, StringComparison.Ordinal);
        }

        using var font = await client.GetAsync("/fonts/InterVariable.woff2", Cancellation);
        Assert.Equal(HttpStatusCode.OK, font.StatusCode);
    }

    [Fact]
    public async Task Liveness_does_not_depend_on_the_gateway()
    {
        using var factory = CreateFactory(gateway: new StubGateway(HttpStatusCode.ServiceUnavailable));
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/health/live", Cancellation);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("{\"status\":\"Healthy\"}", await response.Content.ReadAsStringAsync(Cancellation));
    }

    [Theory]
    [InlineData("/health/ready")]
    [InlineData("/health")]
    public async Task Readiness_reflects_the_gateway_readiness(string path)
    {
        var gateway = new StubGateway(HttpStatusCode.OK);
        using var factory = CreateFactory(gateway: gateway);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(path, Cancellation);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("{\"status\":\"Healthy\"}", await response.Content.ReadAsStringAsync(Cancellation));
        Assert.Equal(new Uri("http://gateway.test:5152/health/ready"), Assert.Single(gateway.Requests));
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(null)]
    public async Task Readiness_is_unhealthy_and_sanitized_when_the_gateway_is_not_ready(HttpStatusCode? gatewayStatus)
    {
        using var factory = CreateFactory(gateway: new StubGateway(gatewayStatus));
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/health/ready", Cancellation);
        var body = await response.Content.ReadAsStringAsync(Cancellation);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("{\"status\":\"Unhealthy\"}", body);
        Assert.DoesNotContain("gateway.test", body, StringComparison.Ordinal);
    }

    [Fact]
    public void Dockerfile_is_versioned_non_root_and_copies_only_the_client_and_observability()
    {
        var dockerfile = File.ReadAllText(Path.Combine(Root, "src", "Clients", "Ouroboros.Backoffice", "Dockerfile"));

        Assert.Contains("ARG APP_VERSION=", dockerfile, StringComparison.Ordinal);
        Assert.Contains("ARG SOURCE_REVISION=", dockerfile, StringComparison.Ordinal);
        Assert.Contains("/p:Version=${APP_VERSION}", dockerfile, StringComparison.Ordinal);
        Assert.Contains("/p:SourceRevisionId=${SOURCE_REVISION}", dockerfile, StringComparison.Ordinal);
        Assert.Contains("org.opencontainers.image.version=\"${APP_VERSION}-${SOURCE_REVISION}\"", dockerfile, StringComparison.Ordinal);
        Assert.Contains("USER $APP_UID", dockerfile, StringComparison.Ordinal);
        foreach (var forbidden in new[] { "src/Services", "src/Gateways", "Ouroboros.BuildingBlocks", "Ouroboros.Messaging", "Ouroboros.Hosting" })
        {
            Assert.DoesNotContain(forbidden, dockerfile, StringComparison.Ordinal);
        }

        var ignore = File.ReadAllLines(Path.Combine(Root, "src", "Clients", "Ouroboros.Backoffice", "Dockerfile.dockerignore"))
            .Select(line => line.Trim()).ToHashSet(StringComparer.Ordinal);
        Assert.Superset(new HashSet<string>([".env", "**/*.env", "**/*.pem", "**/*.key", ".local", "backups"], StringComparer.Ordinal), ignore);
    }

    [Fact]
    public void Compose_runs_the_backoffice_without_databases_broker_or_the_external_gateway()
    {
        var compose = File.ReadAllText(Path.Combine(Root, "compose.yaml"));
        var service = ComposeService(compose, "backoffice");

        Assert.Contains("profiles: [\"backoffice\"]", service, StringComparison.Ordinal);
        Assert.Contains("backoffice-keys:/var/lib/ouroboros-backoffice/keys", service, StringComparison.Ordinal);
        Assert.Contains("127.0.0.1:${BACKOFFICE_PORT:-5161}:5161", service, StringComparison.Ordinal);
        Assert.Contains("http://127.0.0.1:5161/health/ready", service, StringComparison.Ordinal);
        foreach (var forbidden in new[] { "ConnectionStrings", "postgres", "rabbitmq", "external-gateway", ":5151" })
        {
            Assert.DoesNotContain(forbidden, service, StringComparison.OrdinalIgnoreCase);
        }
    }

    // O destino é derivado do próprio admin-gateway no compose.yaml: o host é o serviço cuja rede ele compartilha
    // (network_mode: "service:<nome>") ou o próprio admin-gateway, e a porta é a do seu listener.
    [Fact]
    public void Compose_points_the_backoffice_to_the_admin_gateway()
    {
        var compose = File.ReadAllText(Path.Combine(Root, "compose.yaml"));
        var adminGateway = ComposeService(compose, "admin-gateway");
        var service = ComposeService(compose, "backoffice");

        var sharedNetwork = Regex.Match(adminGateway, @"network_mode: ""service:([\w-]+)""");
        var host = sharedNetwork.Success ? sharedNetwork.Groups[1].Value : "admin-gateway";
        var listener = Regex.Match(adminGateway, @"Gateway__Urls__0: ""https?://[^:""]+:(\d+)""");
        Assert.True(listener.Success, "Porta do admin-gateway ausente do compose.yaml.");

        Assert.Contains($"Backoffice__Gateway__BaseUrl: \"http://{host}:{listener.Groups[1].Value}\"", service, StringComparison.Ordinal);
        Assert.Matches(@"depends_on:\s+admin-gateway:\s+condition: service_healthy", service);
    }

    // Fora do Compose, o backoffice escuta só em loopback e aponta para o endereço padrão do AdminGateway.
    [Fact]
    public void Defaults_listen_on_loopback_and_target_the_admin_gateway()
    {
        using var settings = ReadJson(Path.Combine(Root, "src", "Clients", BackofficeAssembly, "appsettings.json"));
        using var adminGateway = ReadJson(Path.Combine(Root, "src", "Gateways", "Ouroboros.AdminGateway.Api", "appsettings.json"));

        var endpoints = settings.RootElement.GetProperty("Kestrel").GetProperty("Endpoints").EnumerateObject()
            .Select(endpoint => new Uri(endpoint.Value.GetProperty("Url").GetString()!)).ToList();
        Assert.NotEmpty(endpoints);
        Assert.All(endpoints, url => Assert.True(IPAddress.TryParse(url.Host, out var ip) && IPAddress.IsLoopback(ip), url.ToString()));

        var baseUrl = new Uri(settings.RootElement.GetProperty("Backoffice").GetProperty("Gateway").GetProperty("BaseUrl").GetString()!);
        var adminUrls = adminGateway.RootElement.GetProperty("Gateway").GetProperty("Urls").EnumerateArray()
            .Select(url => new Uri(url.GetString()!));
        Assert.Contains(baseUrl, adminUrls);
    }

    [Fact]
    public void Ci_workflow_builds_the_backoffice_image()
    {
        var workflow = File.ReadAllText(Path.Combine(Root, ".github", "workflows", "ci.yml"));

        Assert.Contains("src/Clients/Ouroboros.Backoffice/Dockerfile", workflow, StringComparison.Ordinal);
    }

    private static JsonDocument ReadJson(string path) => JsonDocument.Parse(File.ReadAllText(path));

    // Trecho do serviço no compose.yaml: da chave "  <nome>:" até o próximo serviço ou seção de topo.
    private static string ComposeService(string compose, string name)
    {
        var lines = compose.Split('\n');
        var start = Array.FindIndex(lines, line => line.TrimEnd('\r') == $"  {name}:");
        Assert.True(start >= 0, $"Serviço {name} ausente do compose.yaml.");
        var end = Array.FindIndex(lines, start + 1, line =>
            (line.StartsWith("  ", StringComparison.Ordinal) && !line.StartsWith("   ", StringComparison.Ordinal) && line.TrimEnd('\r').EndsWith(':') && !line.TrimStart().StartsWith('#'))
            || (line.Length > 0 && !char.IsWhiteSpace(line[0])));
        return string.Join('\n', lines[start..(end < 0 ? lines.Length : end)]);
    }

    private static WebApplicationFactory<BackofficeEntryPoint> CreateFactory(
        Dictionary<string, string?>? settings = null, StubGateway? gateway = null)
    {
        var configuration = new Dictionary<string, string?> { [GatewayBaseUrlKey] = "http://gateway.test:5152" };
        foreach (var (key, value) in settings ?? [])
        {
            configuration[key] = value;
        }

        return new WebApplicationFactory<BackofficeEntryPoint>().WithWebHostBuilder(builder =>
        {
            foreach (var (key, value) in configuration)
            {
                builder.UseSetting(key, value);
            }

            if (gateway is not null)
            {
                builder.ConfigureTestServices(services =>
                    services.AddHttpClient("gateway").ConfigurePrimaryHttpMessageHandler(() => gateway));
            }
        });
    }

    // Gateway controlado: responde o status configurado ou, sem status, falha como conexão recusada.
    private sealed class StubGateway(HttpStatusCode? status) : HttpMessageHandler
    {
        public List<Uri> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            lock (Requests)
            {
                Requests.Add(request.RequestUri!);
            }

            return status is { } code
                ? Task.FromResult(new HttpResponseMessage(code) { Content = new StringContent("""{"status":"x"}""") })
                : throw new HttpRequestException("Connection refused (gateway.test:5152)");
        }
    }
}
