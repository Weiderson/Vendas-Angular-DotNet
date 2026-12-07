Autenticação · Guia local

# Como testar a API com JWT

A WebApi oferece o endpoint de login e encaminha as credenciais ao WebApp, que verifica
se a conta do Identity tem o e-mail confirmado antes de emitir o token. Depois, o Swagger
envia o token no cabeçalho Bearer.

## Antes de começar

- Use o terminal **PowerShell** no diretório raiz do repositório, não o Prompt de Comando.
- Configure `Jwt:SigningKey` e `InternalApi:Key` nos dois projetos conforme [Configuração das chaves](configuracao-chaves.md); são chaves diferentes.
- Tenha uma conta cadastrada e com o e-mail confirmado. Se ainda não tiver, acesse `http://localhost:5085/Account/Register`. Em Development sem SMTP, o link de confirmação é registrado nos logs do WebApp.
- Inicie a API e o WebApp em terminais separados e mantenha ambos abertos.

## 1. Inicie a API

Em um terminal PowerShell, na raiz do repositório:

`dotnet run --project .\WebApi\WebApi.csproj --launch-profile http`

A API ficará disponível em `http://localhost:5152`.

## 2. Inicie o WebApp

Abra outro terminal PowerShell, também na raiz:

`dotnet run --project .\WebApp\WebApp.csproj --launch-profile http`

O WebApp ficará disponível em `http://localhost:5085`.

## 3. Solicite o token

Abra um terceiro terminal PowerShell e cole o bloco completo. A senha será solicitada sem aparecer na tela.

```
$email = Read-Host "E-mail cadastrado no WebApp"
$senhaSegura = Read-Host "Senha" -AsSecureString
$credencial = [System.Management.Automation.PSCredential]::new($email, $senhaSegura)

$body = @{
    email = $credencial.UserName
    password = $credencial.GetNetworkCredential().Password
} | ConvertTo-Json -Compress

$resposta = Invoke-RestMethod -Uri "http://localhost:5152/api/v1/auth/login" -Method Post -ContentType "application/json" -Body $body

$resposta | Select-Object token_type, expires_in
$resposta.access_token | Set-Clipboard
Write-Host "Token copiado. Cole-o em Authorize no Swagger."
```

A resposta informa `token_type = Bearer` e `expires_in = 900` (15 minutos).
O token não é impresso pelo script; ele é copiado para a área de transferência.

## 4. Autorize no Swagger

1. Abra `http://localhost:5152/swagger`.
2. Clique em **Authorize**.
3. Cole o token copiado e confirme. Cole somente o token: não digite `Bearer`, pois o Swagger adiciona o prefixo.
4. Execute uma operação protegida, por exemplo `GET /api/v1/venda`.

## O que esperar

**Token válido:** a operação autorizada responde normalmente, geralmente com `200 OK`.

**Sem token, token inválido ou expirado:** a API responde `401 Unauthorized`. Solicite outro token pelo WebApp.

**Credenciais incorretas:** `POST /api/v1/auth/login` responde `401 Unauthorized`.

## Se não conectar

Confirme que as duas aplicações continuam rodando e que as portas são
WebApp `5085` e API `5152`. Se a API retornar
`503 Service Unavailable`, confirme que o WebApp está acessível na URL configurada.
Se o WebApp retornar erro interno,
verifique se `Jwt:SigningKey` e `InternalApi:Key` estão configuradas nos User Secrets dos dois projetos
com o mesmo valor em cada projeto, usando chaves distintas entre si.
Uma chave interna diferente entre os serviços também faz a API responder `503`.

Mantenha o token privado. Ele concede acesso às operações protegidas até expirar.
