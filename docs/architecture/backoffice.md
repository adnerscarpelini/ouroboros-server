# Backoffice

## Contexto

O Ouroboros era exercitado só por HTTP, testes e comandos. A [#121](https://github.com/adnerscarpelini/ouroboros-server/issues/121) criou um web client para apresentar o projeto ao público `Customer`, deixando o backoffice de fora. A [#132](https://github.com/adnerscarpelini/ouroboros-server/issues/132) muda o foco para a visão do funcionário do banco: as funcionalidades com API pronta para telas são administrativas (convites de administrador, integradores e parâmetros), e o cliente passa a ser o **backoffice** do Ouroboros.

O risco de colocar uma interface no monorepo é ela virar atalho para o que a migração para microsserviços removeu: referência a assemblies dos serviços, leitura de banco alheio, publicação direta no broker ou regras de negócio duplicadas. Esta decisão define o backoffice como **consumidor externo dos serviços**, sujeito às mesmas fronteiras de qualquer cliente fora do sistema.

A disponibilidade do projeto está no [estado de implementação](../implementation-status.md). A decisão vale desde a #132 e chegou ao código com a [#133](https://github.com/adnerscarpelini/ouroboros-server/issues/133), que renomeou o projeto para `Ouroboros.Backoffice` e o ligou ao `AdminGateway`; a [#134](https://github.com/adnerscarpelini/ouroboros-server/issues/134) trouxe o login administrativo, a sessão BFF e o layout autenticado; a [#135](https://github.com/adnerscarpelini/ouroboros-server/issues/135), a primeira tela de dados, os [parâmetros de Identity](#parâmetros-de-identity).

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

- **Login.** A tela `/login` envia e-mail e senha a `POST /api/v1/admin/identity/sessions` pelo `AdminGateway` ([login](../identity/login.md)). O canal administrativo só aceita `Admin`: um `Customer` recebe o mesmo `401` de credencial inválida. A recusa mostra o `title` do ProblemDetails do serviço ("E-mail ou senha inválidos."), sem revelar se o e-mail existe; a senha digitada não volta no HTML da resposta. Com sucesso, o par de tokens vai para o **store em memória** do servidor ([`SessionTokenStore`](../../src/Clients/Ouroboros.Backoffice/Infrastructure/Session/SessionTokenStore.cs)), sob uma chave aleatória de 32 bytes, e o navegador é redirecionado ao destino pedido (`returnUrl`, aceito só como caminho local) ou ao início.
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
  Shell/                  # login, layouts (autenticado e público), menu lateral, cartão do usuário, tema, erros e reconexão
  Shared/                 # componentes genéricos, sem serviço dono (alerta de ProblemDetails)
  Infrastructure/         # envio HTTP ao gateway, tradução de ProblemDetails, opções e health
    Session/              # sessão BFF: store de tokens, rotas de sessão de Identity, renovação, cookie e logout
  Features/
    Identity/
      Pages/              # telas roteáveis (Parameters.razor e o código em Parameters.razor.cs)
      Components/         # componentes e estado de tela usados só por Identity
      Client/             # um cliente HTTP por funcionalidade, sobre GatewayHttp (ParametersClient)
      Models/             # modelos próprios, espelhando o contrato HTTP (CursorPage, SystemParameter)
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
- **Visibilidade.** Clientes HTTP, modelos e serviços do backoffice são `internal` por padrão. Componentes Razor são `public` porque o compilador os gera assim; é a exceção documentada. Por isso um parâmetro de componente (`[Parameter]`) usa só tipos públicos, como texto e números (`ProblemAlert` recebe título, detalhe e `traceId`, não o `GatewayProblem`), e o estado com modelos internos fica no código da página, em campos privados. Pelo mesmo motivo, o estado pré-renderizado usa `PersistentComponentState` diretamente: `[PersistentState]` exige propriedade pública. O marcador `BackofficeEntryPoint` também é público, só para os testes (`WebApplicationFactory`), como nos gateways; o projeto declara `InternalsVisibleTo` para `Ouroboros.ArchitectureTests`, que testa clientes e estado de tela diretamente.
- **Pastas criadas sob demanda.** Uma pasta surge com o primeiro tipo que a use. Desde a #135 existem `Shared` (alerta de ProblemDetails) e, em `Features/Identity`, `Pages`, `Components`, `Client` e `Models`, com a tela de parâmetros; as próximas telas de Identity acrescentam o próprio cliente em `Client` e o registram em `AddIdentityFeature()`.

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

### Identidade visual

A [#124](https://github.com/adnerscarpelini/ouroboros-server/issues/124) define a identidade visual: tema escuro como padrão, acento laranja e Inter. Ela nasceu para a vitrine do projeto; a [#132](https://github.com/adnerscarpelini/ouroboros-server/issues/132) mantém tokens, contraste, foco, tipografia e tema, e troca o layout de vitrine pelo de uma ferramenta de trabalho.

- **Tokens.** Cores, superfícies, bordas, raios, sombras e durações são custom properties em [`wwwroot/app.css`](../../src/Clients/Ouroboros.Backoffice/wwwroot/app.css), com um conjunto para `[data-theme="dark"]` (padrão) e outro para `[data-theme="light"]`. [`OuroborosTheme`](../../src/Clients/Ouroboros.Backoffice/Shell/OuroborosTheme.cs) repete os valores na paleta MudBlazor, para que menus e popovers da biblioteca sigam a mesma identidade.
- **Acento `#ff6200` e contraste (WCAG 2.2 AA).** Texto branco sobre esse laranja fica em torno de 3:1, abaixo dos 4,5:1 exigidos para texto normal; por isso os botões de acento usam texto quase preto (cerca de 6,6:1). O acento em texto usa `#ff7a26` no tema escuro (cerca de 7,6:1) e `#c2410c` no claro (cerca de 5:1 sobre `#fafafa`); sobre fundos tingidos de laranja, como o selo do destaque, o tema claro usa `#9a3412`. `#ff6200` como texto aparece só em elementos grandes ou decorativos, como o ponto da marca e o início do gradiente do título.
- **Estados.** O alerta de recusa usa `--o-danger` e o de indisponibilidade, `--o-warning`, ambos acima de 4,5:1 como texto sobre as superfícies dos dois temas e sempre acompanhados de texto ([padrão visual](../../design/backoffice/README.md#fundamentos)). A #135 acrescentou `--o-success` (`#4ade80` no escuro, cerca de 11:1, e `#15803d` no claro, cerca de 5:1), usado no aviso de revisão salva e no valor novo do histórico; o valor anterior usa `--o-danger`, riscado.
- **Foco visível.** Todo link, botão e campo mostra contorno de 2 px no acento (`#ff6200` no escuro, `#c2410c` no claro, ambos acima de 3:1). A regra tem especificidade maior que o `outline: none` do MudBlazor.
- **Tipografia.** Inter variável servida pelo próprio backoffice ([`wwwroot/fonts`](../../src/Clients/Ouroboros.Backoffice/wwwroot/fonts), licença SIL OFL 1.1 junto do arquivo), com títulos em tamanho fluido (`clamp()`). Nenhuma fonte vem de CDN em tempo de execução.
- **Tema.** [`js/ouroboros.js`](../../src/Clients/Ouroboros.Backoffice/wwwroot/js/ouroboros.js) é carregado no `<head>` e aplica o tema antes da primeira pintura: a escolha salva no `localStorage` do navegador ou, na primeira visita, `prefers-color-scheme`. O botão claro/escuro grava a escolha, e a cor da barra do navegador (`theme-color`) acompanha o tema; não há cookie nem estado no servidor.
- **Login** ([#134](https://github.com/adnerscarpelini/ouroboros-server/issues/134)). [`Shell/Login.razor`](../../src/Clients/Ouroboros.Backoffice/Shell/Login.razor), no layout público ([`PublicLayout`](../../src/Clients/Ouroboros.Backoffice/Shell/PublicLayout.razor)) sem menu: cartão centralizado com a marca, e-mail, senha, botão Entrar e a indicação "Rede administrativa · AdminGateway". Campos com `label`, `autocomplete` (`username` e `current-password`) e mensagens de validação de conveniência; a recusa do serviço aparece num alerta com `role="alert"`. A vitrine da #124 (navegação no topo, destaque, arquitetura, pilares e rodapé) foi removida.
- **Layout autenticado** ([#134](https://github.com/adnerscarpelini/ouroboros-server/issues/134)). [`MainLayout`](../../src/Clients/Ouroboros.Backoffice/Shell/MainLayout.razor): menu lateral fixo de 272 px com a marca, o botão de tema, o [menu](../../src/Clients/Ouroboros.Backoffice/Shell/BackofficeMenu.cs) e o [cartão do usuário](../../src/Clients/Ouroboros.Backoffice/Shell/UserCard.razor) (iniciais, e-mail, papel e botão Sair); o conteúdo começa pelo cabeçalho de página (trilha, título e frase de contexto). O menu tem o item Início e um grupo por serviço do backend, rotulado pelo nome do serviço e na ordem de `Features/<Serviço>`; só aparecem itens de telas entregues, e grupo sem itens não aparece. Hoje o menu tem Início e, no grupo Identity, Parâmetros ([#135](https://github.com/adnerscarpelini/ouroboros-server/issues/135)); convites e integradores entram quando suas telas forem entregues, e Notifications não tem API de negócio. A página inicial explica como a sessão funciona; a Visão geral com indicadores fica para a [#140](https://github.com/adnerscarpelini/ouroboros-server/issues/140).
- **Telas de gestão** ([#135](https://github.com/adnerscarpelini/ouroboros-server/issues/135)). Lista à esquerda e painel do item escolhido à direita (`.o-workspace`, com o painel entre 320 e 400 px); a linha escolhida tem fundo no acento, borda à esquerda e `aria-current`. Abaixo de 1200 px, o painel desce para baixo da lista; abaixo de 600 px, a linha esconde o tipo.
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

[#121](https://github.com/adnerscarpelini/ouroboros-server/issues/121) (decisão de arquitetura e fronteiras do web client), [#122](https://github.com/adnerscarpelini/ouroboros-server/issues/122) (projeto, health, imagem, Compose e regras de arquitetura), [#124](https://github.com/adnerscarpelini/ouroboros-server/issues/124) (identidade visual), [#132](https://github.com/adnerscarpelini/ouroboros-server/issues/132) (redefinição como backoffice administrativo e padrão visual), [#133](https://github.com/adnerscarpelini/ouroboros-server/issues/133) (renome para `Ouroboros.Backoffice` e ligação ao `AdminGateway`) [#134](https://github.com/adnerscarpelini/ouroboros-server/issues/134) (login administrativo, sessão BFF e layout autenticado) e [#135](https://github.com/adnerscarpelini/ouroboros-server/issues/135) (tela de parâmetros de Identity e chamadas autenticadas das telas).

[Voltar à arquitetura](README.md)
