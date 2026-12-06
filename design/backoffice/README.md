# Padrão visual do backoffice

Referência visual do [backoffice](../../docs/architecture/backoffice.md), a interface do funcionário do banco. Os mockups mostram as telas iniciais e servem de guia para as issues que as implementam. Nomes, números e identificadores são ilustrativos; o comportamento autoritativo é o dos serviços e de suas issues.

Os valores de cor, tipografia, raio e movimento **não são repetidos aqui**: a fonte da verdade são os tokens de [`wwwroot/app.css`](../../src/Clients/Ouroboros.Backoffice/wwwroot/app.css) (`--o-*`) e a paleta MudBlazor de [`OuroborosTheme`](../../src/Clients/Ouroboros.Backoffice/Shell/OuroborosTheme.cs), definidos pela [#124](https://github.com/adnerscarpelini/ouroboros-server/issues/124). Este documento descreve como esses tokens se combinam numa ferramenta de trabalho.

## Telas iniciais

| Tela | Mockup | Issue |
| --- | --- | --- |
| Visão geral | [visao-geral.png](visao-geral.png) | [#140](https://github.com/adnerscarpelini/ouroboros-server/issues/140) ([composição decidida](../../docs/architecture/backoffice.md#visão-geral)); cartões de Identity na [#152](https://github.com/adnerscarpelini/ouroboros-server/issues/152); clientes e sessões na [#153](https://github.com/adnerscarpelini/ouroboros-server/issues/153) |
| Convites de administrador | [convites.png](convites.png) | [#137](https://github.com/adnerscarpelini/ouroboros-server/issues/137) |
| Integradores | [integradores.png](integradores.png) | [#139](https://github.com/adnerscarpelini/ouroboros-server/issues/139) |
| Parâmetros do sistema | [parametros.png](parametros.png) | [#135](https://github.com/adnerscarpelini/ouroboros-server/issues/135) |

O login e o layout autenticado foram implementados na [#134](https://github.com/adnerscarpelini/ouroboros-server/issues/134), a tela de parâmetros na [#135](https://github.com/adnerscarpelini/ouroboros-server/issues/135) e a de convites na [#137](https://github.com/adnerscarpelini/ouroboros-server/issues/137), que separa recusados e expirados em abas próprias e não mostra contagem por aba nem aprovadores, porque a listagem filtra um estado por vez e não informa os aprovadores. A de integradores veio na [#139](https://github.com/adnerscarpelini/ouroboros-server/issues/139): a criação aparece com hora, no formato UTC fixo das demais telas (`13/11/2026 09:30 UTC`), em vez de só o dia; filtro e contagem de ativos e desativados valem para a página carregada, porque a listagem não tem busca nem total; e o painel de desativação mostra o autor do cadastro pelo `ExternalId` encurtado, porque o contrato não traz o e-mail. Os prints reais estão na [galeria de telas](../../docs/screenshots/README.md).

A visão geral veio na [#152](https://github.com/adnerscarpelini/ouroboros-server/issues/152) só com os indicadores da primeira versão que já tinham fonte ([implementação](../../docs/architecture/backoffice.md#implementação-da-visão-geral)). Diferenças em relação ao mockup:

- **Cabeçalho.** Título "Visão geral" e uma frase sobre os cartões, sem a saudação com nome (o contrato de `/me` não tem nome de exibição) e sem a frase-resumo das pendências. Não há "Exportar auditoria", que depende da trilha unificada da [#154](https://github.com/adnerscarpelini/ouroboros-server/issues/154), nem "Convidar administrador", que continua na tela de convites.
- **Cartões.** Só Convites pendentes e Integradores ativos. Clientes ativos e Sessões ativas, as duas primeiras posições, ficam para a [#153](https://github.com/adnerscarpelini/ouroboros-server/issues/153). O cartão de convites tem duas linhas de contexto, uma com quantos aguardam sua decisão e outra, em âmbar quando há algum, com quantos expiram em menos de 6 h. O de integradores diz "desativados nos últimos 7 dias", a janela calculada, em vez de "esta semana".
- **Exige sua ação.** Só convites que o administrador pode decidir. A linha de contexto traz o e-mail do solicitante, porque a listagem não tem nome, e o botão "Revisar" usa o estilo secundário. Fica fora a retomada de entregas de e-mail, que depende da [#155](https://github.com/adnerscarpelini/ouroboros-server/issues/155).
- **Fora da primeira versão.** Atividade auditada ([#154](https://github.com/adnerscarpelini/ouroboros-server/issues/154)), Saúde dos serviços e Entrega de e-mails ([#155](https://github.com/adnerscarpelini/ouroboros-server/issues/155)). Sem a coluna da direita, o bloco "Exige sua ação" ocupa toda a largura. A indisponibilidade aparece dentro do cartão afetado, com o `traceId`.

![Visão geral](visao-geral.png)

## Fundamentos

- **Tema.** Escuro por padrão, com o tema claro dos mesmos tokens. Fundo `--o-bg`, menu em `--o-bg-elevated`, cartões em `--o-surface`, hover em `--o-surface-hover`, bordas `--o-border`.
- **Acento.** Laranja da marca só onde há ação ou seleção: botão primário (texto escuro `--o-on-accent`), item ativo do menu (fundo `--o-accent-soft`, texto `--o-accent-text`), contador de pendências e foco. Nunca como cor de texto corrido.
- **Estados.** Selos e pontos usam quatro cores de estado com contraste AA sobre as superfícies: sucesso (verde), atenção e prazos (âmbar), erro ou desativado (vermelho) e informação (azul), sempre acompanhadas de texto. São os únicos valores novos e entram como tokens `--o-*` em `app.css` na primeira tela que os usar.
- **Tipografia.** Inter do próprio cliente, sem CDN em tempo de execução. Títulos de página em torno de 28 a 30 px, peso 650; seções em 15 a 16 px, peso 600; corpo em 14 px; rótulos de grupo em 11 px, maiúsculas e espaçamento largo. Identificadores (`ExternalId`, `client_id`), chaves de parâmetro e prazos em `--o-font-mono`, com números tabulares.
- **Raios e espaçamento.** `--o-radius` nos cartões, `--o-radius-sm` em campos, botões e itens de menu. Grade de 4 px; 20 a 24 px entre blocos, 14 a 18 px dentro dos cartões.

## Layout

- **Menu lateral** com a marca, a busca, a Visão geral e um grupo por serviço do backend, com o nome do serviço como rótulo (Identity, Notifications), na mesma divisão de `Features/<Serviço>`. Só aparecem itens de telas entregues; o grupo Financeiro do mockup ilustra a navegação futura e só entra quando esses serviços existirem.
- **Cartão do usuário** no rodapé do menu, com nome vindo de `/me`, papel e botão Sair.
- **Cabeçalho de página** com trilha (`Serviço / Tela`), título, uma frase sobre a regra que governa a tela e a ação primária à direita.
- **Conteúdo** em largura fluida. Telas de gestão usam **lista à esquerda e painel de detalhe à direita**; o painel concentra a ação sobre o item selecionado.
- **Telas estreitas.** O menu empilha acima do conteúdo, toolbars quebram linha e tabelas largas rolam dentro do próprio cartão.

## Componentes

- **Indicador**: rótulo, valor grande e uma linha de contexto colorida pelo estado.
- **Bloco "Exige sua ação"**: borda no acento, uma linha por pendência com prazo em fonte monoespaçada e um botão de ação secundário.
- **Tabela**: cabeçalho discreto, linhas com divisória fina e hover; identificadores encurtados no meio (`0192f…7a0b`).
- **Abas por estado** com contagem, sublinhado no acento na aba ativa.
- **Linha do tempo** com pontos preenchidos (feito), vazados no acento (pendente) e cinza (futuro).
- **Selo**: texto curto no estado, fundo do mesmo tom em baixa opacidade.

## Ações sensíveis

- Operações que o serviço protege com reautenticação (decidir convite, cadastrar ou desativar integrador, alterar parâmetro) pedem a **senha atual no próprio painel**, junto da ação, sem diálogo extra.
- Botão primário para a ação esperada, contorno para a alternativa (Recusar ao lado de Aprovar).
- **Segredo exibido uma vez** (`client_secret`): aviso em âmbar acima do valor, botão de copiar e confirmação "Já guardei"; ao fechar, o valor sai do estado da tela.
- **Valores sensíveis** aparecem mascarados em listas e históricos.
- A interface não decide nada sozinha: botões só refletem o que o serviço permite, e a recusa exibida é o ProblemDetails do serviço.

## Acessibilidade

- Contraste WCAG 2.2 AA em todo texto, inclusive rótulos pequenos; estado nunca depende só da cor.
- Elementos reais de interface (`button`, `a`, `input` com `label`), `aria-label` em botões só com ícone, foco visível no acento.
- Alvos de toque de pelo menos 36 a 44 px; ícones de traço, sem emoji.
