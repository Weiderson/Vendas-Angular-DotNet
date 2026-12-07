# Plano de testes do sistema

## Objetivo

Validar autenticação, perfis, dados de negócio, API, interface e migrações em ambiente controlado.

## Testes existentes

O projeto contém testes xUnit em `tests/Vendas.IntegrationTests`:

- regras unitárias de CPF, metas, vendas e painel;
- integração de perfis e revogação;
- preservação de bancos legados;
- CORS e rate limiting;
- correlation ID e paginação;
- upload e validação de imagens;
- health check e métricas;
- Swagger em Development.

## Executar

Na raiz do repositório:

```powershell
dotnet restore .\WebApp\WebApp.csproj
dotnet restore .\WebApi\WebApi.csproj
dotnet test .\tests\Vendas.IntegrationTests\Vendas.IntegrationTests.csproj
```

## Casos prioritários

| Área | Caso | Resultado esperado |
| --- | --- | --- |
| Cadastro | E-mail novo e e-mail duplicado | Conta criada ou mensagem segura |
| Login | Senha correta e incorreta | Acesso ou recusa sem revelar detalhes |
| Lockout | Cinco tentativas incorretas | Bloqueio temporário |
| Perfis | Administrador e Consulta | Alterações restritas ao Administrador |
| Vendas | Valor, data e vendedor válidos ou inválidos | Persistência somente de dados válidos |
| Metas | Ano, valor e duplicidade | Validação e conflito explícitos |
| Vendedores | Ativar e inativar | Histórico preservado |
| Fotos | PNG/JPEG válidos e arquivos inválidos | Upload válido ou rejeição segura |
| CORS | Origem permitida e origem externa | Cabeçalho permitido somente para origem configurada |
| Migração | Banco com ou sem histórico | Migração segura sem apagar duplicatas |
