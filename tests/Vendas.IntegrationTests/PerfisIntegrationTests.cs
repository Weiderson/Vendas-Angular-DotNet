using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using SkiaSharp;

namespace Vendas.IntegrationTests;

public sealed class PerfisIntegrationTests(ProjetosFixture projetos) : IClassFixture<ProjetosFixture>
{

    [Fact]
    public async Task DemonstracaoPublicaUsaApenasDadosFicticios()
    {
        await using var ambiente = new AmbienteIntegracao(projetos);
        await ambiente.IniciarAsync();
        using var visitante = AmbienteIntegracao.CriarCliente();
        var url = ambiente.WebAppUrl;
        var home = await ObterAsync(visitante, url + "/");
        Assert.Contains("data-pagina=\"inicio\"", home.Corpo);
        var demonstracao = await ObterAsync(visitante, url + "/Demonstracao");
        Assert.Equal(HttpStatusCode.OK, demonstracao.Status);
        Assert.DoesNotContain("data-url-desativar", demonstracao.Corpo);
        Assert.DoesNotContain("painel-token", demonstracao.Corpo);

        var dados = await visitante.GetFromJsonAsync<JsonElement>(url + "/Demonstracao/Dados?ano=2025");
        Assert.Equal(2025, dados.GetProperty("anoSelecionado").GetInt32());
        var vendedor = dados.GetProperty("vendedores").EnumerateArray().First();
        Assert.Equal("Camila", vendedor.GetProperty("nomeCompleto").GetString());
        Assert.False(vendedor.TryGetProperty("email", out _));
        var vendas = await visitante.GetFromJsonAsync<JsonElement>(url + "/Demonstracao/Detalhes?id=1&ano=2025");
        Assert.Equal(vendedor.GetProperty("valorTotal").GetDecimal(), vendas.GetProperty("valorTotal").GetDecimal());
        Assert.Contains("/Account/Login", (await ObterAsync(visitante, url + "/Projecao")).Url);
        Assert.Contains("/Account/Login", (await ObterAsync(visitante, url + "/VendedorApp/DadosPainelReact?ano=2025")).Url);
    }

    [Fact]
    public async Task UsuariosReactAplicaOsPerfisComAsMesmasProtecoes()
    {
        await using var ambiente = new AmbienteIntegracao(projetos);
        await ambiente.IniciarAsync();
        using var admin = AmbienteIntegracao.CriarCliente();
        using var consulta = AmbienteIntegracao.CriarCliente();
        var app = ambiente.WebAppUrl;
        var rota = app + "/Usuarios";
        var alteracao = app + "/Usuarios/AlterarPerfilReact";
        await LoginAsync(admin, app, "admin@example.invalid");
        await LoginAsync(consulta, app, "consulta@example.invalid");

        var pagina = await ObterAsync(admin, app + "/Usuarios/React");
        Assert.Equal(HttpStatusCode.OK, pagina.Status);
        Assert.Equal(rota, pagina.Url);
        Assert.Contains("<app-usuarios", pagina.Corpo);
        Assert.Contains("data-contas", pagina.Corpo);
        Assert.Contains("consulta@example.invalid", pagina.Corpo);
        Assert.Equal(HttpStatusCode.Forbidden, (await ObterAsync(consulta, rota)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await EnviarFormularioAsync(consulta, alteracao, new()
        {
            ["id"] = "invalido", ["perfil"] = "Administrador"
        })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await EnviarFormularioAsync(admin, alteracao, new()
        {
            ["id"] = "invalido", ["perfil"] = "Administrador"
        })).Status);

        string adminId;
        string consultaId;
        using (var db = AmbienteIntegracao.Abrir(ambiente.UsuariosDb))
        {
            adminId = (string)AmbienteIntegracao.Escalar(db, "SELECT Id FROM AspNetUsers WHERE NormalizedEmail=$email",
                ("$email", "ADMIN@EXAMPLE.INVALID"))!;
            consultaId = (string)AmbienteIntegracao.Escalar(db, "SELECT Id FROM AspNetUsers WHERE NormalizedEmail=$email",
                ("$email", "CONSULTA@EXAMPLE.INVALID"))!;
        }

        async Task<Resposta> AlterarAsync(string id, string perfil)
        {
            var atual = await ObterAsync(admin, rota);
            return await EnviarFormularioAsync(admin, alteracao, new()
            {
                ["id"] = id, ["perfil"] = perfil, ["__RequestVerificationToken"] = Antiforgery(atual.Corpo)
            });
        }
        var bloqueada = await AlterarAsync(adminId, "Consulta");
        Assert.Equal(rota, bloqueada.Url);
        Assert.Contains("último administrador", WebUtility.HtmlDecode(bloqueada.Corpo));

        var promovida = await AlterarAsync(consultaId, "Administrador");
        Assert.Equal(rota, promovida.Url);
        Assert.Contains("Perfil atualizado", WebUtility.HtmlDecode(promovida.Corpo));
        Assert.Contains("/Account/Login", (await ObterAsync(consulta, app + "/VendaApi/React")).Url);

        await LoginAsync(consulta, app, "consulta@example.invalid");
        Assert.Equal(HttpStatusCode.OK, (await ObterAsync(consulta, rota)).Status);
        Assert.Contains("Perfil atualizado", WebUtility.HtmlDecode((await AlterarAsync(consultaId, "Consulta")).Corpo));
        await LoginAsync(consulta, app, "consulta@example.invalid");
        Assert.Equal(HttpStatusCode.Forbidden, (await ObterAsync(consulta, rota)).Status);
    }

