# Galeria de telas

Prints reais do backoffice em execução no sandbox local, com os dados fictícios do universo Star Wars carregados pelas APIs. Nenhum dado real, credencial, token ou endereço interno aparece: o e-mail exibido é de um administrador fictício do sandbox.

Capturas com a identidade visual da [#124](https://github.com/adnerscarpelini/ouroboros-server/issues/124), o login e o layout da [#134](https://github.com/adnerscarpelini/ouroboros-server/issues/134) e a tela de parâmetros da [#135](https://github.com/adnerscarpelini/ouroboros-server/issues/135) (prints do layout refeitos após a #135, com o grupo Identity no menu): tema escuro (padrão), Chrome headless em 1440x900, telas de gestão na altura total da página, celular em 375x812 e animações desligadas (`prefers-reduced-motion`). O padrão visual das próximas telas está nos [mockups](../../design/backoffice/README.md), que não são prints e por isso ficam fora desta galeria.

## Login

Entrada do funcionário do banco, sem menu: só a conta `Admin` entra, pelo AdminGateway.

![Tela de login com o cartão "Entrar no backoffice", os campos E-mail e Senha, o botão Entrar e a indicação "Rede administrativa · AdminGateway"](login.png)

## Login recusado

Credenciais inválidas, conta de cliente, conta inativa ou bloqueada recebem a mesma mensagem genérica. O e-mail fica preenchido e a senha nunca volta para a página.

![Tela de login com o alerta "E-mail ou senha inválidos." acima dos campos, o e-mail preenchido e a senha vazia](login-invalid-credentials.png)

## Layout autenticado

Menu lateral com a página inicial e os grupos por serviço do backend, troca de tema no topo e, no rodapé do menu, o administrador da sessão com o botão de sair. Grupos sem telas ainda ficam ocultos.

![Layout do backoffice com o menu lateral (Início e o grupo Identity com Parâmetros), o cartão do administrador com o papel Admin e o botão de sair, e a página inicial "Boas-vindas ao backoffice"](home.png)

## No celular

Abaixo de 900 px, o menu lateral fica empilhado acima do conteúdo.

<img src="home-mobile.png" alt="Layout no celular, com a marca, o menu (Início e Identity / Parâmetros) e o cartão do administrador empilhados acima da página inicial" width="250">

## Tema claro

![Layout do backoffice no tema claro, com o mesmo menu lateral e a página inicial sobre fundo claro](home-light.png)

## Parâmetros do sistema

Parâmetros de Identity agrupados pelo prefixo da chave, com tipo, valor e revisão. Valores sensíveis aparecem mascarados; o valor é descartado pelo backoffice antes de chegar à página.

![Lista de parâmetros em quatro grupos (Convites de administrador, Bloqueio de conta, Cadastro e Recuperação de senha), com os valores sensíveis mascarados e, ao lado, o convite para selecionar um parâmetro](parameters.png)

## Detalhe e histórico

O parâmetro selecionado mostra o valor atual, o padrão de validação, a última alteração e o formulário de nova revisão, que exige a senha atual. O histórico lista cada revisão com o valor anterior, o novo, o autor e o instante em UTC.

![Parâmetro Identity:Lockout:DurationMinutes selecionado, com o formulário de nova revisão e o histórico com as revisões r2, r1 e a criação r0](parameters-detail.png)

## Valor recusado pela validação

O erro do serviço aparece acima do formulário e o valor digitado continua no campo para correção.

![Alerta "Parâmetro inválido." com o detalhe "o valor deve ser um número inteiro" e o campo Novo valor ainda com "cinco"](parameters-validation.png)

## Conflito de revisão

Se outro administrador salvou antes, a tela avisa, mostra o valor e a revisão atuais e mantém o valor digitado.

![Aviso "O parâmetro foi alterado. Consulte a revisão atual." com o valor atual 45 na revisão 2, o campo Novo valor mantendo 25 e o histórico com a nova revisão](parameters-conflict.png)

## Parâmetro sensível

Valor atual e histórico mascarados; o campo pede o valor completo, porque o atual não é exibido.

![Parâmetro sensível Identity:AdminInvitations:ApproverEmails com o selo Sensível, valor atual mascarado, a dica "O valor atual não é exibido" e o histórico com valores mascarados](parameters-sensitive.png)

## Página não encontrada

Resposta a um endereço inexistente, no layout público e sem exigir sessão.

![Página 404 com o título "Página não encontrada" e o botão "Voltar ao início"](not-found.png)
