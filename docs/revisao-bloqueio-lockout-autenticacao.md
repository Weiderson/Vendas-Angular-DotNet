Segurança da autenticação

# Bloqueio após tentativas repetidas de login

Esta página explica como a autenticação web e a emissão de token tratavam
tentativas incorretas antes da alteração e como o fluxo ficou após a nova
configuração de bloqueio temporário.

## 1. Cenário anterior

O endpoint de token já verificava a senha pela Identity, mas a tela web configurava
o login com `lockoutOnFailure: false`. Os dois caminhos não aplicavam
exatamente a mesma política.

Comportamento anterior

```
var result = await signInManager.PasswordSignInAsync(
    model.Email,
    model.Password,
    model.RememberMe,
    false);
```

| Aspecto | Antes | Agora |
| --- | --- | --- |
| Login pela interface web | Não registrava falhas para bloquear o usuário. | Registra falhas e bloqueia temporariamente. |
| Login pela API de token | Já usava `lockoutOnFailure: true`. | Mantém o bloqueio e exige e-mail confirmado. |
| Política | Dependia dos padrões implícitos da Identity. | Define limite e duração explicitamente. |
| Recuperação | Não havia uma política de bloqueio uniforme. | O usuário aguarda o prazo ou aguarda a recuperação configurada. |

## 2. Problema identificado

Quando `lockoutOnFailure` era `false`, uma senha incorreta não
incrementava o contador de tentativas da conta. O usuário podia repetir a tentativa
indefinidamente sem que a Identity aplicasse um bloqueio temporário.

**Tentativa incorreta**
A senha não corresponde à conta.

**Sem bloqueio**
O contador não avançava quando o login pela tela usava `false`.

**Com bloqueio**
A partir da quinta falha, a conta é bloqueada por quinze minutos.

Essa diferença podia permitir comportamentos diferentes entre o login web e o
endpoint de emissão de token, embora ambos utilizassem o mesmo ASP.NET Identity.

## 3. Cenário atual

Política configurada no ASP.NET Identity

```
options.Lockout.AllowedForNewUsers = true;
options.Lockout.MaxFailedAccessAttempts = 5;
options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
```

A configuração permite bloqueio para usuários novos, define cinco tentativas
incorretas como limite e mantém a conta bloqueada por quinze minutos.

Login pela tela web

```
var result = await signInManager.PasswordSignInAsync(
    model.Email,
    model.Password,
    model.RememberMe,
    lockoutOnFailure: true);
```

Emissão de token pela API

```
var signInResult = await signInManager.CheckPasswordSignInAsync(
    user,
    request.Password,
    lockoutOnFailure: true);
```

Os dois caminhos agora contam falhas pela Identity. Além disso, o endpoint de token
rejeita contas cujo e-mail ainda não foi confirmado antes de verificar a senha.

**O bloqueio é temporário:** após quinze minutos, uma nova tentativa
pode ser feita conforme o estado da conta e a política do Identity. Senhas
corretas não dependem de reinicialização da aplicação para encerrar o bloqueio.

## 4. Aplicação da mudança

1. Atualize o projeto WebApp com a configuração de `Lockout`.
2. Confirme que o login web usa `lockoutOnFailure: true`.
3. Mantenha o endpoint de token com a mesma opção.
4. Reimplante o WebApp para carregar a nova política na inicialização.
5. Teste cinco senhas incorretas seguidas e confirme o bloqueio temporário.
6. Teste uma conta válida após o prazo ou por meio do fluxo administrativo autorizado.

**Comportamento esperado:** um usuário bloqueado recebe uma falha de
autenticação até que o período expire. A aplicação não revela uma diferença
detalhada entre usuário inexistente, e-mail não confirmado ou senha incorreta.

Esta mudança não altera o banco, as rotas, o JWT ou as URLs dos serviços. Ela
padroniza os dois caminhos de autenticação e aplica uma proteção temporária contra
tentativas automatizadas repetidas.

Resumo: a tela web passou a contar tentativas inválidas como o endpoint de token.
Após cinco falhas, novas contas são bloqueadas por quinze minutos.
