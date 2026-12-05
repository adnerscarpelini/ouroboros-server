# Galeria de telas

Prints reais do backoffice em execução, sem dados: a página inicial não lê dados de negócio, e nenhum dado real, credencial ou endereço interno aparece. Quando as telas administrativas chegarem, os prints usarão os dados fictícios do universo Star Wars carregados pelas APIs.

Capturas com a identidade visual da [#124](https://github.com/adnerscarpelini/ouroboros-server/issues/124): tema escuro (padrão), Chrome headless em 1440x900, celular em 375x812 e animações desligadas (`prefers-reduced-motion`). As seções da página inicial são recortes da página inteira na mesma largura. Galeria criada na [#133](https://github.com/adnerscarpelini/ouroboros-server/issues/133), com o projeto já renomeado para `Ouroboros.Backoffice`.

A página inicial é a vitrine da #124 e será substituída pela tela de login e pelo layout do backoffice na [#134](https://github.com/adnerscarpelini/ouroboros-server/issues/134). O padrão visual das próximas telas está nos [mockups](../../design/backoffice/README.md), que não são prints e por isso ficam fora desta galeria.

## Página inicial

Destaque do projeto, com navegação no topo, chamadas para a arquitetura e o código e o cartão de um trace de cadastro passando por gateway, Identity e Notifications.

![Página inicial no tema escuro: título "Um banco que se reconstrói serviço a serviço", botões "Explorar a arquitetura" e "Ver o código" e cartão do trace de um cadastro](home.png)

## Arquitetura

O caminho de uma requisição: backoffice, gateway, Identity, RabbitMQ e Notifications, cada um com o seu papel.

![Seção de arquitetura com cinco cartões ligados por setas: Backoffice, Gateway, Identity, RabbitMQ e Notifications](home-architecture.png)

## Pilares

As garantias do projeto: fronteiras entre serviços (o backoffice sem banco, só HTTP), tokens assinados, entrega confiável, observabilidade e qualidade na esteira.

![Seção de pilares com os cartões Fronteiras que não se cruzam, Tokens assinados, Entrega confiável, Observabilidade de ponta a ponta e Qualidade na esteira](home-pillars.png)

## Página não encontrada

Resposta a um endereço inexistente, com o botão de volta ao início e o rodapé.

![Página 404 com o título "Página não encontrada" e o botão "Voltar ao início"](not-found.png)

## No celular

<img src="home-mobile.png" alt="Página inicial no celular, com o menu compacto no topo e os botões empilhados" width="250">

## Tema claro

![Página inicial no tema claro, com o mesmo título e o cartão do trace sobre fundo claro](home-light.png)