    [Fact]
    public async Task MetasReactAtualizaAProjecaoDoAnoSelecionado()
    {
        await using var ambiente = new AmbienteIntegracao(projetos);
        await ambiente.IniciarAsync();
        using var admin = AmbienteIntegracao.CriarCliente();
        using var consulta = AmbienteIntegracao.CriarCliente();
        var url = ambiente.WebAppUrl;
        const int ano = 2091;
        await LoginAsync(admin, url, "admin@example.invalid");
        await LoginAsync(consulta, url, "consulta@example.invalid");

        var tela = await ObterAsync(admin, url + $"/ProjecaoApi/React?ano={ano}");
        Assert.Equal(HttpStatusCode.OK, tela.Status);
        Assert.Contains("<app-metas", tela.Corpo);
        Assert.Contains("data-administrador=\"true\"", tela.Corpo);

        var telaConsulta = await ObterAsync(consulta, url + "/ProjecaoApi/React");
        Assert.Equal(HttpStatusCode.OK, telaConsulta.Status);
        Assert.Contains("data-administrador=\"false\"", telaConsulta.Corpo);
        Assert.DoesNotContain("metas-token", telaConsulta.Corpo);
        Assert.Equal(HttpStatusCode.OK, (await ObterAsync(consulta, url + "/ProjecaoApi/Listar")).Status);

        var token = Antiforgery(tela.Corpo);
        async Task<HttpStatusCode> EnviarMetaAsync(HttpClient cliente, HttpMethod metodo, string caminho, string valor)
        {
            using var req = new HttpRequestMessage(metodo, url + "/ProjecaoApi/" + caminho);
            req.Headers.Add("X-Requested-With", "XMLHttpRequest");
            req.Headers.Add("RequestVerificationToken", token);
            req.Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["ano"] = ano.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["valor"] = valor
            });
            using var resposta = await cliente.SendAsync(req);
            return resposta.StatusCode;
        }

        Assert.Equal(HttpStatusCode.Forbidden, await EnviarMetaAsync(consulta, HttpMethod.Post, "Criar", "450000"));
        Assert.Equal(HttpStatusCode.BadRequest, await EnviarMetaAsync(admin, HttpMethod.Post, "Criar", "2147483648"));
        Assert.Equal(HttpStatusCode.OK, await EnviarMetaAsync(admin, HttpMethod.Post, "Criar", "450000"));
        Assert.Equal(HttpStatusCode.Conflict, await EnviarMetaAsync(admin, HttpMethod.Post, "Criar", "450000"));
        Assert.Equal(HttpStatusCode.OK, await EnviarMetaAsync(admin, HttpMethod.Put, "Editar", "620000"));

        var metas = await consulta.GetFromJsonAsync<JsonElement>(url + "/ProjecaoApi/Listar");
        var editada = metas.EnumerateArray().Single(item => item.GetProperty("ano").GetInt32() == ano);
        Assert.Equal(620000L, editada.GetProperty("valor").GetInt64());
        var painel = await consulta.GetFromJsonAsync<JsonElement>(url + $"/VendedorApp/DadosPainelReact?ano={ano}");
        Assert.Equal(ano, painel.GetProperty("anoSelecionado").GetInt32());
        Assert.Equal(620000m, painel.GetProperty("projecao").GetDecimal());
    }

    [Fact]
    public async Task RateioAnualMantemOTotalEOsParticipantesAoEditar()
    {
        await using var ambiente = new AmbienteIntegracao(projetos);
        await ambiente.IniciarAsync();
        using var admin = AmbienteIntegracao.CriarCliente();
        using var consulta = AmbienteIntegracao.CriarCliente();
        using (var db = AmbienteIntegracao.Abrir(ambiente.NegocioDb))
            AmbienteIntegracao.Executar(db, """
                UPDATE Vendedores SET Situacao = CASE WHEN Id BETWEEN 1 AND 4 THEN 'Ativo' ELSE 'Inativo' END,
                    Relacionamento = CASE WHEN Id = 4 THEN 'Externo' ELSE 'Contratado' END;
                """);

        var url = ambiente.WebAppUrl;
        await LoginAsync(admin, url, "admin@example.invalid");
        await LoginAsync(consulta, url, "consulta@example.invalid");
        var tela = await ObterAsync(admin, url + "/Metas?ano=2090");
        var token = Antiforgery(tela.Corpo);
        Assert.Contains("data-url-previa=\"/Metas/1000/Previa\"", tela.Corpo);

        async Task<HttpResponseMessage> Enviar(HttpClient cliente, HttpMethod metodo, string acao, int valor, bool editar, string? versao = null)
        {
            using var req = new HttpRequestMessage(metodo, url + "/Metas/2090/" + acao);
            req.Headers.Add("RequestVerificationToken", token);
            req.Headers.Add("X-Requested-With", "XMLHttpRequest");
            req.Content = JsonContent.Create(new { valor, percentualExterno = 10, editar, versao });
            return await cliente.SendAsync(req);
        }

        using var proibida = await Enviar(consulta, HttpMethod.Put, "Rateio", 100_000, false);
        Assert.Equal(HttpStatusCode.Forbidden, proibida.StatusCode);
        using var previa = await Enviar(admin, HttpMethod.Post, "Previa", 100_000, false);
        Assert.Equal(HttpStatusCode.OK, previa.StatusCode);
        var previaJson = await previa.Content.ReadFromJsonAsync<JsonElement>();
        var parcelas = previaJson.GetProperty("vendedores").EnumerateArray().ToArray();
        Assert.Equal(4, parcelas.Length);
        Assert.Equal(10_000_000L, parcelas.Sum(item => item.GetProperty("centavos").GetInt64()));
        Assert.Equal(2_682_927L, parcelas.Single(item => item.GetProperty("vendedor").GetProperty("externo").GetBoolean()).GetProperty("centavos").GetInt64());

        using var salvo = await Enviar(admin, HttpMethod.Put, "Rateio", 100_000, false);
        Assert.Equal(HttpStatusCode.OK, salvo.StatusCode);
        using (var db = AmbienteIntegracao.Abrir(ambiente.NegocioDb))
            AmbienteIntegracao.Executar(db, "UPDATE Vendedores SET Situacao = 'Inativo' WHERE Id = 4;");

        var metas = await admin.GetFromJsonAsync<JsonElement>(url + "/ProjecaoApi/Listar");
        var versao = metas.EnumerateArray().Single(meta => meta.GetProperty("ano").GetInt32() == 2090)
            .GetProperty("versao").GetString();
        Assert.NotNull(versao);
        using var semVersao = await Enviar(admin, HttpMethod.Put, "Rateio", 110_000, true);
        Assert.Equal(HttpStatusCode.Conflict, semVersao.StatusCode);

        using var editado = await Enviar(admin, HttpMethod.Put, "Rateio", 120_000, true, versao);
        Assert.Equal(HttpStatusCode.OK, editado.StatusCode);
        using var previaAntiga = await Enviar(admin, HttpMethod.Post, "Previa", 130_000, true, versao);
        Assert.Equal(HttpStatusCode.Conflict, previaAntiga.StatusCode);
        using var edicaoAntiga = await Enviar(admin, HttpMethod.Put, "Rateio", 130_000, true, versao);
        Assert.Equal(HttpStatusCode.Conflict, edicaoAntiga.StatusCode);
        var painel = await consulta.GetFromJsonAsync<JsonElement>(url + "/VendedorApp/DadosPainelReact?ano=2090&incluirInativos=true");
        var grupos = painel.GetProperty("metasPorGrupo").EnumerateArray().ToArray();
        Assert.Equal(120_000m, grupos.Sum(item => item.GetProperty("meta").GetDecimal()));
        Assert.Equal(32_195.12m, grupos.Single(item => item.GetProperty("grupo").GetString() == "Externos").GetProperty("meta").GetDecimal());
        var historico = await consulta.GetFromJsonAsync<JsonElement>(url + "/VendedorApp/DadosPainelReact?ano=2026");
        Assert.Equal(JsonValueKind.Null, historico.GetProperty("metasPorGrupo").ValueKind);
    }

    [Fact]
    public async Task CadastroReactUsaAsRegrasEPermissoesDosVendedores()
    {
        await using var ambiente = new AmbienteIntegracao(projetos);
        await ambiente.IniciarAsync();
        using var admin = AmbienteIntegracao.CriarCliente();
        using var consulta = AmbienteIntegracao.CriarCliente();
        var url = ambiente.WebAppUrl + "/VendedorApi/";
        await LoginAsync(admin, ambiente.WebAppUrl, "admin@example.invalid");
        await LoginAsync(consulta, ambiente.WebAppUrl, "consulta@example.invalid");
        var pagina = await ObterAsync(admin, url + "React");
        Assert.Equal(HttpStatusCode.OK, pagina.Status);
        Assert.Contains("<app-vendedores", pagina.Corpo);
        Assert.Contains("data-administrador=\"true\"", pagina.Corpo);
        var paginaConsulta = await ObterAsync(consulta, url + "React");
        Assert.Equal(HttpStatusCode.OK, paginaConsulta.Status);
        Assert.Contains("data-administrador=\"false\"", paginaConsulta.Corpo);
        Assert.DoesNotContain("vendedores-token", paginaConsulta.Corpo);
        Assert.Equal(HttpStatusCode.OK, (await ObterAsync(consulta, url + "Listar")).Status);

        var token = Antiforgery(pagina.Corpo);
        async Task<HttpStatusCode> EnviarAsync(HttpClient cliente, HttpMethod metodo, string caminho, HttpContent? body = null)
        {
            using var req = new HttpRequestMessage(metodo, url + caminho) { Content = body };
            req.Headers.Add("X-Requested-With", "XMLHttpRequest");
            req.Headers.Add("RequestVerificationToken", token);
            using var response = await cliente.SendAsync(req);
            return response.StatusCode;
        }

        var campos = new Dictionary<string, string>
        {
            ["nomeCompleto"] = "Cadastro React Teste",
            ["documentoTipo"] = "CPF",
            ["documentoNumero"] = "11111111111",
            ["email"] = "cadastro.react@example.invalid",
            ["telefone"] = "11900000000",
            ["Relacionamento"] = "Contratado"
        };
        Assert.Equal(HttpStatusCode.Forbidden, await EnviarAsync(consulta, HttpMethod.Post, "Criar", new FormUrlEncodedContent(campos)));
        Assert.Equal(HttpStatusCode.BadRequest, await EnviarAsync(admin, HttpMethod.Post, "Criar", new FormUrlEncodedContent(campos)));
        campos["documentoTipo"] = "RG";
        campos["documentoNumero"] = "TESTE-VENDEDOR-REACT";
        Assert.Equal(HttpStatusCode.OK, await EnviarAsync(admin, HttpMethod.Post, "Criar", new FormUrlEncodedContent(campos)));

        async Task<JsonElement> BuscarAsync()
        {
            var lista = await admin.GetFromJsonAsync<JsonElement>(url + "Listar");
            return lista.EnumerateArray().Single(v => v.GetProperty("documentoNumero").GetString() == campos["documentoNumero"]);
        }
        var criado = await BuscarAsync();
        var id = criado.GetProperty("id").GetInt64();
        campos["Id"] = id.ToString(System.Globalization.CultureInfo.InvariantCulture);
        campos["nomeCompleto"] = "Cadastro React Editado";
        campos["Relacionamento"] = "Externo";
        Assert.Equal(HttpStatusCode.OK, await EnviarAsync(admin, HttpMethod.Put, "Editar", new FormUrlEncodedContent(campos)));
        var editado = await BuscarAsync();
        Assert.Equal(campos["nomeCompleto"], editado.GetProperty("nomeCompleto").GetString());
        Assert.Equal("Externo", editado.GetProperty("relacionamento").GetString());
        Assert.Equal("Ativo", editado.GetProperty("situacao").GetString());

        using var foto = new MultipartFormDataContent();
        foto.Add(new StringContent(campos["Id"]), "vendedorId");
        using var bitmap = new SKBitmap(1, 1);
        bitmap.Erase(SKColors.Blue);
        using var imagem = SKImage.FromBitmap(bitmap);
        using var dadosImagem = imagem.Encode(SKEncodedImageFormat.Png, 100);
        using var arquivo = new ByteArrayContent(dadosImagem.ToArray());
        arquivo.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        foto.Add(arquivo, "file", "teste.png");
        Assert.Equal(HttpStatusCode.OK, await EnviarAsync(admin, HttpMethod.Post, "SalvarFoto", foto));
        var perfil = await consulta.GetFromJsonAsync<JsonElement>(url + $"Foto?vendedorId={id}");
        var imagemSalva = Assert.IsType<string>(perfil.GetProperty("imagem").GetString());
        const string prefixo = "data:image/png;base64,";
        Assert.StartsWith(prefixo, imagemSalva);
        using var decodificada = SKBitmap.Decode(Convert.FromBase64String(imagemSalva[prefixo.Length..]));
        Assert.Equal(SKColors.Blue, decodificada.GetPixel(0, 0));
        var fotoId = perfil.GetProperty("fotoId").GetInt64();
        Assert.Equal(HttpStatusCode.Conflict, await EnviarAsync(admin, HttpMethod.Delete, $"Excluir?id={id}"));
        Assert.Equal(HttpStatusCode.OK, await EnviarAsync(admin, HttpMethod.Delete, $"ExcluirFoto?fotoId={fotoId}"));
        Assert.Equal(HttpStatusCode.OK, await EnviarAsync(admin, HttpMethod.Delete, $"Excluir?id={id}"));
    }

    [Fact]
    public async Task AvisosAcompanhamAdministradorEPerfil()
    {
        await using var ambiente = new AmbienteIntegracao(projetos);
        await ambiente.IniciarAsync(configurarAdministrador: false);
        using var visitante = AmbienteIntegracao.CriarCliente();
        using var consulta = AmbienteIntegracao.CriarCliente();
        using var administrador = AmbienteIntegracao.CriarCliente();

        var login = await ObterAsync(visitante, ambiente.WebAppUrl + "/Account/Login");
        Assert.DoesNotContain("data-pagina=\"aviso\"", login.Corpo);
        var home = await ObterAsync(visitante, ambiente.WebAppUrl + "/");
        Assert.False(DadosDaPagina(home.Corpo, "inicio").GetProperty("existeAdmin").GetBoolean());

        home = await LoginAsync(consulta, ambiente.WebAppUrl, "consulta@example.invalid");
        Assert.Equal(HttpStatusCode.OK, home.Status);
        Assert.Equal(ambiente.WebAppUrl + "/", home.Url);
        Assert.False(DadosDaPagina(home.Corpo, "inicio").GetProperty("existeAdmin").GetBoolean());
        Assert.True(DadosDaPagina(home.Corpo, "inicio").GetProperty("aviso").GetBoolean());
        Assert.DoesNotContain("consulta os dados diretamente no banco", home.Corpo);
        Assert.DoesNotContain("consulta os dados pela API", home.Corpo);
        var rotasPrincipais = new[]
        {
            "/Projecao", "/Vendas",
            "/Vendedores", "/Metas"
        };
        Assert.False(DadosDaPagina(home.Corpo, "menu").GetProperty("admin").GetBoolean());
        var verificacao = await ObterAsync(consulta, ambiente.WebAppUrl + "/Account/VerifyEmail");
        Assert.Equal(HttpStatusCode.OK, verificacao.Status);
        Assert.DoesNotContain("data-pagina=\"aviso\"", verificacao.Corpo);
        Assert.False(DadosDaPagina(verificacao.Corpo, "menu").GetProperty("admin").GetBoolean());
        foreach (var caminho in new[] { "/VendedorApp", "/VendaApi", "/VendedorApi", "/ProjecaoApi?ano=3000" }.Concat(rotasPrincipais))
        {
            var pagina = await ObterAsync(consulta, ambiente.WebAppUrl + caminho);
            Assert.True(pagina.Status == HttpStatusCode.OK, caminho);
            Assert.Single(Regex.Matches(pagina.Corpo, "data-pagina=\"aviso\"").Cast<Match>());
        }

        var configuracao = await ambiente.ConfigurarAdministradorAsync("admin@example.invalid");
        Assert.True(configuracao.Codigo == 0, configuracao.Saida);
        Assert.DoesNotContain("data-pagina=\"aviso\"", (await ObterAsync(visitante, ambiente.WebAppUrl + "/Account/Login")).Corpo);
        home = await ObterAsync(consulta, ambiente.WebAppUrl + "/");
        Assert.True(DadosDaPagina(home.Corpo, "inicio").GetProperty("existeAdmin").GetBoolean());
        Assert.True(DadosDaPagina(home.Corpo, "inicio").GetProperty("aviso").GetBoolean());
        home = await LoginAsync(administrador, ambiente.WebAppUrl, "admin@example.invalid");
        Assert.Equal(ambiente.WebAppUrl + "/", home.Url);
        Assert.True(DadosDaPagina(home.Corpo, "inicio").GetProperty("existeAdmin").GetBoolean());
        Assert.False(DadosDaPagina(home.Corpo, "inicio").GetProperty("aviso").GetBoolean());
        Assert.True(DadosDaPagina(home.Corpo, "menu").GetProperty("admin").GetBoolean());
        foreach (var caminho in new[] { "/VendedorApp", "/VendaApi", "/VendedorApi", "/ProjecaoApi" }.Concat(rotasPrincipais))
        {
            var pagina = await ObterAsync(administrador, ambiente.WebAppUrl + caminho);
            Assert.True(pagina.Status == HttpStatusCode.OK, caminho);
            Assert.DoesNotContain("data-pagina=\"aviso\"", pagina.Corpo);
        }
    }

    [Fact]
    public async Task CadastroIniciaComPerfilConsulta()
    {
        await using var ambiente = new AmbienteIntegracao(projetos);
        await ambiente.IniciarAsync();
        using var cliente = AmbienteIntegracao.CriarCliente();
        var pagina = await ObterAsync(cliente, ambiente.WebAppUrl + "/Account/Register");
        var resultado = await EnviarFormularioAsync(cliente, ambiente.WebAppUrl + "/Account/Register", new()
        {
            ["Name"] = "Conta sintética",
            ["Email"] = "nova@example.invalid",
            ["Password"] = AmbienteIntegracao.Senha,
            ["ConfirmPassword"] = AmbienteIntegracao.Senha,
            ["__RequestVerificationToken"] = Antiforgery(pagina.Corpo)
        });
        Assert.Contains("/Account/RegisterConfirmation", resultado.Url);
        using var db = AmbienteIntegracao.Abrir(ambiente.UsuariosDb);
        using var comando = db.CreateCommand();
        comando.CommandText = "SELECT r.Name FROM AspNetUsers u JOIN AspNetUserRoles ur ON u.Id=ur.UserId " +
            "JOIN AspNetRoles r ON r.Id=ur.RoleId WHERE u.NormalizedEmail=$email";
        comando.Parameters.AddWithValue("$email", "NOVA@EXAMPLE.INVALID");
        using var leitor = comando.ExecuteReader();
        Assert.True(leitor.Read());
        Assert.Equal("Consulta", leitor.GetString(0));
        Assert.False(leitor.Read());
    }

    [Fact]
    public async Task PerfisERevogacaoImediata()
    {
        await using var ambiente = new AmbienteIntegracao(projetos);
        await ambiente.IniciarAsync();
        using var api = AmbienteIntegracao.CriarCliente();
        var adminToken = await TokenAsync(api, ambiente.WebApiUrl, "admin@example.invalid");
        var consultaToken = await TokenAsync(api, ambiente.WebApiUrl, "consulta@example.invalid");
        foreach (var token in new[] { adminToken, consultaToken })
            Assert.Equal(HttpStatusCode.OK, await ApiAsync(api, HttpMethod.Get, ambiente.WebApiUrl + "/api/v1/venda", token));

        var alteracoes = new (HttpMethod Metodo, string Caminho)[]
        {
            (HttpMethod.Post, "/api/v1/venda"), (HttpMethod.Put, "/api/v1/venda"), (HttpMethod.Delete, "/api/v1/venda/1"),
            (HttpMethod.Post, "/api/v1/vendedor"), (HttpMethod.Put, "/api/v1/vendedor"),
            (HttpMethod.Delete, "/api/v1/vendedor/1"), (HttpMethod.Patch, "/api/v1/vendedor/1/status"),
            (HttpMethod.Delete, "/api/v2/vendedor/1"),
            (HttpMethod.Post, "/api/v1/projecao"), (HttpMethod.Put, "/api/v1/projecao"),
            (HttpMethod.Put, "/api/v1/projecao/ano/3000"), (HttpMethod.Delete, "/api/v1/projecao/1"),
            (HttpMethod.Post, "/api/v3/foto/Upload"), (HttpMethod.Put, "/api/v3/foto/1"), (HttpMethod.Delete, "/api/v3/foto/1")
        };
        foreach (var (metodo, caminho) in alteracoes)
        {
            var status = await ApiAsync(api, metodo, ambiente.WebApiUrl + caminho, consultaToken, new { });
            Assert.True(status == HttpStatusCode.Forbidden, $"{metodo} {caminho}: {status}");
        }
        var projecao = ambiente.WebApiUrl + "/api/v1/projecao";
        Assert.Equal(HttpStatusCode.Forbidden, await ApiAsync(api, HttpMethod.Post, projecao, consultaToken, new { ano = "3000", valor = 10 }));
        Assert.Equal(HttpStatusCode.OK, await ApiAsync(api, HttpMethod.Post, projecao, adminToken, new { ano = "3000", valor = 10 }));
        Assert.Equal(1, (await ambiente.ConfigurarAdministradorAsync("consulta@example.invalid")).Codigo);

        using var admin = AmbienteIntegracao.CriarCliente();
        using var consulta = AmbienteIntegracao.CriarCliente();
        Assert.Equal(ambiente.WebAppUrl + "/", (await LoginAsync(admin, ambiente.WebAppUrl, "admin@example.invalid")).Url);
        Assert.Equal(ambiente.WebAppUrl + "/", (await LoginAsync(consulta, ambiente.WebAppUrl, "consulta@example.invalid")).Url);
        Assert.Equal(HttpStatusCode.Forbidden, (await ObterAsync(consulta, ambiente.WebAppUrl + "/Usuarios")).Status);
        using (var requisicao = new HttpRequestMessage(HttpMethod.Post, ambiente.WebAppUrl + "/VendaApi/CreateSale"))
        {
            requisicao.Headers.Add("X-Requested-With", "XMLHttpRequest");
            requisicao.Content = new ByteArrayContent([]);
            using var resposta = await consulta.SendAsync(requisicao);
            Assert.Equal(HttpStatusCode.Forbidden, resposta.StatusCode);
        }

        string adminId;
        string consultaId;
        using (var db = AmbienteIntegracao.Abrir(ambiente.UsuariosDb))
        {
            adminId = (string)AmbienteIntegracao.Escalar(db, "SELECT Id FROM AspNetUsers WHERE NormalizedEmail=$email",
                ("$email", "ADMIN@EXAMPLE.INVALID"))!;
            consultaId = (string)AmbienteIntegracao.Escalar(db, "SELECT Id FROM AspNetUsers WHERE NormalizedEmail=$email",
                ("$email", "CONSULTA@EXAMPLE.INVALID"))!;
        }
        Assert.Contains("já possui esse perfil", WebUtility.HtmlDecode((await AlterarPerfilAsync(admin, ambiente.WebAppUrl, adminId, "Administrador")).Corpo));
        Assert.Contains("último administrador", WebUtility.HtmlDecode((await AlterarPerfilAsync(admin, ambiente.WebAppUrl, adminId, "Consulta")).Corpo));
        await AlterarPerfilAsync(admin, ambiente.WebAppUrl, consultaId, "Administrador");
        Assert.Contains("/Account/Login", (await ObterAsync(consulta, ambiente.WebAppUrl + "/VendaApi")).Url);
        var atualizar = projecao + "/ano/3000";
        Assert.Equal(HttpStatusCode.NoContent, await ApiAsync(api, HttpMethod.Put, atualizar, consultaToken, new { valor = 20 }));
        await AlterarPerfilAsync(admin, ambiente.WebAppUrl, consultaId, "Consulta");
        Assert.Equal(HttpStatusCode.Forbidden, await ApiAsync(api, HttpMethod.Put, atualizar, consultaToken, new { valor = 20 }));
        await ambiente.PararWebAppAsync();
        Assert.Equal(HttpStatusCode.ServiceUnavailable, await ApiAsync(api, HttpMethod.Put, atualizar, adminToken, new { valor = 20 }));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MigracaoPreservaDuplicatas(bool comHistorico)
    {
        await using var ambiente = new AmbienteIntegracao(projetos);
        await ambiente.IniciarAsync();
        var legado = Path.Combine(ambiente.Diretorio, $"legado-{comHistorico}.db");
        using (var origem = AmbienteIntegracao.Abrir(ambiente.NegocioDb))
        using (var destino = AmbienteIntegracao.Abrir(legado))
        {
            foreach (var nome in new[] { "Fotos", "Projecoes", "Vendas", "Vendedores" })
            {
                var ddl = (string)AmbienteIntegracao.Escalar(origem,
                    "SELECT sql FROM sqlite_master WHERE type='table' AND name=$nome", ("$nome", nome))!;
                AmbienteIntegracao.Executar(destino, ddl);
            }
            AmbienteIntegracao.Executar(destino, "INSERT INTO Projecoes (Ano, Valor) VALUES ('2026',10), ('2026',20)");
            if (comHistorico)
            {
                AmbienteIntegracao.Executar(destino, "CREATE TABLE \"__EFMigrationsHistory\" (\"MigrationId\" TEXT PRIMARY KEY, \"ProductVersion\" TEXT NOT NULL)");
                AmbienteIntegracao.Executar(destino, "INSERT INTO \"__EFMigrationsHistory\" VALUES ('20261127233930_InitialSqlite', '9.0.0')");
            }
        }
        var resultado = await ambiente.IniciarApiLegadaAsync(legado);
        Assert.NotEqual(0, resultado.Codigo);
        Assert.Contains("duplicadas", resultado.Saida);
        using var db = AmbienteIntegracao.Abrir(legado);
        Assert.Equal(2L, AmbienteIntegracao.Escalar(db, "SELECT COUNT(*) FROM Projecoes"));
        var historico = AmbienteIntegracao.Escalar(db, "SELECT 1 FROM sqlite_master WHERE name='__EFMigrationsHistory'");
        Assert.Equal(comHistorico, historico != null);
        if (comHistorico)
            Assert.Equal(1L, AmbienteIntegracao.Escalar(db, "SELECT COUNT(*) FROM \"__EFMigrationsHistory\""));
    }

    [Fact]
    public async Task LoginDeveAplicarLimiteERetornar429()
    {
        await using var ambiente = new AmbienteIntegracao(projetos);
        await ambiente.IniciarAsync();
        using var cliente = AmbienteIntegracao.CriarCliente();

        HttpStatusCode ultimoStatus = HttpStatusCode.OK;
        for (var tentativa = 1; tentativa <= 6; tentativa++)
        {
            using var resposta = await cliente.PostAsJsonAsync(
                ambiente.WebApiUrl + "/api/v1/auth/login",
                new { email = "inexistente@example.invalid", password = "senha-invalida" });
            ultimoStatus = resposta.StatusCode;
            if (tentativa == 6)
            {
                Assert.Equal(HttpStatusCode.TooManyRequests, ultimoStatus);
                var corpo = await resposta.Content.ReadAsStringAsync();
                Assert.Contains("Muitas tentativas", corpo);
                Assert.Contains("Aguarde", corpo);
            }
        }
    }

    [Fact]
    public async Task RotasInternasExigemChaveEBloqueioRevogaOperacoesAdministrativas()
    {
        await using var ambiente = new AmbienteIntegracao(projetos);
        await ambiente.IniciarAsync();
        using var cliente = AmbienteIntegracao.CriarCliente();
        var token = await TokenAsync(cliente, ambiente.WebApiUrl, "admin@example.invalid");
        var login = new { email = "admin@example.invalid", password = AmbienteIntegracao.Senha };

        using var semChave = await cliente.PostAsJsonAsync(ambiente.WebAppUrl + "/api/auth/token", login);
        Assert.Equal(HttpStatusCode.Forbidden, semChave.StatusCode);
        using var chaveInvalida = new HttpRequestMessage(HttpMethod.Post, ambiente.WebAppUrl + "/api/auth/token")
        {
            Content = JsonContent.Create(login)
        };
        chaveInvalida.Headers.Add("X-Internal-Api-Key", Convert.ToBase64String(new byte[32]));
        using var respostaInvalida = await cliente.SendAsync(chaveInvalida);
        Assert.Equal(HttpStatusCode.Forbidden, respostaInvalida.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, await ApiAsync(cliente, HttpMethod.Post,
            ambiente.WebAppUrl + "/api/auth/autorizar-administrador", token));

        var projecao = ambiente.WebApiUrl + "/api/v1/projecao";
        Assert.Equal(HttpStatusCode.OK, await ApiAsync(cliente, HttpMethod.Post, projecao, token,
            new { ano = "3000", valor = 10 }));
        using (var db = AmbienteIntegracao.Abrir(ambiente.UsuariosDb))
            AmbienteIntegracao.Executar(db, "UPDATE AspNetUsers SET LockoutEnd=$fim WHERE NormalizedEmail=$email",
                ("$fim", DateTimeOffset.UtcNow.AddMinutes(15).ToString("O")),
                ("$email", "ADMIN@EXAMPLE.INVALID"));

        Assert.Equal(HttpStatusCode.Unauthorized, await ApiAsync(cliente, HttpMethod.Put,
            projecao + "/ano/3000", token, new { valor = 20 }));
        Assert.Equal(HttpStatusCode.OK, await ApiAsync(cliente, HttpMethod.Get, projecao, token));
    }

    [Fact]
    public async Task LogoutExigePostETokenAntifalsificacao()
    {
        await using var ambiente = new AmbienteIntegracao(projetos);
        await ambiente.IniciarAsync();
        using var cliente = AmbienteIntegracao.CriarCliente();
        var home = await LoginAsync(cliente, ambiente.WebAppUrl, "consulta@example.invalid");

        using var get = await cliente.GetAsync(ambiente.WebAppUrl + "/Account/Logout");
        Assert.True(get.StatusCode is HttpStatusCode.MethodNotAllowed or HttpStatusCode.NotFound);
        Assert.Equal(HttpStatusCode.OK, (await ObterAsync(cliente, ambiente.WebAppUrl + "/VendaApi")).Status);
        using var semToken = await cliente.PostAsync(ambiente.WebAppUrl + "/Account/Logout",
            new FormUrlEncodedContent([]));
        Assert.Equal(HttpStatusCode.BadRequest, semToken.StatusCode);

        var resultado = await EnviarFormularioAsync(cliente, ambiente.WebAppUrl + "/Account/Logout", new()
        {
            ["__RequestVerificationToken"] = Antiforgery(home.Corpo)
        });
        Assert.Equal(HttpStatusCode.OK, resultado.Status);
        Assert.Contains("/Account/Login", (await ObterAsync(cliente, ambiente.WebAppUrl + "/VendaApi")).Url);
    }

    [Fact]
    public async Task ChavesInternasDiferentesSinalizamServicoIndisponivel()
    {
        await using var ambiente = new AmbienteIntegracao(projetos);
        await ambiente.IniciarAsync(apiComChaveDiferente: true);
        using var cliente = AmbienteIntegracao.CriarCliente();
        using var resposta = await cliente.PostAsJsonAsync(ambiente.WebApiUrl + "/api/v1/auth/login",
            new { email = "admin@example.invalid", password = AmbienteIntegracao.Senha });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, resposta.StatusCode);

        using var requisicao = new HttpRequestMessage(HttpMethod.Post, ambiente.WebAppUrl + "/api/auth/token")
        {
            Content = JsonContent.Create(new { email = "admin@example.invalid", password = AmbienteIntegracao.Senha })
        };
        requisicao.Headers.Add("X-Internal-Api-Key",
            Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("synthetic-internal-key-32-bytes!")));
        using var tokenResposta = await cliente.SendAsync(requisicao);
        Assert.Equal(HttpStatusCode.OK, tokenResposta.StatusCode);
        using var json = JsonDocument.Parse(await tokenResposta.Content.ReadAsStringAsync());
        var token = json.RootElement.GetProperty("access_token").GetString()!;
        Assert.Equal(HttpStatusCode.ServiceUnavailable, await ApiAsync(cliente, HttpMethod.Post,
            ambiente.WebApiUrl + "/api/v1/projecao", token, new { ano = "3000", valor = 10 }));
    }

    [Fact]
    public async Task ServicosNaoIniciamComChaveInternaInvalida()
    {
        await using var ambiente = new AmbienteIntegracao(projetos);
        var webApp = await ambiente.ConfigurarAdministradorAsync("", "chave-invalida");
        Assert.NotEqual(0, webApp.Codigo);
        Assert.Contains("InternalApi:Key", webApp.Saida);
        var webApi = await ambiente.IniciarApiLegadaAsync(ambiente.NegocioDb, "chave-invalida");
        Assert.NotEqual(0, webApi.Codigo);
        Assert.Contains("InternalApi:Key", webApi.Saida);
    }

    [Theory]
    [InlineData("Production", false)]
    [InlineData("Development", true)]
    public async Task ServicosExigemAsConexoesPostgreSqlConfiguradas(string ambienteExecucao, bool exigirPostgres)
    {
        await using var ambiente = new AmbienteIntegracao(projetos);
        var resultados = await Task.WhenAll(
            ambiente.TentarIniciarSemPostgreSqlAsync("WebApp", ambienteExecucao, exigirPostgres),
            ambiente.TentarIniciarSemPostgreSqlAsync("WebApp", ambienteExecucao, exigirPostgres, informarBancoDeContas: true),
            ambiente.TentarIniciarSemPostgreSqlAsync("WebApi", ambienteExecucao, exigirPostgres));

        Assert.All(resultados, resultado => Assert.NotEqual(0, resultado.Codigo));
        Assert.Contains("ConnectionStrings__PostgresUsersDatabase", resultados[0].Saida);
        Assert.Contains("ConnectionStrings__PostgresBusinessDatabase", resultados[1].Saida);
        Assert.Contains("ConnectionStrings__PostgresBusinessDatabase", resultados[2].Saida);
        Assert.False(File.Exists(ambiente.UsuariosDb));
        Assert.False(File.Exists(ambiente.NegocioDb));
    }

    [Theory]
    [InlineData("127.0.0.1", HttpStatusCode.OK)]
    [InlineData("127.0.0.2", HttpStatusCode.TemporaryRedirect)]
    public async Task WebAppAceitaProtocoloEncaminhadoApenasDeProxyConfiavel(string proxy, HttpStatusCode esperado)
    {
        await using var ambiente = new AmbienteIntegracao(projetos);
        await ambiente.IniciarWebAppComProxyAsync(proxy);
        using var cliente = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
        using var requisicao = new HttpRequestMessage(HttpMethod.Get, ambiente.WebAppUrl + "/Account/Login");
        requisicao.Headers.Add("X-Forwarded-Proto", "https");
        using var resposta = await cliente.SendAsync(requisicao);
        Assert.Equal(esperado, resposta.StatusCode);
    }

    [Fact]
    public async Task CorsDeveAceitarSomenteAOrigemConfigurada()
    {
        await using var ambiente = new AmbienteIntegracao(projetos);
        await ambiente.IniciarAsync();
        using var cliente = AmbienteIntegracao.CriarCliente();

        using var permitida = new HttpRequestMessage(HttpMethod.Options, ambiente.WebApiUrl + "/api/v1/venda");
        permitida.Headers.TryAddWithoutValidation("Origin", "http://localhost:5085");
        permitida.Headers.TryAddWithoutValidation("Access-Control-Request-Method", "GET");
        using var respostaPermitida = await cliente.SendAsync(permitida);
        Assert.Equal(HttpStatusCode.NoContent, respostaPermitida.StatusCode);
        Assert.Contains("http://localhost:5085",
            respostaPermitida.Headers.TryGetValues("Access-Control-Allow-Origin", out var origens)
                ? origens
                : []);

        using var naoPermitida = new HttpRequestMessage(HttpMethod.Options, ambiente.WebApiUrl + "/api/v1/venda");
        naoPermitida.Headers.TryAddWithoutValidation("Origin", "https://origem-invalida.example");
        naoPermitida.Headers.TryAddWithoutValidation("Access-Control-Request-Method", "GET");
        using var respostaNaoPermitida = await cliente.SendAsync(naoPermitida);
        Assert.False(respostaNaoPermitida.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Fact]
    public async Task RespostasDevemInformarCorrelationIdEPaginacao()
    {
        await using var ambiente = new AmbienteIntegracao(projetos);
        await ambiente.IniciarAsync();
        using var cliente = AmbienteIntegracao.CriarCliente();
        var token = await TokenAsync(cliente, ambiente.WebApiUrl, "admin@example.invalid");

        using var vendaRequisicao = new HttpRequestMessage(
            HttpMethod.Get,
            ambiente.WebApiUrl + "/api/v1/venda?pagina=1&tamanhoPagina=1");
        vendaRequisicao.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        vendaRequisicao.Headers.TryAddWithoutValidation("X-Correlation-ID", "teste-correlation-123");
        using var vendaResposta = await cliente.SendAsync(vendaRequisicao);
        Assert.Equal(HttpStatusCode.OK, vendaResposta.StatusCode);
        Assert.True(vendaResposta.Headers.TryGetValues("X-Correlation-ID", out var correlationIds));
        Assert.Contains("teste-correlation-123", correlationIds);
        var vendas = JsonDocument.Parse(await vendaResposta.Content.ReadAsStringAsync());
        Assert.True(vendas.RootElement.GetArrayLength() <= 1);
    }

    [Theory]
    [InlineData("venda")]
    [InlineData("vendedor")]
    [InlineData("projecao")]
    [InlineData("foto")]
    public async Task PaginacaoOrdenaPorIdERejeitaDeslocamentoExcessivo(string recurso)
    {
        await using var ambiente = new AmbienteIntegracao(projetos);
        await ambiente.IniciarAsync();
        using var cliente = AmbienteIntegracao.CriarCliente();
        var token = await TokenAsync(cliente, ambiente.WebApiUrl, "admin@example.invalid");
        var versao = recurso == "foto" ? "v3" : "v1";
        var caminho = ambiente.WebApiUrl + $"/api/{versao}/{recurso}";
        var ids = new List<long>();
        for (var pagina = 1; pagina <= 2; pagina++)
        {
            using var requisicao = new HttpRequestMessage(HttpMethod.Get,
                caminho + $"?pagina={pagina}&tamanhoPagina=1");
            requisicao.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var resposta = await cliente.SendAsync(requisicao);
            Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
            using var json = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync());
            ids.Add(json.RootElement.EnumerateArray().Single().GetProperty("id").GetInt64());
        }
        Assert.True(ids[0] < ids[1]);
        Assert.Equal(HttpStatusCode.BadRequest, await ApiAsync(cliente, HttpMethod.Get,
            caminho + "?pagina=2147483647&tamanhoPagina=200", token));
    }

    [Fact]
    public async Task PainelReactReaproveitaOsDadosDoPainelComSessaoAutenticada()
    {
        await using var ambiente = new AmbienteIntegracao(projetos);
        await ambiente.IniciarAsync();

        using var visitante = AmbienteIntegracao.CriarCliente();
        var semSessao = await ObterAsync(visitante, ambiente.WebAppUrl + "/VendedorApp/DadosPainelReact?ano=2026");
        Assert.Contains("/Account/Login", semSessao.Url);

        using var cliente = AmbienteIntegracao.CriarCliente();
        const string destino = "/Projecao?ano=2026";
        var login = await ObterAsync(cliente, ambiente.WebAppUrl + "/VendedorApp/React?ano=2026");
        Assert.Contains("/Account/Login", login.Url);
        Assert.Equal(destino, DadosDaPagina(login.Corpo, "Login").GetProperty("valores").GetProperty("ReturnUrl").GetString());

        var pagina = await EnviarFormularioAsync(cliente, ambiente.WebAppUrl + "/Account/Login", new()
        {
            ["Email"] = "admin@example.invalid",
            ["Password"] = AmbienteIntegracao.Senha,
            ["ReturnUrl"] = destino,
            ["__RequestVerificationToken"] = Antiforgery(login.Corpo)
        });
        Assert.Equal(HttpStatusCode.OK, pagina.Status);
        Assert.EndsWith(destino, pagina.Url);
        Assert.Contains("Projeção de vendas", WebUtility.HtmlDecode(pagina.Corpo));

        using var response = await cliente.GetAsync(ambiente.WebAppUrl + "/VendedorApp/DadosPainelReact?ano=2026");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        using var dados = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(2026, dados.RootElement.GetProperty("anoSelecionado").GetInt32());
        Assert.Equal(4_300_000L, dados.RootElement.GetProperty("projecao").GetInt64());
        Assert.Equal(6, dados.RootElement.GetProperty("vendedores").GetArrayLength());

        var detalhe = await ObterAsync(cliente, ambiente.WebAppUrl + "/VendedorApp/DetalhesReact?id=1&ano=2026");
        Assert.Equal(HttpStatusCode.OK, detalhe.Status);
        using var detalheJson = JsonDocument.Parse(detalhe.Corpo);
        Assert.Equal("Ana Costa", detalheJson.RootElement.GetProperty("nomeCompleto").GetString());
        Assert.Equal(5, detalheJson.RootElement.GetProperty("vendas").GetArrayLength());
        Assert.StartsWith("2026-", detalheJson.RootElement.GetProperty("vendas")[0].GetProperty("data").GetString());

        var formulario = await ObterAsync(cliente, ambiente.WebAppUrl + "/Account/Login");
        var campos = new Dictionary<string, string>
        {
            ["id"] = "1", ["ano"] = "2026", ["incluirInativos"] = "true",
            ["__RequestVerificationToken"] = Antiforgery(formulario.Corpo)
        };
        var inativacao = await EnviarFormularioAsync(cliente, ambiente.WebAppUrl + "/VendedorApp/Delete", campos);
        Assert.Equal(HttpStatusCode.OK, inativacao.Status);
        using var inativacaoJson = JsonDocument.Parse(inativacao.Corpo);
        Assert.True(inativacaoJson.RootElement.GetProperty("vendedores").EnumerateArray()
            .Single(vendedor => vendedor.GetProperty("id").GetInt64() == 1).GetProperty("inativo").GetBoolean());

        var reativacao = await EnviarFormularioAsync(cliente, ambiente.WebAppUrl + "/VendedorApp/Reactivate", campos);
        Assert.Equal(HttpStatusCode.OK, reativacao.Status);
        using var reativacaoJson = JsonDocument.Parse(reativacao.Corpo);
        Assert.False(reativacaoJson.RootElement.GetProperty("vendedores").EnumerateArray()
            .Single(vendedor => vendedor.GetProperty("id").GetInt64() == 1).GetProperty("inativo").GetBoolean());

        var invalido = await ObterAsync(cliente, ambiente.WebAppUrl + "/VendedorApp/DadosPainelReact?ano=abc");
        Assert.Equal(HttpStatusCode.BadRequest, invalido.Status);
    }

    [Fact]
    public async Task PilotoAngularDeVendasUsaSessaoEPermissoesDoWebApp()
    {
        await using var ambiente = new AmbienteIntegracao(projetos);
        await ambiente.IniciarAsync();
        var url = ambiente.WebAppUrl;
        using var visitante = AmbienteIntegracao.CriarCliente();
        Assert.Contains("/Account/Login", (await ObterAsync(visitante, url + "/Angular/Vendas")).Url);

        using var administrador = AmbienteIntegracao.CriarCliente();
        using var consulta = AmbienteIntegracao.CriarCliente();
        await LoginAsync(administrador, url, "admin@example.invalid");
        await LoginAsync(consulta, url, "consulta@example.invalid");
        var telaAdmin = await ObterAsync(administrador, url + "/Angular/Vendas");
        var telaConsulta = await ObterAsync(consulta, url + "/Angular/Vendas");
        Assert.Equal(HttpStatusCode.OK, telaAdmin.Status);
        Assert.Equal(HttpStatusCode.OK, telaConsulta.Status);
        Assert.Contains("<title>Vendas - ", telaAdmin.Corpo);
        Assert.DoesNotContain("Vendas em Angular", telaAdmin.Corpo);
        Assert.DoesNotContain("data-url-react", telaAdmin.Corpo);

        var bundle = Path.Combine(projetos.Raiz, "WebApp", "wwwroot", "angular-vendas", "main.js");
        if (File.Exists(bundle))
        {
            Assert.Contains("<app-vendas", telaAdmin.Corpo);
            Assert.Contains("/angular-vendas/main.js", telaAdmin.Corpo);
            Assert.Contains("data-url-dados=\"/VendaApi/DadosVendasReact\"", telaAdmin.Corpo);
            Assert.Contains("data-administrador=\"true\"", telaAdmin.Corpo);
            Assert.Contains("id=\"vendas-angular-token\"", telaAdmin.Corpo);
            Assert.Contains("data-administrador=\"false\"", telaConsulta.Corpo);
            Assert.DoesNotContain("id=\"vendas-angular-token\"", telaConsulta.Corpo);
        }
        else
        {
            Assert.Contains("Abrir versão clássica", WebUtility.HtmlDecode(telaAdmin.Corpo));
        }

        var lista = await ObterAsync(consulta, url + "/VendaApi/DadosVendasReact");
        Assert.Equal(HttpStatusCode.OK, lista.Status);
        Assert.Contains("\"grupoVendedor\":\"Interno\"", lista.Corpo);
        using var requisicao = new HttpRequestMessage(HttpMethod.Post, url + "/VendaApi/CriarReact");
        requisicao.Headers.Add("X-Requested-With", "XMLHttpRequest");
        requisicao.Content = JsonContent.Create(new { vendedorId = 1, descricao = "Venda", valor = 1.25m });
        using var proibida = await consulta.SendAsync(requisicao);
        Assert.Equal(HttpStatusCode.Forbidden, proibida.StatusCode);
    }

    [Fact]
    public async Task VendasReactMantemOsCentavosEAtualizaOPainelNoAnoCorreto()
    {
        await using var ambiente = new AmbienteIntegracao(projetos);
        await ambiente.IniciarAsync();
        using var administrador = AmbienteIntegracao.CriarCliente();
        await LoginAsync(administrador, ambiente.WebAppUrl, "admin@example.invalid");

        var url = ambiente.WebAppUrl;
        var tela = await ObterAsync(administrador, url + "/VendaApi/React");
        Assert.Equal(HttpStatusCode.OK, tela.Status);
        Assert.Contains("Vendas", tela.Corpo);
        var formulario = await ObterAsync(administrador, url + "/Account/Login");
        var token = Antiforgery(formulario.Corpo);

        async Task<decimal> TotalAsync(int ano)
        {
            using var resposta = await administrador.GetAsync(url + $"/VendedorApp/DadosPainelReact?ano={ano}");
            resposta.EnsureSuccessStatusCode();
            using var painel = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync());
            return painel.RootElement.GetProperty("totalVendasAtivas").GetDecimal();
        }

        async Task<JsonDocument> SalvarAsync(HttpMethod metodo, string caminho, object? venda = null)
        {
            using var requisicao = new HttpRequestMessage(metodo, url + caminho);
            requisicao.Headers.Add("RequestVerificationToken", token);
            if (venda is not null)
                requisicao.Content = JsonContent.Create(venda);

            using var resposta = await administrador.SendAsync(requisicao);
            var conteudo = await resposta.Content.ReadAsStringAsync();
            Assert.True(resposta.IsSuccessStatusCode, conteudo);
            return JsonDocument.Parse(conteudo);
        }

        var total2025 = await TotalAsync(2025);
        var total2026 = await TotalAsync(2026);

        using var criacao = await SalvarAsync(HttpMethod.Post, "/VendaApi/CriarReact", new
        {
            vendedorId = 1, descricao = "Venda de teste React", valor = 137.42m, dtInclusao = "2025-12-31T12:00:00"
        });
        var criada = criacao.RootElement.EnumerateArray()
            .Single(venda => venda.GetProperty("descricao").GetString() == "Venda de teste React");
        var id = criada.GetProperty("id").GetInt64();
        Assert.Equal(137.42m, criada.GetProperty("valor").GetDecimal());
        Assert.Equal("31/12/2025", criada.GetProperty("dtInclusaoStr").GetString());
        Assert.Equal(total2025 + 137.42m, await TotalAsync(2025));

        using var edicao = await SalvarAsync(HttpMethod.Put, "/VendaApi/EditarReact", new
        {
            id, vendedorId = 1, descricao = "Venda de teste React editada", valor = 201.77m, dtInclusao = "2026-01-01T12:00:00"
        });
        var editada = edicao.RootElement.EnumerateArray().Single(venda => venda.GetProperty("id").GetInt64() == id);
        Assert.Equal(201.77m, editada.GetProperty("valor").GetDecimal());
        Assert.Equal("01/01/2026", editada.GetProperty("dtInclusaoStr").GetString());
        Assert.Equal(total2025, await TotalAsync(2025));
        Assert.Equal(total2026 + 201.77m, await TotalAsync(2026));

        using var exclusao = await SalvarAsync(HttpMethod.Delete, $"/VendaApi/DeleteSale?id={id}");
        Assert.DoesNotContain(exclusao.RootElement.EnumerateArray(), venda => venda.GetProperty("id").GetInt64() == id);
        Assert.Equal(total2026, await TotalAsync(2026));

        using var consulta = AmbienteIntegracao.CriarCliente();
        await LoginAsync(consulta, url, "consulta@example.invalid");
        var lista = await ObterAsync(consulta, url + "/VendaApi/DadosVendasReact");
        Assert.Equal(HttpStatusCode.OK, lista.Status);
        using var proibida = new HttpRequestMessage(HttpMethod.Post, url + "/VendaApi/CriarReact");
        proibida.Headers.Add("X-Requested-With", "XMLHttpRequest");
        proibida.Content = JsonContent.Create(new
        {
            vendedorId = 1, descricao = "Não autorizada", valor = 1m, dtInclusao = "2026-01-01T12:00:00"
        });
        using var negada = await consulta.SendAsync(proibida);
        Assert.Equal(HttpStatusCode.Forbidden, negada.StatusCode);
    }

    [Fact]
    public async Task PainelRenderizaMetaRedistribuidaERejeitaAnoInvalido()
    {
        await using var ambiente = new AmbienteIntegracao(projetos);
        await ambiente.IniciarAsync();
        using var cliente = AmbienteIntegracao.CriarCliente();
        await LoginAsync(cliente, ambiente.WebAppUrl, "admin@example.invalid");
        using (var db = AmbienteIntegracao.Abrir(ambiente.NegocioDb))
        {
            AmbienteIntegracao.Executar(db, "UPDATE Vendedores SET Situacao='Inativo' WHERE Id=(SELECT MIN(Id) FROM Vendedores)");
            AmbienteIntegracao.Executar(db, "UPDATE Projecoes SET Valor=3000000000 WHERE Ano='2026'");
        }
        var painel = await ObterAsync(cliente, ambiente.WebAppUrl + "/VendedorApp?ano=2026");
        Assert.Equal(HttpStatusCode.OK, painel.Status);
        Assert.Contains("<app-painel", painel.Corpo);
        var dadosPainel = await ObterAsync(cliente, ambiente.WebAppUrl + "/VendedorApp/DadosPainelReact?ano=2026");
        using var dadosJson = JsonDocument.Parse(dadosPainel.Corpo);
        Assert.Equal(3_000_000_000L, dadosJson.RootElement.GetProperty("projecao").GetInt64());

        var pagina = await ObterAsync(cliente, ambiente.WebAppUrl + "/Account/Login");
        var atualizacao = await EnviarFormularioAsync(cliente, ambiente.WebAppUrl + "/VendedorApp/UpdateYear", new()
        {
            ["ano"] = "2026", ["__RequestVerificationToken"] = Antiforgery(pagina.Corpo)
        });
        using var json = JsonDocument.Parse(atualizacao.Corpo);
        var metaIndividual = json.RootElement.GetProperty("projecaoIndividualCurrency").GetString();
        Assert.Equal(metaIndividual, dadosJson.RootElement.GetProperty("projecaoIndividualCurrency").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await ObterAsync(cliente, ambiente.WebAppUrl + "/VendedorApp?ano=9999")).Status);
    }

    [Fact]
    public async Task DetalhesSeparamCadastroEVendasDoAnoSelecionado()
    {
        await using var ambiente = new AmbienteIntegracao(projetos);
        await ambiente.IniciarAsync();
        using var cliente = AmbienteIntegracao.CriarCliente();
        await LoginAsync(cliente, ambiente.WebAppUrl, "consulta@example.invalid");
        using (var db = AmbienteIntegracao.Abrir(ambiente.NegocioDb))
        {
            AmbienteIntegracao.Executar(db, "UPDATE Vendas SET DtExclusao='2025-12-31' WHERE Id=" +
                "(SELECT Id FROM Vendas WHERE VendedorId=1 AND substr(DtInclusao,1,4)='2025' ORDER BY DtInclusao LIMIT 1)");
        }

        async Task<JsonElement> Detalhes(int id, int ano)
        {
            var pagina = await ObterAsync(cliente, ambiente.WebAppUrl + $"/VendedorApp/Details?id={id}&ano={ano}");
            Assert.Equal(HttpStatusCode.OK, pagina.Status);
            Assert.Contains("<app-painel", pagina.Corpo);
            var resposta = await ObterAsync(cliente, ambiente.WebAppUrl + $"/VendedorApp/DetalhesReact?id={id}&ano={ano}");
            using var documento = JsonDocument.Parse(resposta.Corpo);
            return documento.RootElement.Clone();
        }

        var detalhe2025 = await Detalhes(1, 2025);
        Assert.Equal(574_000m, detalhe2025.GetProperty("valorTotal").GetDecimal());
        Assert.Equal(666_666m, detalhe2025.GetProperty("metaIndividual").GetDecimal());
        Assert.Equal(4, detalhe2025.GetProperty("vendas").GetArrayLength());
        Assert.All(detalhe2025.GetProperty("vendas").EnumerateArray(), venda =>
            Assert.StartsWith("2025-", venda.GetProperty("data").GetString()));
        Assert.False(detalhe2025.TryGetProperty("documentoNumero", out _));

        var detalhe2026 = await Detalhes(1, 2026);
        Assert.Equal(740_000m, detalhe2026.GetProperty("valorTotal").GetDecimal());
        Assert.Equal(23_334m, detalhe2026.GetProperty("valorTotal").GetDecimal() - detalhe2026.GetProperty("metaIndividual").GetDecimal());
        Assert.Equal(5, detalhe2026.GetProperty("vendas").GetArrayLength());
        Assert.All(detalhe2026.GetProperty("vendas").EnumerateArray(), venda =>
            Assert.StartsWith("2026-", venda.GetProperty("data").GetString()));

        var semMeta = await Detalhes(1, 2024);
        Assert.Equal(0, semMeta.GetProperty("projecaoAnual").GetInt64());
        Assert.Equal(0, semMeta.GetProperty("vendas").GetArrayLength());
        Assert.Equal(HttpStatusCode.BadRequest, (await ObterAsync(cliente, ambiente.WebAppUrl + "/VendedorApp/Details?id=1&ano=9999")).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await ObterAsync(cliente, ambiente.WebAppUrl + "/VendedorApp/Details?id=999999&ano=2025")).Status);

        using (var db = AmbienteIntegracao.Abrir(ambiente.NegocioDb))
        {
            AmbienteIntegracao.Executar(db, "UPDATE Vendedores SET Situacao='Inativo', DtExclusao='2026-10-10 12:00:00' WHERE Id=6");
        }
        Assert.Equal(675_000m, (await Detalhes(1, 2025)).GetProperty("metaIndividual").GetDecimal());
        Assert.Equal(666_666m, (await Detalhes(6, 2025)).GetProperty("metaIndividual").GetDecimal());

        var cadastro = await ObterAsync(cliente, ambiente.WebAppUrl + "/VendedorApi/Details?id=1");
        Assert.Equal(HttpStatusCode.OK, cadastro.Status);
        Assert.Contains("<app-vendedores", cadastro.Corpo);
        Assert.DoesNotContain("<app-painel", cadastro.Corpo);
        Assert.Equal(HttpStatusCode.NotFound, (await ObterAsync(cliente, ambiente.WebAppUrl + "/VendedorApi/Details?id=999999")).Status);

        var token = await TokenAsync(cliente, ambiente.WebApiUrl, "consulta@example.invalid");
        using var requisicao = new HttpRequestMessage(HttpMethod.Get, ambiente.WebApiUrl + "/api/v1/vendedor/6");
        requisicao.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var resposta = await cliente.SendAsync(requisicao);
        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        using var vendedorJson = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync());
        Assert.Equal("2026-10-10", vendedorJson.RootElement.GetProperty("dtExclusao").GetString());
        Assert.Equal("Mariana Souza", vendedorJson.RootElement.GetProperty("nomeCompleto").GetString());

        var paginaApi = await ObterAsync(cliente, ambiente.WebAppUrl + "/VendedorApi");
        Assert.Contains("<app-vendedores data-classico=\"true\"", paginaApi.Corpo);
        Assert.Contains("data-url-detalhes=\"/VendedorApi/Details\"", paginaApi.Corpo);
        using var requisicaoCadastro = new HttpRequestMessage(HttpMethod.Get, ambiente.WebAppUrl + "/VendedorApi/Details?id=1");
        requisicaoCadastro.Headers.Accept.ParseAdd("application/json");
        using var respostaCadastro = await cliente.SendAsync(requisicaoCadastro);
        Assert.Equal(HttpStatusCode.OK, respostaCadastro.StatusCode);
        using var cadastroJson = JsonDocument.Parse(await respostaCadastro.Content.ReadAsStringAsync());
        var vendedorCadastro = cadastroJson.RootElement.GetProperty("vendedor");
        Assert.Equal(1, vendedorCadastro.GetProperty("id").GetInt64());
        Assert.Equal("Ana Costa", vendedorCadastro.GetProperty("nomeCompleto").GetString());
        Assert.Equal("11266798528", vendedorCadastro.GetProperty("documentoNumero").GetString());
    }

    [Fact]
    public async Task ListaDeFotosDeveNaoExporConteudoBinario()
    {
        await using var ambiente = new AmbienteIntegracao(projetos);
        await ambiente.IniciarAsync();
        using var cliente = AmbienteIntegracao.CriarCliente();
        var token = await TokenAsync(cliente, ambiente.WebApiUrl, "admin@example.invalid");

        using var requisicao = new HttpRequestMessage(
            HttpMethod.Get,
            ambiente.WebApiUrl + "/api/v3/foto?pagina=1&tamanhoPagina=1");
        requisicao.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var resposta = await cliente.SendAsync(requisicao);
        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        var corpo = await resposta.Content.ReadAsStringAsync();
        Assert.DoesNotContain("ConteudoArquivo", corpo, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("conteudoArquivo", corpo);
    }

    [Fact]
    public async Task SwaggerDeveEstarDisponivelNoAmbienteDeDevelopment()
    {
        await using var ambiente = new AmbienteIntegracao(projetos);
        await ambiente.IniciarAsync();
        using var cliente = AmbienteIntegracao.CriarCliente();

        using var resposta = await cliente.GetAsync(ambiente.WebApiUrl + "/swagger/v1/swagger.json");
        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
    }

    [Fact]
    public async Task HealthEMetricsDevemSerExpostos()
    {
        await using var ambiente = new AmbienteIntegracao(projetos);
        await ambiente.IniciarAsync();
        using var cliente = AmbienteIntegracao.CriarCliente();

        using var health = await cliente.GetAsync(ambiente.WebApiUrl + "/health/live");
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
        var healthBody = await health.Content.ReadAsStringAsync();
        Assert.Contains("\"status\":\"ok\"", healthBody);

        using var prontidao = await cliente.GetAsync(ambiente.WebApiUrl + "/health/ready");
        Assert.Equal(HttpStatusCode.OK, prontidao.StatusCode);
        Assert.Contains("\"status\":\"ready\"", await prontidao.Content.ReadAsStringAsync());

        var token = await TokenAsync(cliente, ambiente.WebApiUrl, "admin@example.invalid");
        using (var db = AmbienteIntegracao.Abrir(ambiente.NegocioDb))
            AmbienteIntegracao.Executar(db, """DROP TABLE "Projecoes";""");
        using var requisicao = new HttpRequestMessage(HttpMethod.Get, ambiente.WebApiUrl + "/api/v1/projecao");
        requisicao.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        requisicao.Headers.Add("X-Correlation-ID", "erro-sintetico");
        using var erro = await cliente.SendAsync(requisicao);
        Assert.Equal(HttpStatusCode.InternalServerError, erro.StatusCode);
        Assert.Equal("erro-sintetico", Assert.Single(erro.Headers.GetValues("X-Correlation-ID")));

        using var metrics = await cliente.GetAsync(ambiente.WebApiUrl + "/metrics");
        Assert.Equal(HttpStatusCode.OK, metrics.StatusCode);
        var metricsBody = await metrics.Content.ReadAsStringAsync();
        Assert.Contains("http_server", metricsBody);
        Assert.Matches(@"webapi_erros_total\{[^\n]*http_response_status_code=""500""[^\n]*\}\s+1", metricsBody);
    }

    private static async Task<string> TokenAsync(HttpClient cliente, string url, string email)
    {
        using var resposta = await cliente.PostAsJsonAsync(url + "/api/v1/auth/login", new { email, password = AmbienteIntegracao.Senha });
        var corpo = await resposta.Content.ReadAsStringAsync();
        Assert.True(resposta.StatusCode == HttpStatusCode.OK, corpo);
        using var json = JsonDocument.Parse(corpo);
        return json.RootElement.GetProperty("access_token").GetString()!;
    }

    private static async Task<HttpStatusCode> ApiAsync(HttpClient cliente, HttpMethod metodo, string url, string token, object? dados = null)
    {
        using var requisicao = new HttpRequestMessage(metodo, url);
        requisicao.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (dados != null)
            requisicao.Content = JsonContent.Create(dados);
        using var resposta = await cliente.SendAsync(requisicao);
        return resposta.StatusCode;
    }

    private static async Task<Resposta> LoginAsync(HttpClient cliente, string url, string email)
    {
        var pagina = await ObterAsync(cliente, url + "/Account/Login");
        return await EnviarFormularioAsync(cliente, url + "/Account/Login", new()
        {
            ["Email"] = email,
            ["Password"] = AmbienteIntegracao.Senha,
            ["__RequestVerificationToken"] = Antiforgery(pagina.Corpo)
        });
    }

    private static async Task<Resposta> AlterarPerfilAsync(HttpClient cliente, string url, string id, string perfil)
    {
        var pagina = await ObterAsync(cliente, url + "/Usuarios");
        return await EnviarFormularioAsync(cliente, url + "/Usuarios/AlterarPerfil", new()
        {
            ["id"] = id, ["perfil"] = perfil, ["__RequestVerificationToken"] = Antiforgery(pagina.Corpo)
        });
    }

    private static JsonElement DadosDaPagina(string html, string pagina)
    {
        var match = Regex.Match(html, $"data-pagina=\"{Regex.Escape(pagina)}\" data-config=\"([^\"]+)\"");
        Assert.True(match.Success, $"A configuração de {pagina} não foi enviada.");
        using var documento = JsonDocument.Parse(WebUtility.HtmlDecode(match.Groups[1].Value));
        return documento.RootElement.Clone();
    }

    private static string Antiforgery(string html)
    {
        var token = Regex.Match(html, "name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"");
        Assert.True(token.Success, "Token antifalsificação não encontrado.");
        return WebUtility.HtmlDecode(token.Groups[1].Value);
    }

    private static async Task<Resposta> ObterAsync(HttpClient cliente, string url)
    {
        using var resposta = await cliente.GetAsync(url);
        return new(resposta.StatusCode, await resposta.Content.ReadAsStringAsync(), resposta.RequestMessage!.RequestUri!.ToString());
    }

    private static async Task<Resposta> EnviarFormularioAsync(HttpClient cliente, string url, Dictionary<string, string> campos)
    {
        using var conteudo = new FormUrlEncodedContent(campos);
        using var resposta = await cliente.PostAsync(url, conteudo);
        return new(resposta.StatusCode, await resposta.Content.ReadAsStringAsync(), resposta.RequestMessage!.RequestUri!.ToString());
    }

    private record Resposta(HttpStatusCode Status, string Corpo, string Url);
}
