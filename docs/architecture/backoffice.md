# Backoffice

## Contexto

O Ouroboros era exercitado só por HTTP, testes e comandos. A [#121](https://github.com/adnerscarpelini/ouroboros-server/issues/121) criou um web client para apresentar o projeto ao público `Customer`, deixando o backoffice de fora. A [#132](https://github.com/adnerscarpelini/ouroboros-server/issues/132) muda o foco para a visão do funcionário do banco: as funcionalidades com API pronta para telas são administrativas (convites de administrador, integradores e parâmetros), e o cliente passa a ser o **backoffice** do Ouroboros.

O risco de colocar uma interface no monorepo é ela virar atalho para o que a migração para microsserviços removeu: referência a assemblies dos serviços, leitura de banco alheio, publicação direta no broker ou regras de negócio duplicadas. Esta decisão define o backoffice como **consumidor externo dos serviços**, sujeito às mesmas fronteiras de qualquer cliente fora do sistema.

A disponibilidade do projeto está no [estado de implementação](../implementation-status.md). A decisão vale desde a #132 e chegou ao código com a [#133](https://github.com/adnerscarpelini/ouroboros-server/issues/133), que renomeou o projeto para `Ouroboros.Backoffice` e o ligou ao `AdminGateway`; a área autenticada chega com a [#134](https://github.com/adnerscarpelini/ouroboros-server/issues/134).

## Decisão

### Papel

- O backoffice é um **cliente de apresentação** com papel de BFF (Backend for Frontend), em `src/Clients/Ouroboros.Backoffice`, fora de `src/Services`.
- **Não é serviço:** não possui domínio, regras de negócio, banco de negócio, migrations nem contratos de integração próprios.
- **Público:** somente `Admin`, os funcionários do banco, pelo [`AdminGateway`](hosts.md#gateways) e com a audiência `ouroboros-backoffice` ([autenticação](authentication.md#audiências-por-canal)). `Customer` não é atendido; uma interface para clientes será decisão própria.
- **Rede administrativa.** O backoffice é implantado na mesma rede restrita do `AdminGateway` (loopback por padrão) e nunca fica voltado à internet ([camadas de proteção do backoffice](hosts.md#camadas-de-proteção-do-backoffice)). Por isso falar com o `AdminGateway` não o expõe: quem o chama está atrás da mesma restrição, o que resolve o motivo pelo qual a #121 deixou o `Admin` de fora.

### Fronteira com os microsserviços

O backoffice **nunca ultrapassa as fronteiras dos serviços**. Ele se comporta como um navegador ou um integrador externo, com a diferença de guardar os tokens no servidor:

| Permitido | Proibido |
| --- | --- |
| HTTP para o gateway do seu público, por uma única URL base configurável ([`Ouroboros.AdminGateway.Api`](../../src/Gateways/Ouroboros.AdminGateway.Api)) | URL direta de serviço, inclusive em desenvolvimento; o gateway externo |
| Referência ao projeto `Ouroboros.Observability` | Referência a projetos de `src/Services`, `Ouroboros.BuildingBlocks`, `Ouroboros.Messaging` ou `Ouroboros.Hosting` |
| Pacotes de UI, HTTP e autenticação por cookie | EF Core, Npgsql, RabbitMQ.Client e qualquer `ConnectionStrings` |
| Modelos HTTP próprios, espelhando os contratos públicos | `Contracts` dos serviços: são fronteiras de DI internas do proprietário ([estrutura](module-structure.md#visibilidade-dos-tipos)), não schemas HTTP |
| Identificadores públicos (`ExternalId`) | `Id` interno, entidades ou detalhes de persistência |

- **Sem regra de negócio.** Validação na interface é conveniência de usabilidade. A resposta autoritativa é a do serviço, inclusive o [ProblemDetails](error-responses.md) de recusa.
- **Sem decisão de autorização.** O token é opaco para o backoffice: ele não valida JWT nem infere permissões dos claims. Mostrar ou esconder um menu é apresentação; a autorização acontece no serviço proprietário em toda chamada ([autenticação](authentication.md#autorização)).
- **Indisponibilidade.** `502` e `504` do gateway aparecem como serviço indisponível, com o `traceId` para suporte. O backoffice não repete chamadas que alteram estado.
- **Correlação.** As chamadas aos gateways levam o `traceparent` da requisição ([W3C Trace Context](trace-correlation.md)), ligando o clique na interface aos logs dos gateways e dos serviços.

### Tecnologia

- **Blazor Web App com render mode Interactive Server global.** A interface roda no servidor, sobre um circuito SignalR; nenhum código de aplicação nem token vai para o navegador.
- **Login e logout em SSR estático**, por formulário e endpoint. O cookie de sessão só pode ser emitido numa resposta HTTP, e o circuito interativo não tem uma.
- **MudBlazor** como biblioteca de componentes (linha 9.x, compatível com .NET 10), com versão centralizada em `Directory.Packages.props` ([pacotes](module-structure.md#pacotes-nuget)).
- **Identidade visual** ([#124](https://github.com/adnerscarpelini/ouroboros-server/issues/124)): ver [Identidade visual](#identidade-visual).

### Sessão (BFF)

- O login chama `POST /api/v1/admin/identity/sessions` pelo `AdminGateway` e recebe o access token e o refresh token ([login](../identity/login.md)); o canal administrativo só aceita usuários `Admin`. Os dois tokens ficam num **store em memória do servidor**, indexado pela sessão do backoffice.
- O navegador recebe apenas um **cookie HttpOnly, Secure e SameSite** da autenticação do próprio backoffice. Tokens nunca aparecem em cookie legível, storage do navegador ou HTML.
- A renovação usa `POST /api/v1/admin/identity/sessions/refresh` ([renovação](../identity/refresh-session.md)) quando o access token está para expirar, conforme o `accessTokenExpiresAt` devolvido; refresh token recusado encerra a sessão local e leva ao login.
- O logout chama `POST /api/v1/admin/identity/sessions/logout` ([logout](../identity/logout.md)) e limpa o cookie e o store. O access token já emitido vale até expirar, conforme o contrato de Identity.
- O nome exibido no menu vem de `GET /api/v1/admin/identity/me` ([usuário autenticado](../identity/me.md)), sem ler claims do token.
- As chaves de Data Protection, que protegem o cookie, ficam em volume próprio no container, para o cookie continuar válido entre reinícios do processo.

### Estrutura interna

Um único projeto, organizado por funcionalidade, com as pastas de `Features` nomeadas pelos serviços do backend. Quem conhece `src/Services/Identity` encontra as telas em `Features/Identity`.

```text
src/Clients/Ouroboros.Backoffice/
  Program.cs              # ponto de entrada; a composição fica em BackofficeHost.cs
  BackofficeHost.cs       # composição: infraestrutura, Add<Serviço>Feature(), MudBlazor e pipeline
  _Imports.razor          # usings dos componentes, válidos em todas as pastas
  Components/             # App.razor e Routes.razor, exigidos pelo Blazor
  Shell/                  # layout, navegação, rodapé, tema, página inicial (Landing/), erros e reconexão
  Shared/                 # componentes genéricos, sem serviço dono
  Infrastructure/         # pipeline HTTP ao gateway, sessão BFF, tradução de ProblemDetails e opções
  Features/
    Identity/
      Pages/              # telas roteáveis
      Components/         # componentes usados só por Identity
      Client/             # HttpClient tipado para /api/v1/identity via gateway
      Models/             # modelos HTTP próprios
      IdentityFeature.cs  # registro de DI de Identity no backoffice
```

| Origem | Pode usar | Não pode usar |
| --- | --- | --- |
| `Features/<Serviço>` | O próprio serviço, `Shared`, `Infrastructure` e `Shell` (layout) | Outro `Features/<Serviço>`, `Components` e a raiz (a composição usa todas as áreas e viraria ponte entre `Features`) |
| `Shared` | `Shared` e `Infrastructure` | `Features`, `Shell` e `Components` |
| `Infrastructure` | A própria `Infrastructure`, bibliotecas HTTP e de autenticação, `Ouroboros.Observability` | `Features`, `Shared`, `Shell` e `Components` |
| `Shell` | `Shared`, `Infrastructure`, `Components` e rotas em texto para o menu | Tipos de `Features` |
| `Components` | Todas as áreas (`App` e `Routes` montam o roteador e o layout) | Nenhuma restrição de área |
| `BackofficeHost.cs` e `Program.cs` | `Add<Serviço>Feature()` e a infraestrutura | Lógica de tela |

Não existem outras pastas de código: um namespace fora dessas áreas é recusado, para que uma pasta nova não sirva de ponte entre `Features`. A área vem do namespace, então o namespace de cada arquivo C# é o da sua pasta, e os componentes Razor não usam `@namespace`.

- **`Features`, não `Domains`.** O backoffice não tem camada de domínio, e `Domain` já designa a camada de regras dentro de cada serviço (`Ouroboros.Identity.Domain`). Organizar por funcionalidade é o padrão de *feature folders*.
- **Pasta só para serviço existente.** Uma pasta em `Features` existe quando o serviço expõe HTTP pelo gateway e tem telas. Hoje, apenas Identity; Notifications não tem API de negócio. Pastas de Customers ou da fronteira financeira só surgem quando esses serviços existirem, como na [criação de serviços](module-structure.md#criação-de-novos-serviços).
- **Isolamento entre serviços.** Uma tela usa um único serviço, como `type.cross-service` nos serviços ([dependências](layer-dependencies.md#regras-de-tipo)). Telas que combinem dados de mais de um serviço não são permitidas até uma decisão própria (área de composição explícita ou agregação no gateway).
- **Rotas com prefixo do serviço** (`/identity/...`), mostrando o dono da tela como as rotas da API (`/api/v1/identity/...`).
- **Visibilidade.** Clientes HTTP, modelos e serviços do backoffice são `internal` por padrão. Componentes Razor são `public` porque o compilador os gera assim; é a exceção documentada. O marcador `BackofficeEntryPoint` também é público, só para os testes (`WebApplicationFactory`), como nos gateways.
- **Pastas criadas sob demanda.** `Shared` e as subpastas de `Features/Identity` (`Pages`, `Client`, `Models`) surgem com o primeiro componente ou tela que as use; hoje `Features/Identity` tem apenas o ponto de composição `AddIdentityFeature()`.

### Identidade visual

A [#124](https://github.com/adnerscarpelini/ouroboros-server/issues/124) define a identidade visual: tema escuro como padrão, acento laranja e Inter. Ela nasceu para a vitrine do projeto; a [#132](https://github.com/adnerscarpelini/ouroboros-server/issues/132) mantém tokens, contraste, foco, tipografia e tema, e troca o layout de vitrine pelo de uma ferramenta de trabalho.

- **Tokens.** Cores, superfícies, bordas, raios, sombras e durações são custom properties em [`wwwroot/app.css`](../../src/Clients/Ouroboros.Backoffice/wwwroot/app.css), com um conjunto para `[data-theme="dark"]` (padrão) e outro para `[data-theme="light"]`. [`OuroborosTheme`](../../src/Clients/Ouroboros.Backoffice/Shell/OuroborosTheme.cs) repete os valores na paleta MudBlazor, para que menus e popovers da biblioteca sigam a mesma identidade.
- **Acento `#ff6200` e contraste (WCAG 2.2 AA).** Texto branco sobre esse laranja fica em torno de 3:1, abaixo dos 4,5:1 exigidos para texto normal; por isso os botões de acento usam texto quase preto (cerca de 6,6:1). O acento em texto usa `#ff7a26` no tema escuro (cerca de 7,6:1) e `#c2410c` no claro (cerca de 5:1 sobre `#fafafa`); sobre fundos tingidos de laranja, como o selo do destaque, o tema claro usa `#9a3412`. `#ff6200` como texto aparece só em elementos grandes ou decorativos, como o ponto da marca e o início do gradiente do título.
- **Foco visível.** Todo link e botão mostra contorno de 2 px no acento (`#ff6200` no escuro, `#c2410c` no claro, ambos acima de 3:1). A regra tem especificidade maior que o `outline: none` do MudBlazor, inclusive nos itens do menu compacto.
- **Tipografia.** Inter variável servida pelo próprio backoffice ([`wwwroot/fonts`](../../src/Clients/Ouroboros.Backoffice/wwwroot/fonts), licença SIL OFL 1.1 junto do arquivo), com títulos em tamanho fluido (`clamp()`). Nenhuma fonte vem de CDN em tempo de execução.
- **Tema.** [`js/ouroboros.js`](../../src/Clients/Ouroboros.Backoffice/wwwroot/js/ouroboros.js) é carregado no `<head>` e aplica o tema antes da primeira pintura: a escolha salva no `localStorage` do navegador ou, na primeira visita, `prefers-color-scheme`. O botão claro/escuro grava a escolha, e a cor da barra do navegador (`theme-color`) acompanha o tema; não há cookie nem estado no servidor.
- **Layout implementado.** Navegação fixa e translúcida no topo, com menu compacto (MudBlazor) abaixo de 768 px; não há menu lateral enquanto não existir área logada. Página inicial em [`Shell/Landing`](../../src/Clients/Ouroboros.Backoffice/Shell/Landing): destaque com o cartão de um trace de cadastro, fluxo da arquitetura, *bento grid* dos pilares e chamada final. Os textos descrevem apenas fatos documentados, sem métricas que envelheçam.
- **Layout do backoffice ([#132](https://github.com/adnerscarpelini/ouroboros-server/issues/132)).** A vitrine dá lugar à tela de login, e a área autenticada usa menu lateral agrupado por serviço do backend, na mesma ordem de `Features/<Serviço>`, com cabeçalho de página, cartões, tabelas e painel de detalhe. Ações que o serviço protege com reautenticação pedem a senha atual no próprio painel. O padrão e os mockups das telas iniciais estão em [`design/backoffice`](../../design/backoffice); os valores de cor e tipografia continuam vindo dos tokens acima.
- **Movimento.** A entrada das seções ao rolar usa animações guiadas pela rolagem em CSS (`animation-timeline: view()`), sem JavaScript: o conteúdo nunca depende do circuito Blazor para aparecer, e navegadores sem suporte mostram tudo sem animação. Com `prefers-reduced-motion: reduce`, animações, atrasos e transições são desligados. O destaque do topo não tem animação de entrada.
- **Logo.** [`img/logo-mark.png`](../../src/Clients/Ouroboros.Backoffice/wwwroot/img/logo-mark.png) e o favicon derivam do `logo.png` da raiz, com o branco removido por *color to alpha* na resolução original (sem halo nas bordas), para funcionar nos dois temas.

### Execução, configuração e saúde

- Configuração na seção `Backoffice`: `Gateway:BaseUrl` (origem do `AdminGateway`, sem credenciais, caminho, query ou fragmento; padrão `http://127.0.0.1:5152`), `Gateway:Timeout` (até 30 segundos) e `DataProtection:KeysPath`. Valores inválidos, ou qualquer `ConnectionStrings`, impedem a subida com `OptionsValidationException` ([`BackofficeOptionsValidator`](../../src/Clients/Ouroboros.Backoffice/Infrastructure/BackofficeOptionsValidator.cs)).
- O Kestrel escuta em loopback por padrão (`Kestrel:Endpoints:Http:Url` = `http://127.0.0.1:5161`), coerente com a rede administrativa. Só o container do Compose troca para a interface do container, com a porta publicada apenas no loopback do host.
- Um único `HttpClient` nomeado (`gateway`) aponta para essa origem; o `traceparent` da requisição segue nas chamadas.
- `/health/live` responde sem consultar o gateway; `/health/ready` e `/health` consultam o `/health/ready` do gateway, com prazo de 2 segundos, e respondem apenas `{"status":"Healthy"}` ou `{"status":"Unhealthy"}`, como os serviços. O backoffice não referencia `Ouroboros.Hosting`, que reúne mecanismos das APIs dos serviços, e mantém a própria versão desses endpoints ([`BackofficeHealthEndpoints`](../../src/Clients/Ouroboros.Backoffice/Infrastructure/BackofficeHealthEndpoints.cs)).
- Porta `5161` no desenvolvimento e no container; no Compose, serviço e profile `backoffice`, dependente do `admin-gateway`, com volume `backoffice-keys` para as chaves de Data Protection ([operação](../development.md#executar-o-backoffice)).
- No Compose, o `admin-gateway` compartilha a rede do `identity-api` para alcançar o listener administrativo em loopback; por isso o backoffice o chama em `http://identity-api:5152`. O backoffice não recebe o endereço do gateway externo.

### Verificação

As regras desta decisão são verificadas pelos testes de arquitetura ([dependências](layer-dependencies.md#backoffice)):

| Garantia | Regra ou teste |
| --- | --- |
| Projeto em `src/Clients` referencia só `Ouroboros.Observability`, e nenhum projeto o referencia | `project.client-reference`, e `project.service-depends-on-executable`, `project.shared-depends-on-service` ou `project.executable-depends-on-executable` para quem o referenciar |
| Sem pacotes de banco ou broker (EF Core, Npgsql, RabbitMQ.Client, SqlClient) | `project.client-package` |
| Nenhum tipo de serviço, executável, banco ou broker usado no código | `type.client-backend-dependency` |
| Um `Features/<Serviço>` não usa outro | `type.client-cross-feature` |
| `Shared`, `Infrastructure` e `Shell` respeitam a tabela de pastas | `type.client-area` |
| Nenhum código fora das áreas conhecidas; namespace igual à pasta, sem `@namespace` nos componentes | `type.client-unknown-area` e `Backoffice_namespaces_match_their_folders` |
| Subida recusada com gateway inválido ou connection strings; health sanitizado; loopback e `AdminGateway` como padrões; Dockerfile não-root versionado; Compose sem banco, broker ou gateway externo, com destino derivado do `admin-gateway`; imagem na CI | [`BackofficeArchitectureTests`](../../tests/Ouroboros.ArchitectureTests/BackofficeArchitectureTests.cs) |

## Alternativas consideradas

| Alternativa | Motivo de não adotar |
| --- | --- |
| WPF | Só Windows e exige instalar o executável e ter os serviços acessíveis: inadequado para apresentação por link |
| .NET MAUI | Mesmo problema de distribuição; só se justificaria com objetivo mobile |
| Blazor WebAssembly ou SPA JavaScript | Tokens ou chamadas no navegador exigiriam um BFF de qualquer forma; SPA JavaScript foge da stack .NET do projeto |
| Fluent UI Blazor | Mantida pela Microsoft, mas a v5 foi reescrita recentemente, com migração a partir da v4; MudBlazor oferece catálogo maior (DataGrid, Charts) em linha estável |
| Tokens no cookie cifrado | Sobrevive a reinícios, mas a renovação acontece dentro do circuito interativo, que não consegue reescrever o cookie |
| Um projeto por serviço (Razor Class Library) | Complexidade sem ganho num cliente único; os serviços também organizam camadas como pastas de um projeto |
| Cliente atendendo Customer e Admin | Expõe o público administrativo num executável voltado à internet, contrariando a restrição de loopback do `AdminGateway` |
| Público `Customer` pelo gateway externo, sem backoffice (decisão original da #121) | Revista pela #132: o foco do projeto é a operação pelo funcionário do banco, e as funcionalidades com API pronta para telas são administrativas (convites, integradores, parâmetros) |
| Manter o cliente de `Customer` e criar um segundo cliente para o backoffice | Dois executáveis de interface sem telas de cliente planejadas; o canal de `Customer` será decisão própria quando houver funcionalidade para ele |

## Consequências

- O backoffice depende apenas dos contratos HTTP públicos: uma mudança de contrato em um serviço afeta o backoffice como afetaria qualquer consumidor externo, e não por compilação.
- Os modelos HTTP são duplicados no cliente. É o custo aceito para não acoplar o backoffice aos assemblies dos serviços.
- Reiniciar o backoffice encerra as sessões, porque o store de tokens é em memória. Aceito para um projeto de estudo; várias réplicas exigiriam store distribuído.
- O circuito Interactive Server mantém estado por usuário no servidor e depende da conexão SignalR; queda da conexão interrompe a interação até reconectar.
- As fronteiras desta decisão são verificadas por testes de arquitetura e por validação de opções na subida desde a criação do projeto ([#122](https://github.com/adnerscarpelini/ouroboros-server/issues/122)); ver [Verificação](#verificação).
- A preferência de tema fica só no navegador de cada visitante; ela não acompanha a pessoa entre dispositivos.
- Não há interface para clientes do banco: o público `Customer` continua exercitado por HTTP pelo gateway externo até uma decisão própria.
- O backoffice não fica acessível pela internet. A apresentação pública do projeto passa a ser o [README](../../README.md) com os [mockups](../../design/backoffice); demonstrações rodam localmente, com o `AdminGateway` em loopback.

## Referências

- [Microsoft: cenários adicionais de segurança em Blazor](https://learn.microsoft.com/aspnet/core/blazor/security/additional-scenarios): tokens mantidos no servidor e obtidos no SSR estático para uso na renderização interativa.
- [Microsoft: Blazor Web App com OpenID Connect](https://learn.microsoft.com/aspnet/core/blazor/security/blazor-web-app-with-oidc): variantes com e sem o padrão BFF.
- [Duende: BFF e Blazor](https://docs.duendesoftware.com/bff/fundamentals/blazor/): modelo em que os tokens não saem do servidor; o produto não é adotado.
- [MudBlazor](https://github.com/MudBlazor/MudBlazor) e [Fluent UI Blazor](https://github.com/microsoft/fluentui-blazor).

## Origem

[#121](https://github.com/adnerscarpelini/ouroboros-server/issues/121) (decisão de arquitetura e fronteiras do web client), [#122](https://github.com/adnerscarpelini/ouroboros-server/issues/122) (projeto, health, imagem, Compose e regras de arquitetura), [#124](https://github.com/adnerscarpelini/ouroboros-server/issues/124) (identidade visual) [#132](https://github.com/adnerscarpelini/ouroboros-server/issues/132) (redefinição como backoffice administrativo e padrão visual) e [#133](https://github.com/adnerscarpelini/ouroboros-server/issues/133) (renome para `Ouroboros.Backoffice` e ligação ao `AdminGateway`).

[Voltar à arquitetura](README.md)
