using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;

namespace Vendas.IntegrationTests;

public sealed class ProjetosFixture : IAsyncLifetime
{
    public string Raiz { get; } = EncontrarRaiz();
    public string Diretorio { get; } = Path.Combine(Path.GetTempPath(), $"vendas-xunit-{Guid.NewGuid():N}");
    public string WebAppDll => Path.Combine(Diretorio, "app", "WebApp.dll");
    public string WebApiDll => Path.Combine(Diretorio, "api", "WebApi.dll");

    public async Task InitializeAsync()
    {
        Directory.CreateDirectory(Diretorio);
        try
        {
            foreach (var projeto in new[] { "WebApp", "WebApi" })
            {
                var saida = Path.Combine(Diretorio, projeto == "WebApp" ? "app" : "api");
                var resultado = await Processo.ExecutarAsync(
                    Raiz, null, null, TimeSpan.FromMinutes(3),
                    "build", Path.Combine(Raiz, projeto, projeto + ".csproj"), "--no-restore", "-o", saida);
                Assert.True(resultado.Codigo == 0, resultado.Saida);
            }
        }
        catch
        {
            await DisposeAsync();
            throw;
        }
    }

    public Task DisposeAsync()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(Diretorio))
            Directory.Delete(Diretorio, recursive: true);
        return Task.CompletedTask;
    }

    private static string EncontrarRaiz()
    {
        var diretorio = new DirectoryInfo(AppContext.BaseDirectory);
        while (diretorio != null)
        {
            if (File.Exists(Path.Combine(diretorio.FullName, "WebApp", "WebApp.csproj")) &&
                File.Exists(Path.Combine(diretorio.FullName, "WebApi", "WebApi.csproj")))
                return diretorio.FullName;
            diretorio = diretorio.Parent;
        }
        throw new DirectoryNotFoundException("Não foi encontrada a raiz do repositório.");
    }
}

internal sealed class AmbienteIntegracao : IAsyncDisposable
{
    public const string Senha = "SyntheticTest123!";
    private readonly ProjetosFixture projetos;
    private readonly Dictionary<string, string> ambiente;
    private readonly List<Servidor> servidores = [];

    public string Diretorio { get; }
    public string UsuariosDb => Path.Combine(Diretorio, "users.db");
    public string NegocioDb => Path.Combine(Diretorio, "business.db");
    public string WebAppUrl { get; }
    public string WebApiUrl { get; }

