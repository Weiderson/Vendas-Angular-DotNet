# Sistema de Projeção de Vendas

Acompanhe as vendas do ano, compare o realizado com a meta e veja o desempenho de cada vendedor. A mesma aplicação reúne a gestão de vendas, vendedores e metas.

[Ver demonstração](#demonstração) · [Pré-release para testes](#pré-release-para-testes) · [Executar localmente](#executar-localmente) · [Arquitetura](#arquitetura)

## Demonstração

![Painel de projeção com dados fictícios, progresso da meta anual e resultados por vendedor](docs/images/demonstracao-projecao.png)

Com a aplicação em execução, escolha **Ver demonstração** na página inicial ou abra [a demonstração local](http://127.0.0.1:5087/Demonstracao). Você pode trocar o ano e abrir os detalhes de cada vendedor. A demonstração usa dados fictícios e dispensa cadastro.

## O que você pode fazer

- **Acompanhar resultados.** Consulte o total vendido, o progresso da meta e os resultados por vendedor e por grupo.
- **Planejar metas.** Defina uma meta anual, simule um acréscimo para vendedores externos e confira o rateio antes de salvar. Ajustes posteriores usam a equipe registrada para aquele ano.
- **Gerenciar vendas e vendedores.** Registre vendas, atualize cadastros e fotos e inative vendedores preservando o histórico de vendas.
- **Controlar o acesso.** O perfil Consulta pode visualizar os dados. Administradores também podem alterar registros e gerenciar perfis.

## Evolução do projeto

Este projeto é a versão Angular do [WebApp-WebApi-Vendas](https://github.com/Weiderson/WebApp-WebApi-Vendas), desenvolvido originalmente em ASP.NET Core MVC e Web API. Toda a interface, incluindo as telas de conta e os modos clássicos, é renderizada em Angular. A API e o ASP.NET Core Identity continuam responsáveis pelas regras de negócio e pelo acesso.

## Pré-release para testes

O pacote de avaliação para Windows permite executar a aplicação localmente com dados fictícios. Ele requer o **ASP.NET Core Runtime 10 para Windows**. Depois de extrair o ZIP, siga o **LEIA-ME.md** e execute **Iniciar.cmd**. Na primeira execução, o inicializador cria os bancos SQLite de teste e as chaves locais.

[Baixar o ZIP para Windows](https://github.com/Weiderson/Vendas-Angular-DotNet/releases/download/candidato-2026-12-08/Vendas-Angular-DotNet-candidato-2026-12-08.zip) · [Ver a pré-release e as notas](https://github.com/Weiderson/Vendas-Angular-DotNet/releases/tag/candidato-2026-12-08)


## Executar localmente

Para avaliar em um checkout novo no Windows, use **.NET SDK 10**, **Node.js 24.15 ou superior da série 24**, **pnpm 11** e PowerShell. Em desenvolvimento, a configuração padrão usa SQLite. A API pode preencher um banco vazio com dados fictícios.

**1. Gere os arquivos da interface.** Execute a partir da raiz do projeto.

```powershell
pnpm --dir WebApp/ClientAngular install --frozen-lockfile --ignore-scripts
pnpm --dir WebApp/ClientAngular build
```

**2. Configure as chaves locais** usadas pela API e pela WebApp. Se ambas já estiverem configuradas para esta instalação, siga para a próxima etapa. [Guia de configuração das chaves](docs/configuracao-chaves.md)

**3. Inicie a API** em um terminal PowerShell, na raiz do repositório.

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:WebApp__BaseUrl = 'http://127.0.0.1:5087/'
$env:Cors__AllowedOrigins__0 = 'http://127.0.0.1:5087'
dotnet run --project ./WebApi/WebApi.csproj --no-launch-profile -- --urls http://127.0.0.1:5154
```

**4. Inicie a WebApp** em outro terminal PowerShell, também na raiz.

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:WebApi__BaseUrl = 'http://127.0.0.1:5154/'
dotnet run --project ./WebApp/WebApp.csproj --no-launch-profile -- --urls http://127.0.0.1:5087
```

| Quero acessar | Endereço local |
| --- | --- |
| Página inicial | [Painel de Vendas](http://127.0.0.1:5087/) |
| Projeção com dados fictícios, sem login | [Demonstração](http://127.0.0.1:5087/Demonstracao) |
| Gestão de vendas, com login | [Vendas](http://127.0.0.1:5087/Vendas) |
| Documentação da API em desenvolvimento | [Swagger](http://127.0.0.1:5154/swagger) |

<details>
<summary>Avaliar os fluxos com login</summary>

Crie uma conta e confirme o e-mail. Em desenvolvimento, se o SMTP estiver desativado, o terminal da WebApp exibe o link de confirmação. As novas contas entram com perfil **Consulta**.

Para definir o primeiro administrador, execute o comando abaixo no ambiente de desenvolvimento da WebApp e informe o e-mail da conta confirmada. Entre novamente para usar o novo perfil.

```powershell
dotnet run --project ./WebApp/WebApp.csproj --no-launch-profile -- --configurar-administrador
```

</details>

## Arquitetura

| Parte | Responsabilidade |
| --- | --- |
| `WebApp/ClientAngular` | Interface Angular, incluindo projeção, demonstração, gestão e contas. |
| `WebApp/` | Aplicação ASP.NET Core MVC, autenticação com Identity e entrega dos dados usados pelo Angular. |
| `WebApi/` | API REST versionada, regras de negócio e persistência com Entity Framework Core. |
| `tests/Vendas.IntegrationTests/` | Testes unitários e integrados com xUnit, bancos e servidores temporários. |

A WebApp mantém contas e perfis em um banco separado. O painel lê o banco de negócio e as operações de alteração passam pela API. O projeto inclui migrações para SQLite e PostgreSQL. A API expõe `/health/live` e `/health/ready` para acompanhamento dos serviços.

<details>
<summary>PostgreSQL e migração de instalações existentes</summary>

O `compose.yaml` prepara os bancos `vendas_db` e `vendas_identity_db`. Configure `POSTGRES_PASSWORD` antes de executar `docker compose up -d`. Ajuste `ConnectionStrings__PostgresBusinessDatabase` nos dois serviços e `ConnectionStrings__PostgresUsersDatabase` na WebApp. Defina `Database__RequirePostgreSql=true` para exigir PostgreSQL. Para preencher um banco de negócio vazio com exemplos, use `Database__SeedDemoData=true` na API.

Se estiver migrando de SQLite, faça uma cópia de segurança e use `--importar-dados` na API e `--importar-acessos` na WebApp, passando o caminho do respectivo arquivo. As importações são independentes e preservam os vínculos dos registros.

Para uma implantação publicada, configure os segredos e as URLs HTTPS conforme o guia. [Segredos e configuração de produção](docs/configuracao-chaves.md#cuidados-e-produção)

</details>

### Testes

Gere os arquivos da interface conforme a instalação e execute:

```powershell
dotnet test ./tests/Vendas.IntegrationTests/Vendas.IntegrationTests.csproj
```

O teste opcional de concorrência na alteração de perfis usa um PostgreSQL descartável informado em `VENDAS_TEST_POSTGRES_CONNECTION`. [Auditoria técnica da API](docs/auditoria-completa-api.md)

## Autor

**Weiderson Mendes Queiroz - Analista Desenvolvedor .NET**

- [LinkedIn](https://www.linkedin.com/in/weiderson)
- [E-mail](mailto:weidersn@protonmail.com)
