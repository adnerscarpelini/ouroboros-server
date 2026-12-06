<p align="center"><img src="logo.png" alt="Logo do Ouroboros Server" width="240" /></p>

# Ouroboros Server

Fintech fictícia e educacional em C#/.NET e PostgreSQL, cuja arquitetura aprovada é de microsserviços. O projeto desenvolve conhecimentos de domínio bancário, SOLID, Clean Architecture, segurança e operação de sistemas distribuídos, sem movimentar dinheiro real.

![Visão geral do backoffice no tema escuro, com o menu lateral (Visão geral, Convites com o contador de pendências, Integradores e Parâmetros), os cartões Convites pendentes e Integradores ativos e o bloco "Exige sua ação" com três convites para revisar](docs/screenshots/home.png)

> **[Veja a galeria de telas →](docs/screenshots/README.md)** Login, login recusado, visão geral (com um cartão indisponível), celular, tema claro, convites de administrador (abas, detalhe com linha do tempo, convite próprio, aprovação, recusa do serviço e novo convite), integradores (lista, filtro, cadastro, recusa do serviço, secret exibido uma vez e desativação), parâmetros do sistema (lista, detalhe com histórico, validação, conflito e valor sensível) e página não encontrada.

## Arquitetura

Cada serviço tem responsabilidade de negócio, processo e implantação próprios. Identity cuida de identidade e segurança; Notifications processa comunicações. Customers, Accounts, Transactions e o domínio financeiro só serão criados como serviços, em src/Services, quando houver funcionalidades aprovadas. Contas, saldo e lançamentos que exigem atomicidade pertencem à mesma fronteira financeira.

Cada serviço persistente possui banco e credencial próprios. Por decisão consciente de aprendizado, todos os bancos compartilham uma instância PostgreSQL em um único container Docker local para economizar recursos. Disponibilidade, CPU, memória e armazenamento são compartilhados.

A organização definida para o monorepo é por serviços em src/Services. Serviços HTTP possuem API própria; consumidores de mensagens podem executar como workers. Gateways finos, separados por público em src/Gateways, são pontos de entrada opcionais: no desenvolvimento, as APIs também podem ser acessadas diretamente.

A interface gráfica é o backoffice, a ferramenta do funcionário do banco: um cliente Blazor em src/Clients, com MudBlazor, que atende somente administradores e fala HTTP somente com o gateway administrativo, na rede interna. Ele é consumidor externo dos serviços e nunca acessa banco, broker ou código dos serviços. Os mockups das telas iniciais estão em [design/backoffice](design/backoffice/README.md).

- [Arquitetura](docs/architecture/README.md).
- [Backoffice](docs/architecture/backoffice.md): decisão, fronteiras e estrutura por serviço; [como executar](docs/development.md#executar-o-backoffice).
- [Estrutura dos serviços](docs/architecture/module-structure.md).
- [Estado de implementação](docs/implementation-status.md): disponibilidade e entregas pendentes.
- [Executar o checkout atual](docs/development.md): SDK, banco, testes e comandos.
- [Funcionalidades](docs/README.md).

## Qualidade

Testes de arquitetura protegem dependências e contratos. Integração usa PostgreSQL real para concorrência e atomicidade. Contratos distribuídos consideram idempotência, duplicatas, falhas e compatibilidade.

Entregas no [Project Ouroboros](https://github.com/users/adnerscarpelini/projects/1).