    public AmbienteIntegracao(ProjetosFixture projetos)
    {
        this.projetos = projetos;
        Diretorio = Path.Combine(projetos.Diretorio, $"cenario-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Diretorio);
        var appPorta = PortaLivre();
        var apiPorta = PortaLivre();
        while (apiPorta == appPorta)
            apiPorta = PortaLivre();
        WebAppUrl = $"http://127.0.0.1:{appPorta}";
        WebApiUrl = $"http://127.0.0.1:{apiPorta}";
        ambiente = new()
        {
            ["ASPNETCORE_ENVIRONMENT"] = "Development",
            ["Jwt__SigningKey"] = Convert.ToBase64String(Encoding.UTF8.GetBytes("synthetic-integration-key-at-least-32-bytes")),
            ["InternalApi__Key"] = Convert.ToBase64String(Encoding.UTF8.GetBytes("synthetic-internal-key-32-bytes!")),
            ["ConnectionStrings__LocalUsersDatabase"] = $"Data Source={UsuariosDb}",
            ["ConnectionStrings__LocalDatabase"] = $"Data Source={NegocioDb}",
            ["WebApi__BaseUrl"] = WebApiUrl + "/",
            ["WebApp__BaseUrl"] = WebAppUrl + "/",
            ["Logging__LogLevel__Default"] = "Warning",
            ["Smtp__Host"] = "127.0.0.1",
            ["Smtp__Port"] = PortaLivre().ToString(),
            ["Smtp__FromAddress"] = "test@example.invalid",
            ["Smtp__UserName"] = "",
            ["Smtp__Password"] = "",
            ["Smtp__EnableSsl"] = "false"
            ,
            ["Observability__PrometheusEnabled"] = "true"
        };
    }

    public async Task IniciarAsync(bool configurarAdministrador = true, bool apiComChaveDiferente = false)
    {
        var inicial = await ConfigurarAdministradorAsync("");
        Assert.Equal(1, inicial.Codigo);
        using (var db = Abrir(UsuariosDb))
        {
            foreach (var email in new[] { "admin@example.invalid", "consulta@example.invalid" })
            {
                var id = Guid.NewGuid().ToString();
                var senha = new PasswordHasher<object>().HashPassword(new object(), Senha);
                Executar(db,
                    "INSERT INTO AspNetUsers (Id,FullName,UserName,NormalizedUserName,Email," +
                    "NormalizedEmail,EmailConfirmed,PasswordHash,SecurityStamp,ConcurrencyStamp," +
                    "PhoneNumberConfirmed,TwoFactorEnabled,LockoutEnabled,AccessFailedCount) " +
                    "VALUES ($id,$nome,$email,$normalizado,$email,$normalizado,1,$senha,$stamp,$concorrencia,0,0,1,0)",
                    ("$id", id), ("$nome", "Conta sintética"), ("$email", email),
                    ("$normalizado", email.ToUpperInvariant()), ("$senha", senha),
                    ("$stamp", Guid.NewGuid().ToString()), ("$concorrencia", Guid.NewGuid().ToString()));
            }
            Executar(db, "INSERT INTO AspNetUserRoles (UserId, RoleId) " +
                "SELECT u.Id, r.Id FROM AspNetUsers u CROSS JOIN AspNetRoles r " +
                "WHERE u.NormalizedEmail = 'CONSULTA@EXAMPLE.INVALID' AND r.NormalizedName = 'CONSULTA'");
        }
        if (configurarAdministrador)
        {
            var resultado = await ConfigurarAdministradorAsync("admin@example.invalid");
            Assert.True(resultado.Codigo == 0, resultado.Saida);
        }
        await IniciarServidorAsync(projetos.WebAppDll, "WebApp", WebAppUrl, "/Account/Login");
        await IniciarServidorAsync(projetos.WebApiDll, "WebApi", WebApiUrl, "/swagger/v1/swagger.json",
            apiComChaveDiferente ? Convert.ToBase64String(new byte[32]) : null);
    }

    public Task<ResultadoProcesso> ConfigurarAdministradorAsync(string email, string? chaveInterna = null)
    {
        var variaveis = new Dictionary<string, string>(ambiente);
        if (chaveInterna != null)
            variaveis["InternalApi__Key"] = chaveInterna;
        return Processo.ExecutarAsync(Path.Combine(projetos.Raiz, "WebApp"), variaveis, email + "\n",
            TimeSpan.FromSeconds(60), projetos.WebAppDll, "--configurar-administrador");
    }

    public async Task<ResultadoProcesso> IniciarApiLegadaAsync(string banco, string? chaveInterna = null)
    {
        var variaveis = new Dictionary<string, string>(ambiente)
        {
            ["ConnectionStrings__LocalDatabase"] = $"Data Source={banco}",
            ["ASPNETCORE_URLS"] = $"http://127.0.0.1:{PortaLivre()}"
        };
        if (chaveInterna != null)
            variaveis["InternalApi__Key"] = chaveInterna;
        return await Processo.ExecutarAsync(Path.Combine(projetos.Raiz, "WebApi"), variaveis, null,
            TimeSpan.FromSeconds(30), projetos.WebApiDll);
    }

    public async Task PararWebAppAsync() => await servidores[0].PararAsync();

    public Task<ResultadoProcesso> TentarIniciarSemPostgreSqlAsync(
        string projeto, string ambienteExecucao, bool exigirPostgres, bool informarBancoDeContas = false)
    {
        var variaveis = new Dictionary<string, string>(ambiente)
        {
            ["ASPNETCORE_ENVIRONMENT"] = ambienteExecucao,
            ["DOTNET_ENVIRONMENT"] = ambienteExecucao,
            ["Database__RequirePostgreSql"] = exigirPostgres.ToString(),
            ["ConnectionStrings__PostgresUsersDatabase"] = informarBancoDeContas
                ? "Host=127.0.0.1;Database=vendas_identity_db;Username=vendas"
                : "",
            ["ConnectionStrings__PostgresBusinessDatabase"] = " ",
            ["WebApp__BaseUrl"] = "https://localhost:5085/",
            ["WebApi__BaseUrl"] = "https://localhost:5152/",
            ["Cors__AllowedOrigins__0"] = "https://localhost:5085"
        };
        var dll = projeto == "WebApi" ? projetos.WebApiDll : projetos.WebAppDll;
        return Processo.ExecutarAsync(Path.Combine(projetos.Raiz, projeto), variaveis, null,
            TimeSpan.FromSeconds(30), dll);
    }

    public async Task IniciarWebAppComProxyAsync(string proxy)
    {
        var variaveis = new Dictionary<string, string>(ambiente)
        {
            ["ASPNETCORE_ENVIRONMENT"] = "Staging",
            ["ASPNETCORE_URLS"] = WebAppUrl,
            ["ASPNETCORE_HTTPS_PORT"] = "443",
            ["WebApi__BaseUrl"] = "https://127.0.0.1:443/",
            ["Proxy__TrustForwardedHeaders"] = "true",
            ["Proxy__KnownProxies__0"] = proxy
        };
        var servidor = new Servidor(Path.Combine(projetos.Raiz, "WebApp"), variaveis, projetos.WebAppDll);
        servidores.Add(servidor);
        await servidor.AguardarAsync(WebAppUrl + "/Account/Login", aceitaRedirecionamento: true);
    }

    private async Task IniciarServidorAsync(string dll, string projeto, string url, string sonda, string? chaveInterna = null)
    {
        var variaveis = new Dictionary<string, string>(ambiente) { ["ASPNETCORE_URLS"] = url };
        if (chaveInterna != null)
            variaveis["InternalApi__Key"] = chaveInterna;
        var servidor = new Servidor(Path.Combine(projetos.Raiz, projeto), variaveis, dll);
        servidores.Add(servidor);
        await servidor.AguardarAsync(url + sonda);
    }

    public static HttpClient CriarCliente() => new(new HttpClientHandler
    {
        AllowAutoRedirect = true,
        CookieContainer = new CookieContainer()
    }) { Timeout = TimeSpan.FromSeconds(20) };

    public static SqliteConnection Abrir(string arquivo)
    {
        var db = new SqliteConnection($"Data Source={arquivo};Pooling=False");
        db.Open();
        return db;
    }

    public static int Executar(SqliteConnection db, string sql, params (string Nome, object Valor)[] parametros)
    {
        using var comando = db.CreateCommand();
        comando.CommandText = sql;
        foreach (var (nome, valor) in parametros)
            comando.Parameters.AddWithValue(nome, valor);
        return comando.ExecuteNonQuery();
    }

    public static object? Escalar(SqliteConnection db, string sql, params (string Nome, object Valor)[] parametros)
    {
        using var comando = db.CreateCommand();
        comando.CommandText = sql;
        foreach (var (nome, valor) in parametros)
            comando.Parameters.AddWithValue(nome, valor);
        return comando.ExecuteScalar();
    }

    private static int PortaLivre()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try { return ((IPEndPoint)listener.LocalEndpoint).Port; }
        finally { listener.Stop(); }
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var servidor in servidores.AsEnumerable().Reverse())
            await servidor.PararAsync();
        if (Directory.Exists(Diretorio))
            Directory.Delete(Diretorio, recursive: true);
    }
}

