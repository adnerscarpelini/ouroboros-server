# Backoffice

## Contexto

O Ouroboros era exercitado só por HTTP, testes e comandos. A [#121](https://github.com/adnerscarpelini/ouroboros-server/issues/121) criou um web client para apresentar o projeto ao público `Customer`, deixando o backoffice de fora. A [#132](https://github.com/adnerscarpelini/ouroboros-server/issues/132) muda o foco para a visão do funcionário do banco: as funcionalidades com API pronta para telas são administrativas (convites de administrador, integradores e parâmetros), e o cliente passa a ser o **backoffice** do Ouroboros.

O risco de colocar uma interface no monorepo é ela virar atalho para o que a migração para microsserviços removeu: referência a assemblies dos serviços, leitura de banco alheio, publicação direta no broker ou regras de negócio duplicadas. Esta decisão define o backoffice como **consumidor externo dos serviços**, sujeito às mesmas fronteiras de qualquer cliente fora do sistema.

A disponibilidade do projeto está no [estado de implementação](../implementation-status.md). A decisão vale desde a #132 e chegou ao código com a [#133](https://github.com/adnerscarpelini/ouroboros-server/issues/133), que renomeou o projeto para `Ouroboros.Backoffice` e o ligou ao `AdminGateway`; a [#134](https://github.com/adnerscarpelini/ouroboros-server/issues/134) trouxe o login administrativo, a sessão BFF e o layout autenticado; a [#135](https://github.com/adnerscarpelini/ouroboros-server/issues/135), a primeira tela de dados, os [parâmetros de Identity](#parâmetros-de-identity); a [#137](https://github.com/adnerscarpelini/ouroboros-server/issues/137), os [convites de administrador](#convites-de-administrador); e a [#139](https://github.com/adnerscarpelini/ouroboros-server/issues/139), os [integradores](#integradores).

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

- **Blazor Web App com render mode Interactive Server.** A interface roda no servidor, sobre um circuito SignalR; nenhum código de aplicação nem token vai para o navegador. O modo é escolhido por página em [`App.razor`](../../src/Clients/Ouroboros.Backoffice/Components/App.razor): interativo em todas, exceto nas marcadas com `[ExcludeFromInteractiveRouting]`.
- **Login, erro e 404 em SSR estático**, e logout por formulário e endpoint. O cookie de sessão só pode ser emitido ou apagado numa resposta HTTP, e o circuito interativo não tem uma.
- **MudBlazor** como biblioteca de componentes (linha 9.x, compatível com .NET 10), com versão centralizada em `Directory.Packages.props` ([pacotes](module-structure.md#pacotes-nuget)).
- **Identidade visual** ([#124](https://github.com/adnerscarpelini/ouroboros-server/issues/124)): ver [Identidade visual](#identidade-visual).

### Sessão (BFF)

Implementada em [`Infrastructure/Session`](../../src/Clients/Ouroboros.Backoffice/Infrastructure/Session) pela [#134](https://github.com/adnerscarpelini/ouroboros-server/issues/134).

- **Login.** A tela `/login` envia e-mail e senha a `POST /api/v1/admin/identity/sessions` pelo `AdminGateway` ([login](../identity/login.md)). O canal administrativo só aceita `Admin`: um `Customer` recebe o mesmo `401` de credencial inválida. A recusa mostra o `title` do ProblemDetails do serviço ("E-mail ou senha inválidos."), sem revelar se o e-mail existe; a senha digitada não volta no HTML da resposta. Com sucesso, o par de tokens vai para o **store em memória** do servidor ([`SessionTokenStore`](../../src/Clients/Ouroboros.Backoffice/Infrastructure/Session/SessionTokenStore.cs)), sob uma chave aleatória de 32 bytes, e o navegador é redirecionado ao destino pedido (`returnUrl`, aceito só como caminho local) ou à [visão geral](#implementação-da-visão-geral), em `/`.
- **Cookie.** O navegador recebe só o cookie `ouroboros-backoffice`, da autenticação por cookie do ASP.NET Core, protegido por Data Protection e com uma única informação: a chave da sessão no store. É `HttpOnly`, `SameSite=Strict`, de sessão do navegador (sem `Expires`) e expira com o refresh token; é `Secure` fora do ambiente `Development` e, em `Development`, segue o esquema da requisição. Tokens nunca aparecem em cookie, storage do navegador ou HTML, nem no estado persistido para o circuito.
- **Rotas internas.** Toda página exige sessão (`[Authorize]` em [`_Imports.razor`](../../src/Clients/Ouroboros.Backoffice/_Imports.razor)), salvo login, erro e 404, com `[AllowAnonymous]`. Uma requisição HTTP sem sessão é redirecionada para `/login?returnUrl=...`; uma navegação no circuito cai no `NotAuthorized` do `AuthorizeRouteView`, que recarrega no login.
- **Renovação.** Quando faltam até 1 minuto para o `accessTokenExpiresAt` devolvido pelo Identity, o backoffice troca o refresh token em `POST /api/v1/admin/identity/sessions/refresh` ([renovação](../identity/refresh-session.md)) antes de usar o access token. A conferência acontece a cada requisição HTTP com o cookie, a cada navegação no circuito e antes de cada chamada autenticada. A renovação é serializada por sessão: o refresh token é de uso único, e duas renovações simultâneas com o mesmo token fariam o Identity revogar a sessão inteira ([reuso](../identity/refresh-token-reuse.md)). Refresh recusado encerra a sessão local e leva ao login; gateway indisponível na renovação não encerra a sessão enquanto o access token atual valer.
- **Usuário.** O cartão do usuário mostra o e-mail e o papel devolvidos por `GET /api/v1/admin/identity/me` ([usuário autenticado](../identity/me.md)), chamado com o access token do store, sem ler claims do token. O contrato não tem nome de exibição: o e-mail identifica o administrador, e as iniciais do avatar vêm da sua parte local. `401` no `/me` (usuário inativo, sem o papel `Admin` ou sessão revogada) encerra a sessão.
- **Chamadas das telas.** Uma tela chama o gateway por `BackofficeSession.CallAsync`, que entrega o access token do store (renovado se estiver perto de expirar) e devolve o resultado; o cliente HTTP da tela põe o token no `Authorization` e não o guarda. Sessão encerrada (refresh recusado ou store limpo) leva ao login. Um `401` do serviço também encerra a sessão, exceto o de reautenticação: numa ação protegida pela senha atual, o `401` com `type` [`invalid-credentials`](../errors/identity.md#invalid-credentials) é a recusa da senha, mostrada na tela, e a sessão continua. O envio, a leitura do ProblemDetails (`type`, `title`, `detail` ou as mensagens de `errors`) e a indisponibilidade ficam em [`GatewayHttp`](../../src/Clients/Ouroboros.Backoffice/Infrastructure/GatewayHttp.cs), comum às rotas de sessão e aos clientes das telas.
- **Revalidação do circuito.** O circuito guarda o usuário lido do cookie na abertura; a cada minuto, confere se a sessão ainda existe no store (logout em outra aba, refresh recusado ou reinício do processo) e, se não existir, leva ao login.
- **Logout.** O botão Sair envia um formulário `POST /logout` com token antiforgery (sem ele, `400`). O endpoint chama `POST /api/v1/admin/identity/sessions/logout` ([logout](../identity/logout.md)) com o refresh token, remove a sessão do store, apaga o cookie e redireciona ao login. Falha no logout remoto é registrada em log e não mantém a sessão local; o access token já emitido vale até expirar, conforme o contrato de Identity.
- **Indisponibilidade.** Conexão recusada, prazo esgotado (`Backoffice:Gateway:Timeout`), `502`, `503` e `504` aparecem como "Serviço indisponível", com o `traceId` do ProblemDetails do gateway ou, sem ele, o da requisição do backoffice, que é o mesmo propagado pelo `traceparent`.
- **Logs.** Nenhum log do backoffice inclui tokens, senha ou a chave da sessão; o record dos tokens omite os valores em `ToString`.

### Estrutura interna

Um único projeto, organizado por funcionalidade, com as pastas de `Features` nomeadas pelos serviços do backend. Quem conhece `src/Services/Identity` encontra as telas em `Features/Identity`.

```text
src/Clients/Ouroboros.Backoffice/
  Program.cs              # ponto de entrada; a composição fica em BackofficeHost.cs
  BackofficeHost.cs       # composição: infraestrutura, Add<Serviço>Feature(), MudBlazor e pipeline
  _Imports.razor          # usings dos componentes, válidos em todas as pastas
  Components/             # App.razor e Routes.razor, exigidos pelo Blazor
  Shell/                  # login, layouts (autenticado e público), menu lateral e seus contadores, cartão do usuário, tema, erros e reconexão
  Shared/                 # componentes genéricos, sem serviço dono (alerta de ProblemDetails)
  Infrastructure/         # envio HTTP ao gateway, tradução de ProblemDetails, opções e health
    Session/              # sessão BFF: store de tokens, rotas de sessão de Identity, renovação, cookie e logout
  Features/
    Identity/
      Pages/              # telas roteáveis (Parameters, AdminInvitations e ApiClients, com o código em .razor.cs)
      Components/         # componentes e estado de tela usados só por Identity
      Client/             # um cliente HTTP por funcionalidade, sobre GatewayHttp (ParametersClient, AdminInvitationsClient, ApiClientsClient)
      Models/             # modelos próprios, espelhando o contrato HTTP (CursorPage, SystemParameter, AdminInvitation, ApiClient)
      IdentityFeature.cs  # registro de DI de Identity no backoffice
```

| Origem | Pode usar | Não pode usar |
| --- | --- | --- |
| `Features/<Serviço>` | O próprio serviço, `Shared`, `Infrastructure` e `Shell` (layout e contadores do menu) | Outro `Features/<Serviço>`, `Components` e a raiz (a composição usa todas as áreas e viraria ponte entre `Features`) |
| `Shared` | `Shared` e `Infrastructure` | `Features`, `Shell` e `Components` |
| `Infrastructure` | A própria `Infrastructure`, bibliotecas HTTP e de autenticação, `Ouroboros.Observability` | `Features`, `Shared`, `Shell` e `Components` |
| `Shell` | `Shared`, `Infrastructure`, `Components` e rotas em texto para o menu | Tipos de `Features` |
| `Components` | Todas as áreas (`App` e `Routes` montam o roteador e o layout) | Nenhuma restrição de área |
| `BackofficeHost.cs` e `Program.cs` | `Add<Serviço>Feature()` e a infraestrutura | Lógica de tela |

Não existem outras pastas de código: um namespace fora dessas áreas é recusado, para que uma pasta nova não sirva de ponte entre `Features`. A área vem do namespace, então o namespace de cada arquivo C# é o da sua pasta, e os componentes Razor não usam `@namespace`.

- **`Features`, não `Domains`.** O backoffice não tem camada de domínio, e `Domain` já designa a camada de regras dentro de cada serviço (`Ouroboros.Identity.Domain`). Organizar por funcionalidade é o padrão de *feature folders*.
- **Pasta só para serviço existente.** Uma pasta em `Features` existe quando o serviço expõe HTTP pelo gateway e tem telas. Hoje, apenas Identity; Notifications não tem API de negócio. Pastas de Customers ou da fronteira financeira só surgem quando esses serviços existirem, como na [criação de serviços](module-structure.md#criação-de-novos-serviços).
- **Isolamento entre serviços.** Uma tela usa um único serviço, como `type.cross-service` nos serviços ([dependências](layer-dependencies.md#regras-de-tipo)). A única página que reúne mais de um serviço é a [visão geral](#visão-geral). Ela fica no `Shell` e não conhece nenhum serviço: cada `Features/<Serviço>` contribui os próprios cartões, pelo mesmo mecanismo dos contadores do menu. Outra tela que combine serviços exige decisão própria.
- **Rotas com prefixo do serviço** (`/identity/...`), mostrando o dono da tela como as rotas da API (`/api/v1/identity/...`).
- **Visibilidade.** Clientes HTTP, modelos e serviços do backoffice são `internal` por padrão. Componentes Razor são `public` porque o compilador os gera assim; é a exceção documentada. Por isso um parâmetro de componente (`[Parameter]`) usa só tipos públicos, como texto e números (`ProblemAlert` recebe título, detalhe e `traceId`, não o `GatewayProblem`), e o estado com modelos internos fica no código da página, em campos privados. Pelo mesmo motivo, o estado pré-renderizado usa `PersistentComponentState` diretamente: `[PersistentState]` exige propriedade pública. O marcador `BackofficeEntryPoint` também é público, só para os testes (`WebApplicationFactory`), como nos gateways; o projeto declara `InternalsVisibleTo` para `Ouroboros.ArchitectureTests`, que testa clientes e estado de tela diretamente.
- **Pastas criadas sob demanda.** Uma pasta surge com o primeiro tipo que a use. Desde a #135 existem `Shared` (alerta de ProblemDetails; desde a #152, também o corpo dos cartões da visão geral e os formatos comuns) e, em `Features/Identity`, `Pages`, `Components`, `Client` e `Models`, com a tela de parâmetros; cada tela de Identity acrescenta o próprio cliente em `Client` e o registra em `AddIdentityFeature()`, como a de convites (#137) e a de integradores (#139).
- **Contadores do menu.** O menu fica em `Shell`, que não usa tipos de `Features`. Um item com contador declara a interface [`IMenuBadgeSource`](../../src/Clients/Ouroboros.Backoffice/Shell/MenuBadges.cs) em `Shell` (rota do item e contagem), e a `Feature` dona da tela a implementa e a registra no próprio `Add<Serviço>Feature()`: a dependência aponta de `Features` para `Shell`, como a tabela permite. [`MenuBadges`](../../src/Clients/Ouroboros.Backoffice/Shell/MenuBadges.cs), com escopo do circuito, reúne as fontes; o menu lê as contagens na pré-renderização, leva-as ao circuito pelo estado persistido e as relê quando uma tela chama `InvalidateAsync` depois de uma ação. Sem contagem (gateway indisponível), o item aparece sem contador.

### Visão geral

Decidida pela [#140](https://github.com/adnerscarpelini/ouroboros-server/issues/140) e implementada pela [#152](https://github.com/adnerscarpelini/ouroboros-server/issues/152) com os indicadores de Identity que já tinham fonte ([implementação](#implementação-da-visão-geral)). Os cartões de clientes e de sessões estão previstos na [#153](https://github.com/adnerscarpelini/ouroboros-server/issues/153).

**Contexto.** O [mockup da visão geral](../../design/backoffice/visao-geral.png) reúne indicadores de Identity (clientes, sessões, convites, integradores e auditoria), de Notifications (entregas e retomadas) e a saúde dos serviços. A regra de pastas não permite que uma tela combine serviços, e o gateway é fino por decisão: não agrega nem orquestra chamadas ([gateways](hosts.md#fronteira-fina-sem-banco-regras-de-domínio-ou-orquestração-síncrona)). Além disso, várias fontes não existem: Identity não expõe contagens, a autoria das ações administrativas está espalhada por entidade e Notifications não tem API de negócio.

**Decisão.** A composição acontece no backoffice, que já é o BFF, por **cartões contribuídos por cada Feature e hospedados no `Shell`**:

- O `Shell` declara dois contratos de apresentação:
  - `IOverviewCard`: título, ordem e tipo do componente do cartão;
  - `IPendingActionSource`: itens do bloco "Exige sua ação", com texto, prazo e rota.
- Cada `Features/<Serviço>` implementa esses contratos e os registra no próprio `Add<Serviço>Feature()`, como faz com [`IMenuBadgeSource`](../../src/Clients/Ouroboros.Backoffice/Shell/MenuBadges.cs). A dependência aponta de `Features` para `Shell`, e o `Shell` só recebe um `Type` e textos.
- A página, na rota `/`, renderiza os cartões por `DynamicComponent` e ordena as pendências por prazo. Ela não conhece contratos de serviço nem aplica regra de negócio.
- **Cada cartão carrega e falha sozinho.** Ele chama apenas o serviço da sua Feature pelo `AdminGateway`, com o próprio estado de carregamento. Uma indisponibilidade aparece como "Serviço indisponível", com o `traceId`, só naquele cartão; os demais continuam.
- **Fontes.** Um cartão usa primeiro as rotas que o serviço já expõe. Um dado novo vem de uma rota de leitura do próprio serviço, orientada ao recurso (resumo de contas, resumo de sessões), e não de um "resumo da tela". Essas rotas ficam sob o prefixo que o gateway já encaminha e não mudam o gateway.
- Nenhuma regra de arquitetura muda: `type.client-area` já impede o `Shell` de usar tipos de Features, e `type.client-cross-feature` continua impedindo uma Feature de usar outra.

**Indicadores da primeira versão.**

| Indicador | Fonte | Situação |
| --- | --- | --- |
| Convites pendentes: total dentro do prazo, quantos aguardam o administrador atual (`canDecide`) e quantos expiram em menos de 6 horas | [Listagem de convites](../identity/admin-invitations.md#listagem-administrativa) | Implementado na [#152](https://github.com/adnerscarpelini/ouroboros-server/issues/152) |
| Integradores ativos e desativados nos últimos 7 dias | [Listagem de integradores](../identity/api-clients.md#listagem-administrativa), com `active=true` e `active=false`, seguindo o cursor | Implementado na #152 |
| Exige sua ação: convites decidíveis pelo administrador atual, do menor prazo para o maior | Listagem de convites | Implementado na #152 |
| Clientes ativos e cadastros nos últimos 7 dias (contas de Identity com papel `Customer`, não o perfil do futuro Customers) | Rota nova de Identity, [#150](https://github.com/adnerscarpelini/ouroboros-server/issues/150) | Cartão na [#153](https://github.com/adnerscarpelini/ouroboros-server/issues/153) |
| Sessões ativas por papel e contas bloqueadas agora | Rota nova de Identity, [#151](https://github.com/adnerscarpelini/ouroboros-server/issues/151) | Cartão na #153 |

Ficam fora da primeira versão:

- **"Bloqueios por falha de senha hoje".** Identity guarda só o `locked_until` atual ([bloqueio](../identity/account-lockout.md)), sem histórico, então o indicador vira "contas bloqueadas agora".
- **Atividade auditada e "Exportar auditoria".** Não existe trilha unificada; o modelo é decisão da [#154](https://github.com/adnerscarpelini/ouroboros-server/issues/154).
- **Entregas de e-mail e a ação "Retomar".** Exigem API administrativa em Notifications, um destino no `AdminGateway` e decidir se a retomada, hoje um script SQL auditado, pode ser feita por HTTP. São decisões da [#155](https://github.com/adnerscarpelini/ouroboros-server/issues/155).
- **Saúde dos serviços.** É observabilidade, não tela de negócio. Expô-la pelo gateway revelaria detalhes internos, e a latência (p95) pede métricas, que pertencem ao [pipeline de diagnósticos](diagnostics-pipeline.md). Cada cartão já mostra a indisponibilidade do seu serviço.
- **Saudação com nome.** O contrato de [`/me`](../identity/me.md) não tem nome de exibição.

**Alternativas consideradas.**

| Alternativa | Motivo de não adotar |
| --- | --- |
| Agregação no `AdminGateway` ([Gateway Aggregation](https://learn.microsoft.com/azure/architecture/patterns/gateway-aggregation)) | Contraria o gateway fino documentado, exigiria um destino por serviço nas opções do gateway e acoplaria os serviços pela borda. A própria Microsoft recomenda pôr a agregação num serviço atrás do gateway, e aqui esse papel já é do backoffice |
| Área `Features/Overview` autorizada a usar contratos HTTP de vários serviços | Criaria uma pasta que não é serviço e que conhece o contrato de todos, mudando a cada serviço novo. Exigiria exceção em `type.client-cross-feature`, uma área nova e o fim da regra "pasta só para serviço existente" |
| Um endpoint de resumo por serviço e um cartão por serviço | Levaria o formato da tela para dentro do serviço, e um cartão por serviço não corresponde aos indicadores do mockup, que são por conceito (convites, integradores). A decisão mantém o isolamento por cartão, mas com cartões por Feature e rotas orientadas a recurso |
| Read model assíncrono, projetado por eventos num serviço de consulta | Exigiria eventos de toda mudança e um serviço novo, sem volume que o justifique |

**Consequências.**

- Um serviço novo entra na visão geral registrando seus cartões no próprio `Add<Serviço>Feature()`, sem mudar a página.
- O backoffice faz uma chamada por cartão, e algumas contagens leem todas as páginas de uma listagem (convites e integradores), como o contador do menu. Isso é aceito para o volume de estudo; uma rota de contagem do serviço substitui a leitura quando o volume pedir.
- A visão geral pode ficar parcialmente disponível. Cada cartão mostra a própria indisponibilidade, em vez de a página falhar inteira.
- Os números podem divergir por segundos entre cartões, porque cada um lê o seu serviço num instante diferente.

**Referências.** [Microsoft: Gateway Aggregation](https://learn.microsoft.com/azure/architecture/patterns/gateway-aggregation) (não acoplar serviços pelo gateway, agregação atrás dele e resposta parcial decidida de forma explícita); [Sam Newman: Backends For Frontends](https://samnewman.io/patterns/architectural/bff/) (o BFF compõe as chamadas de uma interface e degrada a parte cuja dependência falhou); [AWS: BFF em micro-frontends](https://docs.aws.amazon.com/prescriptive-guidance/latest/micro-frontends-aws/api-integration-data-fetching.html) (cada parte da interface pertence a um contexto); [Backstage: página inicial](https://backstage.io/docs/getting-started/homepage) (a home controla o grid, e cada plugin contribui os próprios widgets).

#### Implementação da visão geral

Implementada pela [#152](https://github.com/adnerscarpelini/ouroboros-server/issues/152) em [`Shell/Overview.razor`](../../src/Clients/Ouroboros.Backoffice/Shell/Overview.razor), na rota `/` e no item Visão geral do menu, que substituiu o antigo Início e a página que explicava a sessão.

- **Contratos.** [`OverviewContributions.cs`](../../src/Clients/Ouroboros.Backoffice/Shell/OverviewContributions.cs) declara `IOverviewCard` (título, ordem e `Type` do componente) e `IPendingActionSource`, que devolve `PendingAction` (texto, contexto, prazo, rota e rótulo da ação) ou o problema da fonte. `AddIdentityFeature()` registra dois cartões e uma fonte de pendências, como faz com `IMenuBadgeSource`.
- **Página.** Ordena os cartões por `Order` e põe cada um numa seção com o título, renderizando o componente por `DynamicComponent` dentro de um `ErrorBoundary`. Lê as fontes de pendências, junta os itens e os ordena do menor prazo para o maior, com o prazo restante no formato curto dos convites (`expira em 5h 42m`). Uma fonte que falha mostra o próprio alerta, e as demais continuam listadas. Sem itens nem falhas, o bloco informa "Nenhuma pendência exige sua ação agora.".
- **Cartões de Identity**, em `Features/Identity/Components`, com os cálculos em [`IdentityOverview`](../../src/Clients/Ouroboros.Backoffice/Features/Identity/Components/IdentityOverview.cs):
  - **Convites pendentes** (ordem 30): lê todos os `PendingApproval` seguindo o cursor. Mostra o total dentro do prazo, quantos têm `canDecide` ("aguardam sua decisão") e quantos expiram em menos de 6 horas, em âmbar quando há algum.
  - **Integradores ativos** (ordem 40): lê `active=true` e `active=false` seguindo o cursor, porque a listagem é ordenada pela criação e não tem total. Mostra os ativos e os desativados com `deactivatedAt` nos últimos 7 dias.
  - As ordens 10 e 20 ficam para os cartões de clientes e sessões da #153, na posição do mockup.
- **Exige sua ação.** [`DecidableInvitationsActions`](../../src/Clients/Ouroboros.Backoffice/Features/Identity/Components/DecidableInvitationsActions.cs) lista os convites com `canDecide` como "Aprovar convite de <e-mail>", com o solicitante, e "Revisar" leva a `identity/admin-invitations?id=<id>`, que abre o convite no painel da tela de convites.
- **Falha isolada.** Cada cartão chama o serviço pela sessão (`BackofficeSession.CallAsync`) e guarda o próprio resultado. A indisponibilidade aparece só naquele cartão, como "Serviço indisponível" com o `traceId`, pelo corpo comum [`OverviewIndicator`](../../src/Clients/Ouroboros.Backoffice/Shared/OverviewIndicator.razor). Uma recusa do serviço aparece com o título do ProblemDetails. O `ErrorBoundary` contém uma exceção inesperada no cartão que a lançou.
- **Pré-renderização.** Cartões e pendências seguem para o circuito pelo estado persistido, sem nova chamada quando o circuito assume a página. Uma carga de `/` faz três leituras dos pendentes (contador do menu, cartão e pendências), uma por consumidor, para que cada um falhe sozinho, além das duas listagens de integradores.
- **Formatos.** [`DisplayFormat`](../../src/Clients/Ouroboros.Backoffice/Shared/DisplayFormat.cs), em `Shared`, reúne o prazo restante (antes só em `InvitationDisplay`), a contagem com ponto de milhar (`12.480`) e singular ou plural, sem procurar cultura, para uso pelo `Shell` e pelas `Features`.
- **Clientes.** `ApiClientsClient.ListAsync` passou a aceitar o filtro `active`. Os dois clientes de Identity ganharam `ListAllAsync`, que segue o cursor por `CursorPage<T>.ReadAllAsync` e para na primeira página com problema ou num cursor que não avança.

As diferenças em relação ao mockup estão no [padrão visual](../../design/backoffice/README.md#telas-iniciais).

### Telas

#### Parâmetros de Identity

Implementada pela [#135](https://github.com/adnerscarpelini/ouroboros-server/issues/135) em [`Features/Identity/Pages/Parameters.razor`](../../src/Clients/Ouroboros.Backoffice/Features/Identity/Pages/Parameters.razor), na rota `/identity/parameters` e no item Parâmetros do grupo Identity do menu. Usa as rotas administrativas de [parâmetros de Identity](../identity/parameters.md) pelo `AdminGateway`, com o cliente [`ParametersClient`](../../src/Clients/Ouroboros.Backoffice/Features/Identity/Client/ParametersClient.cs). Não cria nem exclui parâmetros, não altera a descrição e não mostra parâmetros de outros serviços.

- **Lista.** `GET /api/v1/admin/settings/parameters?limit=100`, a página máxima do [cursor](cursor-pagination.md), agrupada pelo prefixo da chave (a chave sem o último segmento: `Identity:Lockout`), na ordem da listagem. Prefixos conhecidos aparecem com rótulo (Bloqueio de conta, Cadastro, Recuperação de senha, Convites de administrador); um prefixo novo aparece com o próprio nome. Cada linha mostra chave, descrição, tipo, valor e revisão (`r4`); a chave quebra a linha em vez de ser cortada, e a descrição fica em até duas linhas, com o texto completo no `title`. "Carregar mais" aparece enquanto o serviço responde `hasMore`.
- **Valores sensíveis.** A API devolve o valor em texto e só informa `isSensitive`. O cliente descarta o valor de todo parâmetro e de toda revisão sensível ao ler a resposta, então ele não chega a componentes, ao estado persistido no HTML nem ao circuito: lista, painel e histórico mostram `••••••` (para leitor de tela, "valor sensível oculto"). O campo de novo valor de um sensível começa vazio, com a orientação de informar o valor completo.
- **Detalhe.** Escolher uma linha leva a `?key=<chave>`, então o painel abre também por endereço. Mostra chave, descrição, tipo, revisão, selo Sensível, valor atual, padrão de validação (quando houver) e a última alteração. O autor é o `ExternalId` encurtado no meio (`0192f…a7b0`, completo no `title`), porque a API não devolve nome; sem autor, "pelo sistema" (criação por migration). Instantes aparecem em UTC (`05/12/2026 19:57 UTC`), porque o servidor não conhece o fuso do navegador, num formato fixo da cultura invariante: a imagem do container roda em modo de globalização invariante, sem `pt-BR`, e o teste `Backoffice_code_does_not_look_up_named_cultures` recusa a busca de culturas nomeadas no backoffice.
- **Histórico.** `GET .../{key}/history?limit=100`, com a chave codificada no segmento, do mais recente para o mais antigo: revisão, valor anterior → novo (criação na revisão 0), nova descrição quando ela mudou, autor e instante; "Carregar mais" enquanto houver.
- **Alteração.** Novo valor e senha atual, com validação de conveniência (campos obrigatórios e senha até 1024 caracteres). `PUT .../{key}` envia `revision` (a lida pela tela), `currentPassword` e `value`, sem descrição. A senha sai do estado a cada tentativa, salva ou recusada. O estado do painel fica em [`ParameterEdit`](../../src/Clients/Ouroboros.Backoffice/Features/Identity/Components/ParameterEdit.cs).

| Resposta do serviço | Tela |
| --- | --- |
| `204` | Relê o parâmetro pela listagem e o histórico: a nova revisão aparece na linha, no painel e no topo do histórico, com o aviso "Revisão N salva." |
| `400` | Alerta com o título e a regra do serviço (por exemplo, "Parâmetro inválido." e "deve ser um número inteiro"); o valor digitado fica no campo |
| `401` com `type` `invalid-credentials` | Alerta com a recusa genérica do serviço ("E-mail ou senha inválidos."); nada muda e a sessão continua |
| `409` | Aviso de que outro administrador alterou o parâmetro, com o valor atual (mascarado se sensível) e a revisão nova; linha, painel e histórico são relidos, o valor digitado fica no campo e um novo envio usa a revisão nova |
| `429`, `404` e outras recusas | Alerta com o título do ProblemDetails |
| Indisponibilidade | "Serviço indisponível", com o `traceId` |

Lista e histórico lidos na pré-renderização seguem para o circuito no estado persistido (`PersistentComponentState`), sem nova chamada ao gateway quando o circuito assume a página.

#### Convites de administrador

Implementada pela [#137](https://github.com/adnerscarpelini/ouroboros-server/issues/137) em [`Features/Identity/Pages/AdminInvitations.razor`](../../src/Clients/Ouroboros.Backoffice/Features/Identity/Pages/AdminInvitations.razor), na rota `/identity/admin-invitations` e no item Convites do grupo Identity do menu. Usa as rotas de [convites de administrador](../identity/admin-invitations.md) pelo `AdminGateway`, com o cliente [`AdminInvitationsClient`](../../src/Clients/Ouroboros.Backoffice/Features/Identity/Client/AdminInvitationsClient.cs). A página de conclusão do convite pelo convidado não faz parte do backoffice.

- **Abas.** Uma por estado do filtro `status` da [listagem](../identity/admin-invitations.md#listagem-administrativa), na ordem do fluxo: Aguardando aprovação (`PendingApproval`, padrão), Aguardando o convidado (`Approved`), Concluídos, Recusados e Expirados. A aba fica na URL (`?status=`); valor desconhecido abre a padrão. Como a API filtra um estado por vez, recusados e expirados ficam em abas separadas, e as abas não mostram contagem: contar todos os estados exigiria ler todas as páginas de cada um.
- **Lista.** `GET /api/v1/admin/identity/admin-invitations?limit=100&status=<aba>`, do mais novo para o mais antigo, com "Carregar mais" enquanto houver `hasMore`. Cada linha mostra as iniciais e o e-mail do convidado, o solicitante, a criação em UTC e um selo: "Aguardando você" quando `canDecide`, "Aguardando aprovação" nas demais pendências (com "expira em 5h 42m"), "Link enviado" ou "Link vencido" nos aprovados, "Concluído", "Recusado" e "Expirado".
- **Link vencido.** Um convite aprovado cujo link venceu continua `Approved` na API. A tela compara `linkExpiresAt` com o instante atual e mostra o selo "Link vencido", "vencido em" no lugar de "válido até" e a etapa "Link vencido sem conclusão do cadastro" na linha do tempo.
- **Detalhe.** Escolher uma linha leva a `?id=<ExternalId>`; um convite de outra aba (endereço direto ou depois de mudar de estado) é procurado na listagem sem filtro, seguindo o cursor. O painel mostra o e-mail, o identificador, o estado, o solicitante, o domínio do convidado, o decisor e o prazo em curso com uma barra de tempo (`role="progressbar"`, fração já consumida, em âmbar; vermelha depois do prazo): a pendência de aprovação, contada da criação, ou a validade do link, contada da aprovação. Prazos restantes usam um formato fixo (`5h 42m`, `38 min`, `24h 00m`; dias só acima de 24 horas) e instantes, o formato UTC da tela de parâmetros.
- **Linha do tempo.** Derivada só dos campos da listagem: criação por quem pediu; decisão em curso (com o prazo), aprovação ou recusa por outro administrador, aprovação automática (sem decisor, com um único administrador ativo) ou prazo vencido; conclusão do cadastro pelo convidado. A API não informa a entrega dos avisos nem o instante da conclusão, então eles não aparecem. Pontos cheios marcam etapa feita, vazados no acento a etapa em curso, cinza a futura e vermelhos o encerramento sem sucesso, sempre com texto.
- **Decisão.** A senha atual e os botões Recusar e Aprovar convite só aparecem quando o serviço devolve `canDecide`: o próprio convite, o de quem não é aprovador designado e os já decididos ficam sem botões, com a explicação de que só um aprovador designado diferente do solicitante decide. `POST .../{id}/approval` ou `.../{id}/rejection` envia só `currentPassword`; a senha é obrigatória na tela e sai do estado a cada tentativa. O estado do painel fica em [`InvitationDecision`](../../src/Clients/Ouroboros.Backoffice/Features/Identity/Components/InvitationForms.cs).
- **Novo convite.** O botão do cabeçalho abre no painel o formulário de e-mail do convidado e senha atual (`POST /api/v1/admin/identity/admin-invitations`). Domínio, duplicidade e aprovador disponível são regras do serviço; a tela só confere preenchimento, formato do e-mail e tamanhos. Aceito, o convite é procurado pelo `id` devolvido e aberto na aba do estado inicial (pendente ou, com um único administrador, já aprovado), com o aviso "Convite criado para ...". Recusado, o alerta mostra o título do serviço e, quando ele informa, a regra, e o e-mail digitado fica no campo.
- **Contador do menu.** O item Convites mostra quantas pendências o administrador atual pode decidir: as pendentes dentro do prazo com `canDecide`, contadas por [`PendingInvitationsBadge`](../../src/Clients/Ouroboros.Backoffice/Features/Identity/Components/PendingInvitationsBadge.cs) em todas as páginas de `status=PendingApproval` ([contadores do menu](#estrutura-interna)). A tela pede a recontagem depois de cada decisão, criação ou troca de aba; em outras telas, vale a contagem da abertura da página.

| Resposta do serviço | Tela |
| --- | --- |
| Decisão `204` | Aba do novo estado (Aguardando o convidado ou Recusados) com o convite selecionado, o aviso da decisão e a linha do tempo atualizada; o contador do menu é relido |
| Criação `202` | Aba do estado inicial com o novo convite selecionado e o aviso; lista e contador relidos |
| Decisão `401` com `type` `invalid-credentials`, `400` (prazo vencido), `409` (decisão já registrada), `403` ou `404` | Alerta com o título do ProblemDetails ("E-mail ou senha inválidos.", "Convite expirado ou inválido.", "Convite já decidido."...); a lista da aba e o convite são relidos, então o painel passa a mostrar o estado atual e, se ele não permite mais decisão, some com os botões; a sessão continua |
| Criação `400` ou `409` | Alerta com o título e, quando houver, a regra do serviço ("Convite inválido.", "E-mail já cadastrado ou com convite pendente." ou a falta de outro aprovador designado) |
| `429` e outras recusas | Alerta com o título do ProblemDetails |
| Indisponibilidade | "Serviço indisponível", com o `traceId`; o menu fica sem contador |

Lista e convite selecionado lidos na pré-renderização seguem para o circuito no estado persistido, como na tela de parâmetros. Criação e decisão não são repetidas automaticamente.

#### Integradores

Implementada pela [#139](https://github.com/adnerscarpelini/ouroboros-server/issues/139) em [`Features/Identity/Pages/ApiClients.razor`](../../src/Clients/Ouroboros.Backoffice/Features/Identity/Pages/ApiClients.razor), na rota `/identity/api-clients` e no item Integradores do grupo Identity do menu, entre Convites e Parâmetros. Usa as rotas administrativas de [integradores](../identity/api-clients.md) pelo `AdminGateway`, com o cliente [`ApiClientsClient`](../../src/Clients/Ouroboros.Backoffice/Features/Identity/Client/ApiClientsClient.cs). Não há rotação de secret, edição de nome ou descrição nem reativação, porque a API não as oferece.

- **Lista.** `GET /api/v1/admin/identity/api-clients?limit=100`, a página máxima do [cursor](cursor-pagination.md), do mais novo para o mais antigo, com "Carregar mais" (`&after=`) enquanto houver `hasMore`. A tabela mostra nome e descrição ("Sem descrição" quando vazia), o `client_id` encurtado no meio (completo no `title` e para leitor de tela), o selo Ativo ou Desativado (com "em" e o instante da desativação) e a criação, no formato UTC fixo das demais telas (`13/11/2026 09:30 UTC`). Só integradores ativos têm o botão Desativar.
- **Filtro e contagem.** A busca filtra por parte do nome ou do `client_id`, sem diferenciar maiúsculas, e a contagem ("2 ativos · 1 desativado") fica ao lado. Os dois valem só para as páginas já carregadas, porque a [listagem](../identity/api-clients.md#listagem-administrativa) não tem busca nem total; com mais páginas, a contagem diz "carregados". Sem correspondência, a tabela dá lugar a "Nenhum integrador carregado corresponde ao filtro." A lógica fica em [`ApiClientDisplay`](../../src/Clients/Ouroboros.Backoffice/Features/Identity/Components/ApiClientDisplay.cs).
- **Cadastro.** "Novo integrador" abre no painel o formulário de nome, descrição opcional e senha atual (`POST /api/v1/admin/identity/api-clients` com `name`, `description` e `currentPassword`; descrição em branco vai nula). A validação de conveniência confere nome preenchido e até 100 caracteres, descrição até 1000 e senha obrigatória até 1024; nome só com espaços ou com caracteres de controle é regra do serviço e chega a ele. A senha sai do estado a cada tentativa; numa recusa, nome e descrição ficam nos campos. O estado do formulário fica em [`NewApiClient`](../../src/Clients/Ouroboros.Backoffice/Features/Identity/Components/ApiClientForms.cs).
- **Painel do secret.** Aceito o cadastro, o formulário dá lugar ao painel "Integrador cadastrado", e a lista é relida, com o novo integrador no topo. O painel avisa que o secret aparece só desta vez e mostra `client_id` e `client_secret` como texto num `<code>`, não num campo de formulário, para o navegador não oferecer salvá-lo nem autocompletá-lo. Cada valor tem um botão Copiar: [`ouroboros.clipboard.copyText`](../../src/Clients/Ouroboros.Backoffice/wwwroot/js/ouroboros.js) lê o texto do próprio elemento, então o secret não volta pelo circuito nem fica em variável do navegador; se a área de transferência recusar, a tela pede a cópia manual (um clique seleciona o valor inteiro). "Já guardei, fechar" solta a referência ao secret ([`IssuedSecret`](../../src/Clients/Ouroboros.Backoffice/Features/Identity/Components/ApiClientForms.cs)) e o painel some.
- **Onde o secret vive.** Só no campo `_issued` do componente, no circuito. Ele não vai para URL, sessão BFF, cache, log, cookie, `localStorage`, `sessionStorage` nem para o estado persistido: o `PersistentComponentState` da página leva só a lista, e é ele que o Blazor guarda na pré-renderização e ao pausar o circuito. Recarregar abre outro circuito, que nunca o recebeu; sair da página ou encerrar o circuito também o descarta (`Dispose`). `IssuedCredentials` e os corpos HTTP sobrescrevem `ToString` sem secret nem senha. Strings do .NET são imutáveis, então a memória é liberada pelo coletor de lixo, sem garantia de quando.
- **Saída com o secret na tela.** Enquanto o painel está aberto, "Novo integrador" e Desativar ficam desabilitados, e sair da página ou recarregar pede confirmação ("O secret não será exibido de novo. Sair mesmo assim?", pelo `NavigationLock`).
- **Desativação.** Desativar abre no painel o integrador com estado, criação e autor do cadastro, que aparece como `ExternalId` encurtado porque o contrato não traz e-mail, além do aviso de que não há reativação e do campo de senha atual. `POST .../{clientId}/deactivation` envia só `currentPassword`; a senha é obrigatória na tela e sai do estado a cada tentativa. O estado do painel fica em [`ApiClientDeactivation`](../../src/Clients/Ouroboros.Backoffice/Features/Identity/Components/ApiClientForms.cs).

| Resposta do serviço | Tela |
| --- | --- |
| Cadastro `201` | Painel do secret, com o nome aparado no título; lista relida |
| Cadastro `400` (por exemplo, nome só com espaços) | Alerta com o título e as mensagens do ProblemDetails, como o serviço as devolve; nome e descrição ficam nos campos |
| Cadastro ou desativação `401` com `type` `invalid-credentials` | Alerta com a recusa genérica do serviço ("E-mail ou senha inválidos."); nada é criado ou desativado e a sessão continua |
| Desativação `204` | Painel fechado, aviso "Integrador ... desativado. Ele não emite novos tokens." e lista relida, com a linha Desativado e sem botão. Desativar um integrador que outra aba ou outro administrador já desativou também é `204`: a tela mostra o mesmo aviso e a data original da desativação |
| Cadastro `403`, `429` e outras recusas | Alerta com o título do ProblemDetails; nome e descrição ficam nos campos |
| Desativação `403`, `404`, `429` e outras recusas | Alerta com o título do ProblemDetails; a lista é relida e o painel passa a mostrar o integrador relido |
| Indisponibilidade | "Serviço indisponível", com o `traceId` |

A lista lida na pré-renderização segue para o circuito no estado persistido, como nas outras telas. Cadastro e desativação não são repetidos automaticamente: uma segunda tentativa cega do cadastro geraria outro integrador.

### Identidade visual

A [#124](https://github.com/adnerscarpelini/ouroboros-server/issues/124) define a identidade visual: tema escuro como padrão, acento laranja e Inter. Ela nasceu para a vitrine do projeto; a [#132](https://github.com/adnerscarpelini/ouroboros-server/issues/132) mantém tokens, contraste, foco, tipografia e tema, e troca o layout de vitrine pelo de uma ferramenta de trabalho.

- **Tokens.** Cores, superfícies, bordas, raios, sombras e durações são custom properties em [`wwwroot/app.css`](../../src/Clients/Ouroboros.Backoffice/wwwroot/app.css), com um conjunto para `[data-theme="dark"]` (padrão) e outro para `[data-theme="light"]`. [`OuroborosTheme`](../../src/Clients/Ouroboros.Backoffice/Shell/OuroborosTheme.cs) repete os valores na paleta MudBlazor, para que menus e popovers da biblioteca sigam a mesma identidade.
- **Acento `#ff6200` e contraste (WCAG 2.2 AA).** Texto branco sobre esse laranja fica em torno de 3:1, abaixo dos 4,5:1 exigidos para texto normal; por isso os botões de acento usam texto quase preto (cerca de 6,6:1). O acento em texto usa `#ff7a26` no tema escuro (cerca de 7,6:1) e `#c2410c` no claro (cerca de 5:1 sobre `#fafafa`); sobre fundos tingidos de laranja, como o selo do destaque, o tema claro usa `#9a3412`. `#ff6200` como texto aparece só em elementos grandes ou decorativos, como o ponto da marca e o início do gradiente do título.
- **Estados.** O alerta de recusa usa `--o-danger` e o de indisponibilidade, `--o-warning`, ambos acima de 4,5:1 como texto sobre as superfícies dos dois temas e sempre acompanhados de texto ([padrão visual](../../design/backoffice/README.md#fundamentos)). A #135 acrescentou `--o-success` (`#4ade80` no escuro, cerca de 11:1, e `#15803d` no claro, cerca de 5:1), usado no aviso de revisão salva e no valor novo do histórico; o valor anterior usa `--o-danger`, riscado.
- **Foco visível.** Todo link, botão e campo mostra contorno de 2 px no acento (`#ff6200` no escuro, `#c2410c` no claro, ambos acima de 3:1). A regra tem especificidade maior que o `outline: none` do MudBlazor.
- **Tipografia.** Inter variável servida pelo próprio backoffice ([`wwwroot/fonts`](../../src/Clients/Ouroboros.Backoffice/wwwroot/fonts), licença SIL OFL 1.1 junto do arquivo), com títulos em tamanho fluido (`clamp()`). Nenhuma fonte vem de CDN em tempo de execução.
- **Tema.** [`js/ouroboros.js`](../../src/Clients/Ouroboros.Backoffice/wwwroot/js/ouroboros.js) é carregado no `<head>` e aplica o tema antes da primeira pintura: a escolha salva no `localStorage` do navegador ou, na primeira visita, `prefers-color-scheme`. O botão claro/escuro grava a escolha, e a cor da barra do navegador (`theme-color`) acompanha o tema; não há cookie nem estado no servidor.
- **Login** ([#134](https://github.com/adnerscarpelini/ouroboros-server/issues/134)). [`Shell/Login.razor`](../../src/Clients/Ouroboros.Backoffice/Shell/Login.razor), no layout público ([`PublicLayout`](../../src/Clients/Ouroboros.Backoffice/Shell/PublicLayout.razor)) sem menu: cartão centralizado com a marca, e-mail, senha, botão Entrar e a indicação "Rede administrativa · AdminGateway". Campos com `label`, `autocomplete` (`username` e `current-password`) e mensagens de validação de conveniência; a recusa do serviço aparece num alerta com `role="alert"`. A vitrine da #124 (navegação no topo, destaque, arquitetura, pilares e rodapé) foi removida.
- **Layout autenticado** ([#134](https://github.com/adnerscarpelini/ouroboros-server/issues/134)). [`MainLayout`](../../src/Clients/Ouroboros.Backoffice/Shell/MainLayout.razor): menu lateral fixo de 272 px com a marca, o botão de tema, o [menu](../../src/Clients/Ouroboros.Backoffice/Shell/BackofficeMenu.cs) e o [cartão do usuário](../../src/Clients/Ouroboros.Backoffice/Shell/UserCard.razor) (iniciais, e-mail, papel e botão Sair); o conteúdo começa pelo cabeçalho de página (trilha, título e frase de contexto). O menu tem o item Visão geral e um grupo por serviço do backend, rotulado pelo nome do serviço e na ordem de `Features/<Serviço>`; só aparecem itens de telas entregues, e grupo sem itens não aparece. Hoje o menu tem Visão geral e, no grupo Identity, Convites, com o [contador](#convites-de-administrador) das pendências que o administrador pode decidir ([#137](https://github.com/adnerscarpelini/ouroboros-server/issues/137)), [Integradores](#integradores) ([#139](https://github.com/adnerscarpelini/ouroboros-server/issues/139)) e Parâmetros ([#135](https://github.com/adnerscarpelini/ouroboros-server/issues/135)); Notifications não tem API de negócio. A página inicial é a [visão geral](#implementação-da-visão-geral) ([#152](https://github.com/adnerscarpelini/ouroboros-server/issues/152)), com indicadores e pendências contribuídos por cada `Feature`.
- **Telas de gestão** ([#135](https://github.com/adnerscarpelini/ouroboros-server/issues/135)). Lista à esquerda e painel do item escolhido à direita (`.o-workspace`, com o painel entre 320 e 400 px); a linha escolhida tem fundo no acento, borda à esquerda e `aria-current`. Abaixo de 1200 px, o painel desce para baixo da lista; abaixo de 600 px, a linha esconde o tipo (parâmetros) ou o avatar (convites). A #137 acrescentou abas por estado com sublinhado no acento, selos nos tons de estado (`--o-success`, `--o-warning`, `--o-danger` e o acento), barra de prazo, linha do tempo e o contador do menu em fundo de acento com texto escuro, sem novos tokens de cor. A #139 acrescentou a tabela com barra de busca (`.o-table`, `.o-search`), que rola dentro do cartão quando não cabe, o selo com ponto de estado, o botão de ação destrutiva (contorno em `--o-danger`, preenchido no hover), o painel do secret e o estilo de botão desabilitado (`.o-btn:disabled`, esmaecido e sem efeito de hover), que vale para todas as telas.
- **Telas estreitas.** Abaixo de 900 px, o menu lateral deixa de ser fixo e empilha acima do conteúdo, com o cartão do usuário no fim do bloco.
- **Padrão das próximas telas ([#132](https://github.com/adnerscarpelini/ouroboros-server/issues/132)).** Cabeçalho de página, cartões, tabelas e painel de detalhe; ações que o serviço protege com reautenticação pedem a senha atual no próprio painel. O padrão e os mockups estão em [`design/backoffice`](../../design/backoffice); os valores de cor e tipografia continuam vindo dos tokens acima.
- **Movimento.** Transições curtas de hover e foco, sem animações de entrada. Com `prefers-reduced-motion: reduce`, animações, atrasos e transições são desligados.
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
| Subida recusada com gateway inválido ou connection strings; health sanitizado; loopback e `AdminGateway` como padrões; Dockerfile não-root versionado; Compose sem banco, broker ou gateway externo, com destino derivado do `admin-gateway`; imagem na CI; login em SSR estático com fonte própria | [`BackofficeArchitectureTests`](../../tests/Ouroboros.ArchitectureTests/BackofficeArchitectureTests.cs) |
| Rota interna sem sessão leva ao login; login de `Admin` abre o layout com o usuário de `/me` e o access token no `Authorization`; nenhum token no cookie ou no HTML; cookie `HttpOnly`, `SameSite=Strict` e `Secure` fora de `Development`; recusa com a mensagem do serviço, sem cookie e sem ecoar a senha; indisponibilidade (conexão recusada, `502`, `504`) com `traceId`; renovação única sob requisições simultâneas; refresh recusado e `401` no `/me` encerram a sessão; logout chama o gateway, apaga cookie e store e exige antiforgery; `returnUrl` só local; chamada de tela com o token do store, em que só o `401` de reautenticação mantém a sessão | [`BackofficeSessionTests`](../../tests/Ouroboros.ArchitectureTests/BackofficeSessionTests.cs), com um `AdminGateway` simulado ([`BackofficeTestHost`](../../tests/Ouroboros.ArchitectureTests/BackofficeTestHost.cs)) |
| Parâmetros: item no menu; lista agrupada com chave, valor, tipo e revisão; "Carregar mais" com `hasMore`; painel e histórico por `?key=`; valores sensíveis fora do HTML e do estado persistido; indisponibilidade com `traceId`; `401` na lista encerra a sessão | [`BackofficeParametersTests`](../../tests/Ouroboros.ArchitectureTests/BackofficeParametersTests.cs), na pré-renderização |
| Parâmetros: `PUT` com revisão, senha e valor e chave codificada; sensível descartado na leitura da lista e do histórico; recusas com `status`, `type`, `title` e `detail` (inclusive `errors` de validação); busca pela chave seguindo o cursor | [`ParametersClientTests`](../../tests/Ouroboros.ArchitectureTests/ParametersClientTests.cs) |
| Parâmetros: revisão lida no envio, senha fora do estado, valor digitado preservado na recusa e no conflito, revisão nova após conflito | [`ParameterEditTests`](../../tests/Ouroboros.ArchitectureTests/ParameterEditTests.cs) |
| Convites: item Convites com contador das pendências decidíveis (e sem contador quando zero ou indisponível); aba padrão com prazo restante; detalhe com barra de prazo, linha do tempo, senha e as duas decisões só com `canDecide`; link vencido de convite aprovado; convite de outra aba pela listagem completa; convite inexistente; indisponibilidade com `traceId`; "Carregar mais" | [`BackofficeAdminInvitationsTests`](../../tests/Ouroboros.ArchitectureTests/BackofficeAdminInvitationsTests.cs), na pré-renderização |
| Convites: filtro, limite e cursor na listagem e leitura de todos os campos; só `currentPassword` na decisão, na rota de aprovação ou recusa; e-mail e senha na criação, com o `id` devolvido; recusas com `status`, `type`, `title` e `detail`; contagem e busca seguindo o cursor, que para se o cursor não avança | [`AdminInvitationsClientTests`](../../tests/Ouroboros.ArchitectureTests/AdminInvitationsClientTests.cs) |
| Convites: formato do prazo restante, fração da barra, selos, link vencido, linha do tempo por estado, aba pela URL, senha fora do estado a cada tentativa, convite relido após recusa e e-mail mantido na criação recusada | [`AdminInvitationDisplayTests`](../../tests/Ouroboros.ArchitectureTests/AdminInvitationDisplayTests.cs) |
| Integradores: item Integradores entre Convites e Parâmetros; tabela com nome, descrição, `client_id`, estado e criação; Desativar só nos ativos; nenhum secret no HTML pré-renderizado; lista vazia; "Carregar mais" com a contagem dos carregados; indisponibilidade com `traceId`; recusa da listagem como o serviço a devolve | [`BackofficeApiClientsTests`](../../tests/Ouroboros.ArchitectureTests/BackofficeApiClientsTests.cs), na pré-renderização |
| Integradores: limite, filtro `active` e cursor na listagem e leitura de todos os campos; leitura de todas as páginas, que para no primeiro problema; nome, descrição (em branco como nula) e senha no cadastro, com as credenciais devolvidas; `ToString` sem o secret; resposta sem as duas credenciais tratada como problema; só `currentPassword` na desativação, com a repetição ainda como sucesso; recusas com `status`, `type` e `title`; gateway inalcançável como problema | [`ApiClientsClientTests`](../../tests/Ouroboros.ArchitectureTests/ApiClientsClientTests.cs) |
| Integradores: filtro por nome ou `client_id` sem diferenciar maiúsculas e na ordem da listagem, contagem com singular e plural, selo, senha fora do estado a cada tentativa, nome e descrição mantidos na recusa, integrador relido na desativação recusada, fechamento do painel soltando as credenciais, estado persistido só com a lista e limites da validação de conveniência | [`ApiClientDisplayTests`](../../tests/Ouroboros.ArchitectureTests/ApiClientDisplayTests.cs) |
| Visão geral: item Visão geral ativo em `/`; cartões na ordem declarada; convites pendentes com o total, os que aguardam a decisão e os que expiram em menos de 6 horas; integradores ativos e desativados nos últimos 7 dias seguindo o cursor das duas listagens; "Exige sua ação" do menor prazo para o maior com "Revisar" para `identity/admin-invitations?id=<id>`; bloco vazio sem pendências; indisponibilidade de uma listagem só no cartão (e nas pendências) que a usa, com `traceId` | [`BackofficeOverviewTests`](../../tests/Ouroboros.ArchitectureTests/BackofficeOverviewTests.cs), na pré-renderização |
| Visão geral: contagens de convites e integradores pelos limites de prazo e de janela, pendências decidíveis ordenadas com texto, contexto e rota, contagem com ponto de milhar e singular ou plural | [`IdentityOverviewTests`](../../tests/Ouroboros.ArchitectureTests/IdentityOverviewTests.cs) |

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
- Reiniciar o backoffice encerra as sessões, porque o store de tokens é em memória: o cookie continua decifrável (as chaves de Data Protection persistem no volume), mas a chave que ele carrega não existe mais no store, e o usuário volta ao login. Aceito para um projeto de estudo; várias réplicas exigiriam store distribuído.
- Para o `AdminGateway`, todos os logins e renovações vêm do IP do backoffice, então os limites por IP do Identity (`identity-login`, 10 por minuto, e `identity-refresh`, 30 por minuto; [rate limiting](../identity/auth-rate-limiting.md)) valem para o conjunto dos administradores, não para cada um. Aceito enquanto poucos administradores usarem o backoffice; repassar o IP do navegador exigiria que o gateway confiasse num cabeçalho do backoffice.
- O nome exibido é o e-mail: o contrato de `/me` não tem nome de exibição, e o backoffice não lê claims do token.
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

[#121](https://github.com/adnerscarpelini/ouroboros-server/issues/121) (decisão de arquitetura e fronteiras do web client), [#122](https://github.com/adnerscarpelini/ouroboros-server/issues/122) (projeto, health, imagem, Compose e regras de arquitetura), [#124](https://github.com/adnerscarpelini/ouroboros-server/issues/124) (identidade visual), [#132](https://github.com/adnerscarpelini/ouroboros-server/issues/132) (redefinição como backoffice administrativo e padrão visual), [#133](https://github.com/adnerscarpelini/ouroboros-server/issues/133) (renome para `Ouroboros.Backoffice` e ligação ao `AdminGateway`) [#134](https://github.com/adnerscarpelini/ouroboros-server/issues/134) (login administrativo, sessão BFF e layout autenticado), [#135](https://github.com/adnerscarpelini/ouroboros-server/issues/135) (tela de parâmetros de Identity e chamadas autenticadas das telas), [#137](https://github.com/adnerscarpelini/ouroboros-server/issues/137) (tela de convites de administrador e contadores do menu), [#139](https://github.com/adnerscarpelini/ouroboros-server/issues/139) (tela de integradores), [#140](https://github.com/adnerscarpelini/ouroboros-server/issues/140) (composição da visão geral) e [#152](https://github.com/adnerscarpelini/ouroboros-server/issues/152) (visão geral com os cartões de Identity).

[Voltar à arquitetura](README.md)
