Auditoria completa atualizada · 3 de dezembro de 2026

# Auditoria completa da API

Revisão pós-correções de segurança, autorização, integridade, desempenho, disponibilidade, contratos, datas, testes e operação.

## Atualização das correções · 4 de dezembro de 2026

Esta atualização complementa a auditoria histórica abaixo; quando houver divergência,
considere as informações desta seção para a versão atual.

- Projetos e ferramenta de migração atualizados para .NET 10.
- Situação e relacionamento de vendedores são validados; alterações de situação
  mantêm a data de exclusão consistente. O relacionamento aceita Contratado ou Externo.
- A migração SQLite adiciona chaves estrangeiras para vendas e fotos e índice único
  de foto por vendedor. A inicialização é interrompida para revisão se forem encontrados
  órfãos, fotos duplicadas ou alterações incompatíveis no esquema.
- As dimensões de imagens são verificadas antes da decodificação completa.
- As métricas registram o status final das respostas, inclusive erros não tratados.
- Após a gravação de uma venda, uma falha ao atualizar a lista é informada sem
  apresentar a operação concluída como malsucedida.
- Datas cadastrais são exibidas no horário de Brasília; valores antigos sem fuso
  são interpretados como UTC, sem conversão dos dados armazenados.
- O README foi atualizado, inclusive com o aviso de backup antes da migração.

**Validação:** as telas foram verificadas em ambiente isolado, inclusive em formato
móvel. A migração foi executada em uma cópia do banco, preservando os dados e as
sequências, com integridade e vínculos verificados. No banco em uso, a migração de
esquema ainda será aplicada na próxima inicialização da API atualizada. A suíte
completa em .NET 10 passou com **65 testes aprovados**, sem falhas ou testes ignorados.

**Ressalvas:** a paginação do detalhe de vendas continua para avaliação com volume
representativo; permanecem necessárias medições de carga e validações de produção.

## Resultado executivo

**Status atual: aprovado com ressalvas operacionais.**

A API e o WebApp compilam sem erros ou avisos. A suíte xUnit executada nesta auditoria passou com **36 testes aprovados**, incluindo CORS, rate limiting, correlation ID, paginação, fotos, Swagger, health, métricas e decodificação real de imagem.

Esta auditoria examinou código e testes locais. Não substitui teste de carga, teste de invasão externo, avaliação dos servidores de produção, análise de dependências publicada ou teste de recuperação de desastres.

## Resumo por área

| Área | Situação atual | Conclusão |
| --- | --- | --- |
| Autenticação JWT | **Aprovado** | Issuer, audience, validade, assinatura, algoritmo e chave mínima são validados. |
| Perfis e autorização | **Aprovado** | Consulta é separado de Administrador; último administrador e perfil atual são protegidos. |
| Integração WebApp/API | **Aprovado** | Alterações são revalidadas no WebApp antes da autorização administrativa. |
| Proteção contra abuso | **Aprovado** | Login limitado a 5 tentativas por IP por minuto com resposta 429 em português. |
| CORS | **Aprovado** | Política explícita usa somente origens configuradas em `Cors:AllowedOrigins`. |
| Swagger | **Corrigido** | Swagger fica disponível somente em Development; não existe configuração que habilite a interface em Production. |
| Validação de fotos | **Aprovado** | Tamanho, MIME e decodificação real por SkiaSharp são validados. |
| Paginação | **Implementada** | Vendas, vendedores, metas e fotos aceitam página e tamanho opcional com limite máximo de 200. |
| Observabilidade | **Implementada** | Correlation ID, Server-Timing, ActivitySource, contadores e exportador Prometheus foram adicionados. |
| Migrações SQLite | **Aprovado** | Bancos legados são analisados e duplicatas impedem a inicialização sem exclusão automática. |
| Datas | **Aprovado** | Auditoria usa UTC; datas comerciais são normalizadas como dia sem deslocamento para o Brasil. |
| Desempenho | **Não medido** | Paginação reduz carga futura, mas não há teste de carga ou medição de consultas em volume real. |

## Correções confirmadas nesta revisão

### Pendências da auditoria anterior

- OpenTelemetry com exportador Prometheus opcional por `Observability:PrometheusEnabled`; endpoint `/metrics`.
- Health check local em `/health/live`.
- `WebApi/appsettings.Production.json` criado com Swagger desabilitado, CORS vazio e Prometheus desabilitado por padrão.
- Imagens são decodificadas por SkiaSharp antes de serem armazenadas.
- Foto pode ser consultada explicitamente por `GET /api/v3/foto/arquivo/{fotoId}`, mantendo o legado por vendedor.
- Paginação continua disponível nos endpoints principais com limite máximo de 200.

### Segurança e entradas

- Login público limitado por IP com fixed window de 1 minuto e 5 tentativas.
- CORS restrito às origens configuradas, sem `AllowAnyOrigin`.
- Production exige CORS HTTPS explícito, aplica HSTS e redirecionamento HTTPS.
- Headers de proxy são aceitos somente de IPs listados em `Proxy:KnownProxies`, com limite de um proxy encaminhado.
- Swagger disponibilizado somente em Development.
- Mensagens públicas HTTP padronizadas em português.
- Correlation ID preservado pelo cabeçalho `X-Correlation-ID` ou gerado por requisição.
- Contadores básicos de requisições e erros foram adicionados ao pipeline.

### Dados e regras de negócio