internal record ResultadoProcesso(int Codigo, string Saida);

internal static class Processo
{
    public static ProcessStartInfo Criar(string diretorio, Dictionary<string, string>? ambiente, params string[] argumentos)
    {
        var info = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = diretorio,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (var argumento in argumentos)
            info.ArgumentList.Add(argumento);
        if (ambiente != null)
            foreach (var (nome, valor) in ambiente)
                info.Environment[nome] = valor;
        return info;
    }

    public static async Task<ResultadoProcesso> ExecutarAsync(
        string diretorio, Dictionary<string, string>? ambiente, string? entrada, TimeSpan timeout, params string[] argumentos)
    {
        var info = Criar(diretorio, ambiente, argumentos);
        info.RedirectStandardInput = entrada != null;
        using var processo = Process.Start(info) ?? throw new InvalidOperationException("Falha ao iniciar dotnet.");
        var saida = processo.StandardOutput.ReadToEndAsync();
        var erro = processo.StandardError.ReadToEndAsync();
        try
        {
            if (entrada != null)
            {
                await processo.StandardInput.WriteAsync(entrada);
                processo.StandardInput.Close();
            }
            using var cancelamento = new CancellationTokenSource(timeout);
            try { await processo.WaitForExitAsync(cancelamento.Token); }
            catch (OperationCanceledException)
            {
                throw new TimeoutException($"O processo dotnet excedeu {timeout}.");
            }
            return new(processo.ExitCode, await saida + await erro);
        }
        finally
        {
            if (!processo.HasExited)
            {
                processo.Kill(entireProcessTree: true);
                await processo.WaitForExitAsync();
            }
        }
    }
}

internal sealed class Servidor
{
    private readonly Process processo;
    private readonly Task<string> saida;
    private readonly Task<string> erro;
    private bool parado;

    public Servidor(string diretorio, Dictionary<string, string> ambiente, string dll)
    {
        processo = Process.Start(Processo.Criar(diretorio, ambiente, dll))
            ?? throw new InvalidOperationException("Falha ao iniciar servidor.");
        saida = processo.StandardOutput.ReadToEndAsync();
        erro = processo.StandardError.ReadToEndAsync();
    }

    public async Task AguardarAsync(string url, bool aceitaRedirecionamento = false)
    {
        using var cliente = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
        { Timeout = TimeSpan.FromSeconds(5) };
        for (var tentativa = 0; tentativa < 120; tentativa++)
        {
            if (processo.HasExited)
                throw new InvalidOperationException($"Servidor encerrou: {await saida}{await erro}");
            try
            {
                using var resposta = await cliente.GetAsync(url);
                if (resposta.IsSuccessStatusCode || aceitaRedirecionamento
                    && (int)resposta.StatusCode is >= 300 and < 400)
                    return;
            }
            catch (HttpRequestException) { }
            catch (TaskCanceledException) { }
            await Task.Delay(250);
        }
        throw new TimeoutException($"Servidor indisponível: {url}");
    }

    public async Task PararAsync()
    {
        if (parado)
            return;
        if (!processo.HasExited)
            processo.Kill(entireProcessTree: true);
        await processo.WaitForExitAsync();
        await Task.WhenAll(saida, erro);
        processo.Dispose();
        parado = true;
    }
}
