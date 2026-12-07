# Configuração das chaves de autenticação

O WebApp e a WebApi usam duas chaves diferentes:

- **`Jwt:SigningKey`** assina e valida os tokens JWT usados para autorizar o acesso à API.
- **`InternalApi:Key`** protege as chamadas internas da WebApi para o WebApp. No login, a API encaminha as credenciais e a chave interna ao WebApp, que confere a chave antes de verificar a conta e emitir o token. A mesma chave protege a consulta de autorização administrativa.

A chave interna dificulta o acesso direto às rotas internas, mas não substitui a senha do usuário, o JWT, o HTTPS ou a restrição de acesso por rede.

## Configuração local

As chaves **não são criadas automaticamente**. Antes de iniciar os projetos pela primeira vez:

1. Abra o PowerShell no Windows, na raiz do repositório, com o SDK .NET instalado.
2. Gere e configure a chave interna executando o bloco abaixo inteiro.
3. Configure também a chave JWT, caso ainda não esteja configurada, seguindo a próxima seção.
4. Inicie ou reinicie o WebApp e a WebApi.

O comando abaixo gera uma chave aleatória de 32 bytes e grava o mesmo valor nos User Secrets dos dois projetos. Ele funciona no Windows PowerShell 5.1 e no PowerShell 7.

```powershell
$nomeChave = "InternalApi:Key"
$bytes = New-Object byte[] 32
$rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
try {
    $rng.GetBytes($bytes)
    $chave = [Convert]::ToBase64String($bytes)

    dotnet user-secrets set $nomeChave $chave --project .\WebApi\WebApi.csproj
    if ($LASTEXITCODE -ne 0) { throw "Falha ao configurar a chave na WebApi." }
    dotnet user-secrets set $nomeChave $chave --project .\WebApp\WebApp.csproj
    if ($LASTEXITCODE -ne 0) { throw "Falha ao configurar a chave no WebApp." }
}
finally {
    $rng.Dispose()
    [Array]::Clear($bytes, 0, $bytes.Length)
    Remove-Variable chave, bytes, rng, nomeChave -ErrorAction SilentlyContinue
}
```

Se um dos comandos falhar, corrija o problema e execute o bloco novamente para que os dois projetos recebam a mesma chave.

### Chave JWT

Se `Jwt:SigningKey` ainda não estiver configurada, execute o mesmo bloco novamente, substituindo **apenas** a primeira linha por:

```powershell
$nomeChave = "Jwt:SigningKey"
```

Essa segunda execução gera outra chave. Cada chave deve ter o mesmo valor nos dois projetos, mas a chave JWT e a chave interna devem ser diferentes. Não é necessário gerar uma nova chave JWT se ela já estiver configurada corretamente: alterá-la invalida os tokens assinados com a chave anterior.

## Cuidados e produção

- Os User Secrets são apropriados para desenvolvimento local, não são criptografados e não devem ser publicados ou compartilhados.
- Em produção, configure os segredos nos dois serviços por um gerenciador de segredos ou variáveis de ambiente seguras: `Jwt__SigningKey` e `InternalApi__Key`.
- Use HTTPS nas chamadas entre os serviços fora de Development e restrinja o acesso às rotas internas por rede quando possível.
- Configure `WebApi__BaseUrl` e `WebApp__BaseUrl` com URLs HTTPS e `Cors__AllowedOrigins__0` com a origem HTTPS do WebApp.
- Configure proxies confiáveis apenas em `Proxy:KnownProxies`; consulte [Configuração de proxy](configuracao-proxy.md).
- O Swagger está disponível apenas em Development. Não exponha publicamente `/metrics`.
- Consulte `WebApi\appsettings.Production.json` antes da implantação.
- Não inclua as chaves no código, em logs ou em pacotes distribuídos.

**Voltar:** [README do projeto](../README.md)
