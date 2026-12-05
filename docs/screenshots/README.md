# Galeria de telas

Prints reais do backoffice em execução no sandbox local, com os dados fictícios do universo Star Wars carregados pelas APIs. Nenhum dado real, credencial, token ou endereço interno aparece: o e-mail exibido é de um administrador fictício do sandbox.

Capturas com a identidade visual da [#124](https://github.com/adnerscarpelini/ouroboros-server/issues/124) e o login e o layout da [#134](https://github.com/adnerscarpelini/ouroboros-server/issues/134): tema escuro (padrão), Chrome headless em 1440x900, celular em 375x812 e animações desligadas (`prefers-reduced-motion`). O padrão visual das próximas telas está nos [mockups](../../design/backoffice/README.md), que não são prints e por isso ficam fora desta galeria.

## Login

Entrada do funcionário do banco, sem menu: só a conta `Admin` entra, pelo AdminGateway.

![Tela de login com o cartão "Entrar no backoffice", os campos E-mail e Senha, o botão Entrar e a indicação "Rede administrativa · AdminGateway"](login.png)

## Login recusado

Credenciais inválidas, conta de cliente, conta inativa ou bloqueada recebem a mesma mensagem genérica. O e-mail fica preenchido e a senha nunca volta para a página.

![Tela de login com o alerta "E-mail ou senha inválidos." acima dos campos, o e-mail preenchido e a senha vazia](login-invalid-credentials.png)

## Layout autenticado

Menu lateral com a página inicial e os grupos por serviço do backend, troca de tema no topo e, no rodapé do menu, o administrador da sessão com o botão de sair. Grupos sem telas ainda ficam ocultos.

![Layout do backoffice com o menu lateral (Início), o cartão do administrador com o papel Admin e o botão de sair, e a página inicial "Boas-vindas ao backoffice"](home.png)

## No celular

Abaixo de 900 px, o menu lateral fica empilhado acima do conteúdo.

<img src="home-mobile.png" alt="Layout no celular, com a marca, o menu Início e o cartão do administrador empilhados acima da página inicial" width="250">

## Tema claro

![Layout do backoffice no tema claro, com o mesmo menu lateral e a página inicial sobre fundo claro](home-light.png)

## Página não encontrada

Resposta a um endereço inexistente, no layout público e sem exigir sessão.

![Página 404 com o título "Página não encontrada" e o botão "Voltar ao início"](not-found.png)
