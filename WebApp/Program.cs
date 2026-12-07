using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.FileProviders;
using Microsoft.AspNetCore.HttpOverrides;
using System.Net;
using RazorClassLibrary;
using WebApp.Data;
using WebApp.Models;
using WebApp.Services;

if (args.Length > 0 && args[0] == "--importar-acessos")
{
    Environment.ExitCode = await IdentitySqliteImporter.ExecuteAsync(args);
    return;
}

var configurarAdministrador = args.Length == 1 && args[0] == "--configurar-administrador";
var builder = WebApplication.CreateBuilder(configurarAdministrador ? [] : args);

var internalApiKey = builder.Configuration["InternalApi:Key"];
var internalApiKeyBytes = new byte[32];
if (string.IsNullOrWhiteSpace(internalApiKey)
    || !Convert.TryFromBase64String(internalApiKey, internalApiKeyBytes, out var internalApiKeyLength)
    || internalApiKeyLength != internalApiKeyBytes.Length)
{
    throw new InvalidOperationException("Configure InternalApi:Key com uma chave Base64 de 32 bytes.");
}

var configuredWebApiBaseUrl = builder.Configuration["WebApi:BaseUrl"]
    ?? throw new InvalidOperationException(
        "WebApi:BaseUrl is not configured for the current environment.");
if (!Uri.TryCreate(configuredWebApiBaseUrl, UriKind.Absolute, out var webApiBaseUri)
    || webApiBaseUri is null
    || (webApiBaseUri.Scheme != Uri.UriSchemeHttp && webApiBaseUri.Scheme != Uri.UriSchemeHttps)
    || !string.IsNullOrEmpty(webApiBaseUri.UserInfo))
{
    throw new InvalidOperationException(
        "WebApi:BaseUrl must be an absolute HTTP or HTTPS URL without embedded credentials.");
}

if (!builder.Environment.IsDevelopment() && webApiBaseUri.Scheme != Uri.UriSchemeHttps)
{
    throw new InvalidOperationException("WebApi:BaseUrl must use HTTPS outside Development.");
}

if (!webApiBaseUri.AbsoluteUri.EndsWith("/", StringComparison.Ordinal))
{
    webApiBaseUri = new Uri(webApiBaseUri.AbsoluteUri + "/", UriKind.Absolute);
}

var webApiClientSettings = new WebApiClientSettings(webApiBaseUri);

builder.Services.AddControllersWithViews();
builder.Services.AddRazorPages();
builder.Services.AddProblemDetails();
builder.Services.AddSingleton(webApiClientSettings);
builder.Services.AddHttpClient(WebApiClientSettings.ClientName, client =>
{
    client.BaseAddress = webApiClientSettings.BaseAddress;
});
builder.Services.UrlRout("/About");

var postgresObrigatorio = builder.Environment.IsProduction()
    || builder.Configuration.GetValue<bool>("Database:RequirePostgreSql");
var postgresUsersConnection = builder.Configuration.GetConnectionString("PostgresUsersDatabase");
if (!string.IsNullOrWhiteSpace(postgresUsersConnection))
{
    builder.Services.AddDbContext<PostgresUserContext>(options => options.UseNpgsql(postgresUsersConnection));
    builder.Services.AddScoped<UserContext>(services => services.GetRequiredService<PostgresUserContext>());
}
else
{
    if (postgresObrigatorio)
        throw new InvalidOperationException("Configure ConnectionStrings__PostgresUsersDatabase para o banco PostgreSQL de contas.");

    var localUsersConnectionString = builder.Configuration.GetConnectionString("LocalUsersDatabase")
        ?? throw new InvalidOperationException("Connection string 'LocalUsersDatabase' was not found.");
    var localUsersConnection = new SqliteConnectionStringBuilder(localUsersConnectionString);
    localUsersConnection.DataSource = Path.GetFullPath(
        Path.Combine(builder.Environment.ContentRootPath, localUsersConnection.DataSource));

    builder.Services.AddDbContext<SqliteUserContext>(options => options.UseSqlite(localUsersConnection.ToString()));
    builder.Services.AddScoped<UserContext>(services => services.GetRequiredService<SqliteUserContext>());
}

var postgresBusinessConnection = builder.Configuration.GetConnectionString("PostgresBusinessDatabase");
if (!string.IsNullOrWhiteSpace(postgresBusinessConnection))
{
    builder.Services.AddDbContext<WebApp.Data.AppContext>(options => options.UseNpgsql(postgresBusinessConnection));
}
else
{
    if (postgresObrigatorio)
        throw new InvalidOperationException("Configure ConnectionStrings__PostgresBusinessDatabase para o banco PostgreSQL de negócio.");

    var localDatabaseConnectionString = builder.Configuration.GetConnectionString("LocalDatabase")
        ?? throw new InvalidOperationException("Connection string 'LocalDatabase' was not found.");
    var localDatabaseConnection = new SqliteConnectionStringBuilder(localDatabaseConnectionString);
    localDatabaseConnection.DataSource = Path.GetFullPath(
        Path.Combine(builder.Environment.ContentRootPath, localDatabaseConnection.DataSource));
    localDatabaseConnection.ForeignKeys = true;

    builder.Services.AddDbContext<WebApp.Data.AppContext>(options => options.UseSqlite(localDatabaseConnection.ToString()));
}