- Perfil Consulta não pode alterar dados; Administrador é revalidado no WebApp.
- Último administrador não pode ser removido.
- Vendedor inativo permanece no histórico e suas vendas continuam preservadas.
- Exclusão física de vendedor continua bloqueada por vendas ou fotos vinculadas.
- Duplicações de metas não são apagadas por migration: a inicialização é interrompida para revisão.
- Banco demonstrativo contém 60 vendas, distribuídas em 2025 e 2026.

### Desempenho e contratos

- Consultas de vendas, vendedores e metas usam `AsNoTracking` quando aplicável.
- Paginação opcional preserva chamadas antigas sem parâmetros.
- Listagem de fotos retorna metadados e não transfere `ConteudoArquivo`.
- Rotas individuais continuam disponíveis para o conteúdo da foto.
- Upload valida extensão apenas pelo conteúdo/MIME e estrutura PNG/JPEG.

## Validação executada nesta auditoria

| Verificação | Resultado | Evidência |
| --- | --- | --- |
| Build WebApi | **Sucesso** | 0 erros e 0 avisos. |
| Build WebApp | **Sucesso** | 0 erros e 0 avisos. |
| Suíte xUnit completa | **Sucesso** | 36 testes aprovados; 0 falhas; 0 ignorados. |
| Novos controles | **Sucesso** | Testes cobrem CORS, 429, correlation ID, paginação, metadados de fotos e Swagger. |
| Perfis e migração | **Sucesso** | Testes integrados cobrem perfis, revogação imediata e duas variantes de banco legado. |
| Whitespace do repositório | **Sucesso** | `git diff --check` passou antes da geração deste relatório. |

## Riscos operacionais restantes

### 0. Medição de carga limitada

Uma execução local consecutiva fez 200 chamadas ao `/health/live`: mediana de 32,88 ms, p95 de 46,37 ms e máximo de 406,36 ms. Isso não mede banco, autenticação, uploads ou concorrência representativa.

**Ação:** repetir em ambiente controlado com dados representativos e ferramenta dedicada.

### 1. Observabilidade sem exportação externa

Correlation ID, ActivitySource, contadores e o endpoint Prometheus foram implementados. Falta integrar infraestrutura externa e configurar alertas persistentes.

**Ação:** integrar Prometheus, Grafana, Application Insights ou OpenTelemetry Collector sem registrar senha ou token.

### 2. Desempenho não medido em produção

Não há baseline de carga, latência por endpoint, uso de memória, concorrência ou plano de capacidade.

**Ação:** executar teste de carga em ambiente isolado com volume representativo e medir antes de otimizar.

### 4. Sem teste de penetração externo

Os testes cobrem lógica e integração local, não exploração real de rede, proxies, headers, uploads gigantes ou abuso distribuído.

**Ação:** contratar ou executar pentest autorizado, com relatório separado e reteste após correções.

## Positivos de segurança

- JWT com emissão por Identity confirmada e validação por issuer, audience, duração, assinatura e algoritmo.
- Operações administrativas exigem JWT e perfil atual Administrador revalidado no WebApp.
- POST, PUT, PATCH e DELETE do WebApp usam antifalsificação, exceto autenticação/protocolos públicos previstos.
- Identity usa senha com hash, lockout e exigência de e-mail confirmado para emissão de JWT.
- Uploads têm limite de tamanho, MIME permitido e validação estrutural.
- EF Core e parâmetros reduzem o risco de SQL injection nas consultas conhecidas.
- Migrações de bancos legados preservam metas duplicadas e interrompem sem apagar dados.
- Nenhuma credencial padrão foi encontrada nesta revisão.

## Plano de continuidade

1. Integrar OpenTelemetry ou Application Insights e configurar alertas de 401, 403, 429 e 5xx.
2. Executar teste de carga com dados representativos e medir latência, memória e consultas.
3. Configurar no deployment: certificado HTTPS, IP real do proxy, origens CORS HTTPS e segredo JWT.
4. Repetir pentest com carga real e validar metadados em imagens armazenadas.
5. Executar pentest autorizado e retestar todos os endpoints administrativos e públicos.
6. Manter a suíte xUnit completa e adicionar testes de carga apenas em projeto separado.

## Arquivos associados à auditoria

### Autenticação e segurança

- [Configuração das chaves JWT e interna](configuracao-chaves.md) — explicação e configuração necessárias para a comunicação entre os serviços.
- [Como testar a API com JWT](testar-api-com-jwt.md)
- [Bloqueio de login e proteção contra tentativas repetidas](revisao-bloqueio-lockout-autenticacao.md)

### CORS, proxy e contratos

- [Relatório de auditoria de CORS](auditoria-cors.md)
- [Configuração de proxy da aplicação](configuracao-proxy.md)
- [Uso do Swagger](schemas-dtos-swagger-api.md)

### Testes e interface

- [Plano de testes do sistema](plano-testes-sistema.md)
- [Atualização do DataTable ao inativar vendedores](atualizacao-datatable-inativacao-vendedor.md)

## Conclusão

A API está funcionalmente mais robusta após os controles de autorização, migração, CORS, abuso, paginação, fotos, datas e observabilidade. Os requisitos de compilação e testes locais estão atendidos.

A próxima prioridade deve ser validar o ambiente de produção e a carga real, antes de afirmar segurança operacional externa ou capacidade de escala.

**Voltar:** [README do projeto](../README.md)
