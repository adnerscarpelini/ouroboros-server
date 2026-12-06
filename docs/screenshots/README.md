# Galeria de telas

Prints reais do backoffice em execução no sandbox local, com os dados fictícios do universo Star Wars carregados pelas APIs. Nenhum dado real, credencial, token ou endereço interno aparece: o e-mail exibido é de um administrador fictício do sandbox.

Capturas com a identidade visual da [#124](https://github.com/adnerscarpelini/ouroboros-server/issues/124), o login e o layout da [#134](https://github.com/adnerscarpelini/ouroboros-server/issues/134), a tela de parâmetros da [#135](https://github.com/adnerscarpelini/ouroboros-server/issues/135), a tela de convites da [#137](https://github.com/adnerscarpelini/ouroboros-server/issues/137) a tela de integradores da [#139](https://github.com/adnerscarpelini/ouroboros-server/issues/139) e a visão geral da [#152](https://github.com/adnerscarpelini/ouroboros-server/issues/152) (prints das telas autenticadas refeitos após a #152, com o item Visão geral no menu; login, login recusado e página não encontrada não mudaram): tema escuro (padrão), Chrome headless em 1440x900, telas de gestão na altura total da página, celular em 375x812 e animações desligadas (`prefers-reduced-motion`). O padrão visual das próximas telas está nos [mockups](../../design/backoffice/README.md), que não são prints e por isso ficam fora desta galeria.

## Login

Entrada do funcionário do banco, sem menu: só a conta `Admin` entra, pelo AdminGateway.

![Tela de login com o cartão "Entrar no backoffice", os campos E-mail e Senha, o botão Entrar e a indicação "Rede administrativa · AdminGateway"](login.png)

## Login recusado

Credenciais inválidas, conta de cliente, conta inativa ou bloqueada recebem a mesma mensagem genérica. O e-mail fica preenchido e a senha nunca volta para a página.

![Tela de login com o alerta "E-mail ou senha inválidos." acima dos campos, o e-mail preenchido e a senha vazia](login-invalid-credentials.png)

## Visão geral

Página inicial do backoffice ([#152](https://github.com/adnerscarpelini/ouroboros-server/issues/152)). Cada serviço contribui os próprios cartões; o bloco "Exige sua ação" lista os convites que o administrador da sessão pode decidir, do menor prazo para o maior, com "Revisar" levando ao convite. O menu lateral agrupa as telas por serviço do backend, com a troca de tema no topo e, no rodapé, o administrador da sessão com o botão de sair. O item Convites mostra quantas pendências ele pode decidir.

![Visão geral com o menu lateral (Visão geral ativa e o grupo Identity com Convites, com o contador 3, Integradores e Parâmetros), o cartão Convites pendentes com 4, "3 aguardam sua decisão" e "nenhum expira em menos de 6 h", o cartão Integradores ativos com 2 e "1 desativado nos últimos 7 dias", e o bloco "Exige sua ação" com três convites, cada um com "expira em" e o botão Revisar](home.png)

## Cartão indisponível

Cada cartão consulta só o próprio serviço e falha sozinho: a indisponibilidade aparece dentro dele, com o identificador para suporte, e o restante da página continua. Neste print, um proxy de teste entre o backoffice e o AdminGateway do sandbox recusa só a listagem de integradores.

![Visão geral com o cartão Integradores ativos mostrando "Serviço indisponível. Tente novamente em instantes." e o identificador para suporte, enquanto o cartão Convites pendentes e o bloco "Exige sua ação" continuam com os dados](overview-unavailable.png)

## No celular

Abaixo de 900 px, o menu lateral fica empilhado acima do conteúdo.

<img src="home-mobile.png" alt="Visão geral no celular, com a marca, o menu (Visão geral e Identity com Convites, Integradores e Parâmetros) e o cartão do administrador empilhados acima do cabeçalho e do cartão Convites pendentes" width="250">

## Tema claro

![Visão geral no tema claro, com o mesmo menu lateral (Convites com o contador 3, Integradores e Parâmetros), os dois cartões e o bloco "Exige sua ação" sobre fundo claro](home-light.png)

## Convites de administrador

Convites por estado, em abas: a das pendências abre primeiro, com o prazo restante de cada uma e o selo "Aguardando você" nas que o administrador da sessão pode decidir ([#137](https://github.com/adnerscarpelini/ouroboros-server/issues/137)).

![Aba "Aguardando aprovação" com quatro convites pendentes, três com o selo "Aguardando você" e o de kanan.jarrus, pedido pela administradora da sessão, com "Aguardando aprovação", cada um com o solicitante, a criação em UTC e "expira em", e o contador 3 no item Convites do menu](admin-invitations.png)

## Detalhe e linha do tempo

O convite selecionado mostra solicitante, domínio, prazo com a barra de tempo e a linha do tempo. A senha atual e os botões Recusar e Aprovar convite só aparecem quando o serviço permite a decisão.

![Convite ahsoka.tano selecionado, com estado, solicitante, domínio, "expira em", a barra de prazo, o campo de senha atual, os botões Recusar e Aprovar convite e a linha do tempo com a criação feita, a decisão em curso e a conclusão futura](admin-invitations-detail.png)

## Convite próprio

Quem pediu o convite não decide: o painel explica que só outro aprovador designado pode aprovar ou recusar.

![Convite kanan.jarrus, pedido pela administradora da sessão, sem campo de senha nem botões de decisão e com a explicação de que só um aprovador designado diferente do solicitante decide](admin-invitations-own.png)

## Convite aprovado

Depois da aprovação, o convite passa para a aba "Aguardando o convidado", com quem decidiu e a validade do link no painel e na linha do tempo. Ao aprovar pela tela, ela vai para essa aba com o convite selecionado e o aviso "Convite aprovado".

![Aba "Aguardando o convidado" com o convite lando.calrissian selecionado, o selo "Link enviado", "Decidido por" com a administradora da sessão, o link válido até um instante em UTC e a linha do tempo com a criação, a aprovação e a conclusão pelo convidado em curso](admin-invitations-approved.png)

## Decisão recusada pelo serviço

Senha incorreta, prazo vencido ou decisão já registrada por outro administrador: o painel mostra a mensagem do serviço e a lista é relida.

![Convite ahsoka.tano com o alerta "E-mail ou senha inválidos." acima dos dados do convite e o campo de senha vazio](admin-invitations-error.png)

## Novo convite

O formulário pede o e-mail do convidado e a senha atual. Domínio e duplicidade são conferidos pelo serviço, e o e-mail digitado continua no campo quando ele recusa.

![Formulário "Novo convite" com o alerta "Convite inválido." devolvido pelo serviço para um e-mail fora do domínio permitido, que continua no campo, e a senha vazia](admin-invitations-new.png)

## Integradores

Sistemas parceiros que emitem tokens por client credentials, numa tabela com nome, descrição, `client_id` encurtado, estado e criação em UTC; só os ativos têm o botão Desativar ([#139](https://github.com/adnerscarpelini/ouroboros-server/issues/139)).

![Tabela de integradores com Cantina de Mos Eisley Pagamentos desativada, Clã Bancário Intergaláctico e Banco Galáctico de Coruscant ativos com o botão Desativar, a busca "Filtrar por nome ou client_id", a contagem "2 ativos · 1 desativado" e, ao lado, o painel "Como funciona"](api-clients.png)

## Filtro

A busca filtra por parte do nome ou do `client_id`, sem diferenciar maiúsculas. Filtro e contagem valem para a página carregada, porque a listagem não tem busca nem total.

![Busca "banco" deixando só Banco Galáctico de Coruscant na tabela, com a contagem ainda em "2 ativos · 1 desativado"](api-clients-filter.png)

## Novo integrador

O formulário pede nome, descrição opcional e a senha atual; o serviço gera o `client_id` e o secret. Com o formulário aberto, o botão "Novo integrador" fica desabilitado.

![Painel "Novo integrador" com o nome Frota Rebelde de Hoth, a descrição "Logística de suprimentos da Base Echo", a senha mascarada e os botões Cancelar e Cadastrar](api-clients-new.png)

## Cadastro recusado pelo serviço

A mensagem do serviço aparece acima do formulário; nome e descrição continuam nos campos e a senha volta vazia.

![Painel "Novo integrador" com o alerta "E-mail ou senha inválidos.", o nome e a descrição mantidos e o campo de senha vazio](api-clients-error.png)

## Secret exibido uma única vez

O cadastro aceito mostra `client_id` e `client_secret` uma vez, com aviso e botões de copiar. Enquanto o painel está aberto, "Novo integrador" e Desativar ficam desabilitados e sair da página pede confirmação; "Já guardei, fechar" tira o secret da tela. O integrador deste print foi criado só para a captura, num sandbox descartável, e desativado em seguida: o secret não vale em lugar nenhum.

![Painel "Integrador cadastrado" de Frota Rebelde de Hoth com o aviso "Guarde o secret agora", o client_id e o client_secret com botões Copiar e o botão "Já guardei, fechar"; na tabela, o novo integrador no topo, a contagem "3 ativos · 1 desativado" e os botões Desativar esmaecidos](api-clients-secret.png)

## Desativação

A desativação pede a senha atual no painel, que mostra estado, criação e o autor do cadastro pelo identificador encurtado. Não há reativação; repetir a desativação de um integrador já desativado não gera erro.

![Painel "Desativar integrador" de Banco Galáctico de Coruscant, com a linha selecionada na tabela, estado Ativo, criação em UTC, "Criado por" com o identificador encurtado, o aviso de que não há reativação, a senha mascarada e os botões Cancelar e "Desativar integrador" em vermelho](api-clients-deactivate.png)

## Parâmetros do sistema

Parâmetros de Identity agrupados pelo prefixo da chave, com tipo, valor e revisão. Valores sensíveis aparecem mascarados; o valor é descartado pelo backoffice antes de chegar à página.

![Lista de parâmetros em quatro grupos (Convites de administrador, Bloqueio de conta, Cadastro e Recuperação de senha), com os valores sensíveis mascarados e, ao lado, o convite para selecionar um parâmetro](parameters.png)

## Detalhe e histórico

O parâmetro selecionado mostra o valor atual, o padrão de validação, a última alteração e o formulário de nova revisão, que exige a senha atual. O histórico lista cada revisão com o valor anterior, o novo, o autor e o instante em UTC.

![Parâmetro Identity:Lockout:DurationMinutes selecionado, com o formulário de nova revisão e o histórico com a revisão r1 (15 → 45) e a criação r0](parameters-detail.png)

## Valor recusado pela validação

O erro do serviço aparece acima do formulário e o valor digitado continua no campo para correção.

![Alerta "Parâmetro inválido." com o detalhe "o valor deve ser um número inteiro" e o campo Novo valor ainda com "cinco"](parameters-validation.png)

## Conflito de revisão

Se outro administrador salvou antes, a tela avisa, mostra o valor e a revisão atuais e mantém o valor digitado.

![Aviso "O parâmetro foi alterado. Consulte a revisão atual." com o valor atual 30 na revisão 2, o campo Novo valor mantendo 25 e o histórico com a nova revisão r2 (45 → 30)](parameters-conflict.png)

## Parâmetro sensível

Valor atual e histórico mascarados; o campo pede o valor completo, porque o atual não é exibido.

![Parâmetro sensível Identity:AdminInvitations:ApproverEmails com o selo Sensível, valor atual mascarado, a dica "O valor atual não é exibido" e o histórico com valores mascarados](parameters-sensitive.png)

## Página não encontrada

Resposta a um endereço inexistente, no layout público e sem exigir sessão.

![Página 404 com o título "Página não encontrada" e o botão "Voltar ao início"](not-found.png)