builder.Services
    .AddIdentity<Users, IdentityRole>(
        options =>
        {
            options.Password.RequireNonAlphanumeric = false;
            options.Password.RequiredUniqueChars = 8;
            options.Password.RequireUppercase = false;
            options.Password.RequireLowercase = false;

            options.User.RequireUniqueEmail = true;
            options.Lockout.AllowedForNewUsers = true;
            options.Lockout.MaxFailedAccessAttempts = 5;
            options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            options.SignIn.RequireConfirmedAccount = false;
            options.SignIn.RequireConfirmedEmail = true;
            options.SignIn.RequireConfirmedPhoneNumber = false;
        })
    .AddEntityFrameworkStores<UserContext>()
    .AddDefaultTokenProviders();

builder.Services.ConfigureApplicationCookie(options =>
{
    options.ExpireTimeSpan = TimeSpan.FromHours(2);
    options.SlidingExpiration = true;
    options.AccessDeniedPath = "/Account/AcessoNegado";
    options.Events.OnRedirectToAccessDenied = context =>
    {
        if (context.Request.Headers.XRequestedWith == "XMLHttpRequest")
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
        else
            context.Response.Redirect(context.RedirectUri);
        return Task.CompletedTask;
    };
    options.Events.OnRedirectToLogin = context =>
    {
        if (context.Request.Headers.XRequestedWith == "XMLHttpRequest")
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        else
            context.Response.Redirect(context.RedirectUri);
        return Task.CompletedTask;
    };
});
builder.Services.Configure<SecurityStampValidatorOptions>(options =>
    options.ValidationInterval = TimeSpan.Zero);
builder.Services.AddScoped<GerenciadorPerfis>();
builder.Services.AddTransient<IAccountEmailSender, SmtpAccountEmailSender>();
builder.Services.AddScoped<IJwtTokenService, JwtTokenService>();
builder.Services.AddScoped<WebApiClientFactory>();
builder.Services.AddScoped<IPainelVendedoresService, PainelVendedoresService>();
builder.Services.AddScoped<ProjecaoApiService>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<IVendaApiService, VendaApiService>();
builder.Services.AddScoped<VendedorApiService>();

var app = builder.Build();

var confiarProxy = builder.Configuration.GetValue<bool>("Proxy:TrustForwardedHeaders");
if (!app.Environment.IsDevelopment() && confiarProxy)
{
    var proxys = builder.Configuration.GetSection("Proxy:KnownProxies").Get<string[]>() ?? [];
    if (proxys.Length == 0)
        throw new InvalidOperationException(
            "Em Production, configure Proxy:KnownProxies quando TrustForwardedHeaders estiver habilitado.");

    var forwardedOptions = new ForwardedHeadersOptions
    {
        ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
        ForwardLimit = 1
    };
    forwardedOptions.KnownIPNetworks.Clear();
    forwardedOptions.KnownProxies.Clear();
    foreach (var proxy in proxys)
    {
        if (!IPAddress.TryParse(proxy, out var address))
            throw new InvalidOperationException($"Proxy conhecido inválido: {proxy}");
        forwardedOptions.KnownProxies.Add(address);
    }
    app.UseForwardedHeaders(forwardedOptions);
}

using (var scope = app.Services.CreateScope())
{
    var userContext = scope.ServiceProvider.GetRequiredService<UserContext>();
    if (userContext is SqliteUserContext sqliteUserContext)
    {
        SqliteUserMigrationBootstrapper.Apply(sqliteUserContext);
    }
    else
    {
        await userContext.Database.MigrateAsync();
    }
    await scope.ServiceProvider.GetRequiredService<GerenciadorPerfis>().CriarPerfisAsync();
    if (configurarAdministrador)
    {
        Console.Write("E-mail da conta confirmada: ");
        var email = Console.ReadLine();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<Users>>();
        var user = string.IsNullOrWhiteSpace(email) ? null : await userManager.FindByEmailAsync(email.Trim());
        if (user == null)
        {
            Console.Error.WriteLine("Conta não encontrada.");
            Environment.ExitCode = 1;
            return;
        }
        try
        {
            await scope.ServiceProvider.GetRequiredService<GerenciadorPerfis>()
                .DefinirPerfilAsync(user, PerfisAcesso.Administrador, primeiroAdministrador: true);
            Console.WriteLine("Administrador inicial configurado.");
        }
        catch (PerfilException ex)
        {
            Console.Error.WriteLine(ex.Message);
            Environment.ExitCode = 1;
        }
        return;
    }
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");    
    app.UseHsts();
    app.UseHttpsRedirection();
}

var arquivosPath = Path.Combine(builder.Environment.ContentRootPath, "arquivos");
if (!Directory.Exists(arquivosPath))
{
    Directory.CreateDirectory(arquivosPath);
}

app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(arquivosPath),
    RequestPath = "/static"
});

var rotasAnteriores = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
{
    ["/VendedorApp/React"] = "/Projecao",
    ["/Angular/Vendas"] = "/Vendas",
    ["/VendaApi/React"] = "/Vendas/Comparacao",
    ["/VendedorApi/React"] = "/Vendedores",
    ["/ProjecaoApi/React"] = "/Metas",
    ["/Usuarios/React"] = "/Usuarios"
};
app.Use(async (context, next) =>
{
    var caminho = context.Request.Path.Value?.TrimEnd('/');
    if ((HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method)) &&
        caminho != null && rotasAnteriores.TryGetValue(caminho, out var atual))
    {
        context.Response.Redirect(context.Request.PathBase.Add(new PathString(atual)).ToUriComponent() +
            context.Request.QueryString.ToUriComponent());
        return;
    }
    await next();
});

app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.MapStaticAssets();
app.MapControllerRoute(name: "default", pattern: "{controller=Home}/{action=Index}/{id?}").WithStaticAssets();
app.MapRazorPages();
app.Run();
