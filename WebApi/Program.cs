using Asp.Versioning;
using Asp.Versioning.ApiExplorer;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;
using System.ComponentModel;
using System.Security.Claims;
using System.Net;
using System.Net.Http.Headers;
using System.Diagnostics;
using System.Threading.RateLimiting;
using OpenTelemetry.Metrics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;
using System.Reflection;
using Microsoft.IdentityModel.Tokens;
using WebApi.Configure.Swagger;
using WebApi.infrastructure;
using WebApi.Infrastructure;

if (args.Length > 0 && args[0] == "--importar-dados")
{
    Environment.ExitCode = await BusinessSqliteImporter.ExecuteAsync(args);
    return;
}

var builder = WebApplication.CreateBuilder(args);

var configuredWebAppBaseUrl = builder.Configuration["WebApp:BaseUrl"]
    ?? throw new InvalidOperationException("WebApp:BaseUrl is not configured.");
if (!Uri.TryCreate(configuredWebAppBaseUrl, UriKind.Absolute, out var webAppBaseUri)
    || webAppBaseUri is null
    || (webAppBaseUri.Scheme != Uri.UriSchemeHttp && webAppBaseUri.Scheme != Uri.UriSchemeHttps)
    || !string.IsNullOrEmpty(webAppBaseUri.UserInfo))
{
    throw new InvalidOperationException("WebApp:BaseUrl must be an absolute HTTP or HTTPS URL without embedded credentials.");
}

if (!builder.Environment.IsDevelopment() && webAppBaseUri.Scheme != Uri.UriSchemeHttps)
{
    throw new InvalidOperationException("WebApp:BaseUrl must use HTTPS outside Development.");
}

if (!webAppBaseUri.AbsoluteUri.EndsWith("/", StringComparison.Ordinal))
{
    webAppBaseUri = new Uri(webAppBaseUri.AbsoluteUri + "/", UriKind.Absolute);
}

var jwtIssuer = builder.Configuration["Jwt:Issuer"]
    ?? throw new InvalidOperationException("Jwt:Issuer is not configured.");
var jwtAudience = builder.Configuration["Jwt:Audience"]
    ?? throw new InvalidOperationException("Jwt:Audience is not configured.");
var configuredJwtKey = builder.Configuration["Jwt:SigningKey"]
    ?? throw new InvalidOperationException(
        "Configure Jwt:SigningKey using User Secrets or an environment variable.");
var internalApiKey = builder.Configuration["InternalApi:Key"];
var internalApiKeyBytes = new byte[32];
if (string.IsNullOrWhiteSpace(internalApiKey)
    || !Convert.TryFromBase64String(internalApiKey, internalApiKeyBytes, out var internalApiKeyLength)
    || internalApiKeyLength != internalApiKeyBytes.Length)
{
    throw new InvalidOperationException("Configure InternalApi:Key com uma chave Base64 de 32 bytes.");
}

byte[] jwtKeyBytes;
try
{
    jwtKeyBytes = Convert.FromBase64String(configuredJwtKey);
}
catch (FormatException ex)
{
    throw new InvalidOperationException("Jwt:SigningKey must be a Base64-encoded key.", ex);
}

if (jwtKeyBytes.Length < 32)
{
    throw new InvalidOperationException("Jwt:SigningKey must contain at least 256 bits.");
}

builder.Services.AddControllers()
    .ConfigureApiBehaviorOptions(options =>
    {
        options.InvalidModelStateResponseFactory = context =>
            new BadRequestObjectResult(new
            {
                message = "Um ou mais campos são inválidos. Corrija os dados enviados."
            });
    });
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddProblemDetails();

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("login", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "desconhecido",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                AutoReplenishment = true
            }));
    options.OnRejected = async (context, cancellationToken) =>
    {
        context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        context.HttpContext.Response.ContentType = "application/json";
        await context.HttpContext.Response.WriteAsJsonAsync(
            new { message = "Muitas tentativas. Aguarde um minuto antes de tentar novamente." },
            cancellationToken);
    };
});

var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
    ?? [];
if (!builder.Environment.IsDevelopment() && allowedOrigins.Length == 0)
{
    throw new InvalidOperationException(
        "Em Production, configure Cors:AllowedOrigins com a origem HTTPS do WebApp.");
}
if (!builder.Environment.IsDevelopment())
{
    foreach (var origin in allowedOrigins)
    {
        if (!Uri.TryCreate(origin, UriKind.Absolute, out var originUri)
            || originUri.Scheme != Uri.UriSchemeHttps
            || !string.IsNullOrEmpty(originUri.UserInfo))
        {
            throw new InvalidOperationException(
                "Cors:AllowedOrigins deve conter somente origens HTTPS absolutas, sem credenciais.");
        }
    }
}
builder.Services.AddCors(options =>
{
    options.AddPolicy("webapp", policy =>
    {
        policy.WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});
builder.Services.AddSingleton<ObservabilidadeApi>();
builder.Services
    .AddOpenTelemetry()
    .WithMetrics(metrics => metrics
        .AddAspNetCoreInstrumentation()
        .AddMeter("WebApi")
        .AddPrometheusExporter());

builder.Services.AddApiVersioning(options =>
{
    options.ReportApiVersions = true;
    options.ApiVersionReader = new UrlSegmentApiVersionReader();
})
.AddMvc() 
.AddApiExplorer(options =>
{
    options.GroupNameFormat = "'v'VVV";
    options.SubstituteApiVersionInUrl = true;
});


builder.Services.AddSwaggerGen(c =>
{
    c.OperationFilter<SwaggerDefaultValues>();
    c.OperationFilter<SwaggerAuthorizationOperationFilter>();
    c.CustomSchemaIds(x => x.GetCustomAttribute<DisplayNameAttribute>(false)?.DisplayName ?? x.Name);
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Description = "Informe apenas o token JWT retornado por POST /api/v1/auth/login. O Swagger adiciona o prefixo Bearer.",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT"
    });
});

builder.Services.AddTransient<IConfigureOptions<SwaggerGenOptions>, ConfigureSwaggerGenOptions>();
builder.Services.AddHttpClient("WebAppIdentity", client =>
{
    client.BaseAddress = webAppBaseUri;
    client.Timeout = TimeSpan.FromSeconds(15);
    client.DefaultRequestHeaders.Add("X-Internal-Api-Key", Convert.ToBase64String(internalApiKeyBytes));
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddHttpClient("WebAppAuthorization", client =>
{
    client.BaseAddress = webAppBaseUri;
    client.Timeout = TimeSpan.FromSeconds(15);
    client.DefaultRequestHeaders.Add("X-Internal-Api-Key", Convert.ToBase64String(internalApiKeyBytes));
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtIssuer,
            ValidateAudience = true,
            ValidAudience = jwtAudience,
            ValidateLifetime = true,
            RequireExpirationTime = true,
            RequireSignedTokens = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(jwtKeyBytes),
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            NameClaimType = ClaimTypes.Name,
            RoleClaimType = ClaimTypes.Role,
            ClockSkew = TimeSpan.FromSeconds(30)
        };
        options.Events = new JwtBearerEvents
        {
            OnChallenge = async context =>
            {
                context.HandleResponse();
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                context.Response.ContentType = "application/json";
                await context.Response.WriteAsJsonAsync(new
                {
                    message = "Autenticação necessária ou token inválido."
                });
            },
            OnForbidden = async context =>
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                context.Response.ContentType = "application/json";
                await context.Response.WriteAsJsonAsync(new
                {
                    message = "Você não tem permissão para executar esta operação."
                });
            }
        };
    });
builder.Services.AddAuthorization();

var postgresObrigatorio = builder.Environment.IsProduction()
    || builder.Configuration.GetValue<bool>("Database:RequirePostgreSql");
var postgresBusinessConnection = builder.Configuration.GetConnectionString("PostgresBusinessDatabase");
if (!string.IsNullOrWhiteSpace(postgresBusinessConnection))
{
    builder.Services.AddDbContext<PostgresContext>(options => options.UseNpgsql(postgresBusinessConnection));
    builder.Services.AddScoped<Context>(services => services.GetRequiredService<PostgresContext>());
}
else
{
    if (postgresObrigatorio)
        throw new InvalidOperationException("Configure ConnectionStrings__PostgresBusinessDatabase para o banco PostgreSQL de negócio.");

    var localConnectionString = builder.Configuration.GetConnectionString("LocalDatabase")
        ?? throw new InvalidOperationException("Connection string 'LocalDatabase' was not found.");
    var localConnection = new SqliteConnectionStringBuilder(localConnectionString);
    localConnection.DataSource = Path.GetFullPath(Path.Combine(builder.Environment.ContentRootPath, localConnection.DataSource));
    localConnection.ForeignKeys = true;

    builder.Services.AddDbContext<SqliteContext>(options => options.UseSqlite(localConnection.ToString()));
    builder.Services.AddScoped<Context>(services => services.GetRequiredService<SqliteContext>());
}


var app = builder.Build();
var observabilidade = app.Services.GetRequiredService<ObservabilidadeApi>();
var requisicoesMetricas = observabilidade.Meter.CreateCounter<long>(
    "webapi_requisicoes_total",
    unit: "{requisicao}",
    description: "Quantidade de requisições HTTP processadas pela API.");
var errosMetricas = observabilidade.Meter.CreateCounter<long>(
    "webapi_erros_total",
    unit: "{erro}",
    description: "Quantidade de respostas HTTP com status 400 ou superior.");

app.Use(async (context, next) =>
{
    var correlationId = context.Request.Headers["X-Correlation-ID"].FirstOrDefault();
    if (string.IsNullOrWhiteSpace(correlationId))
        correlationId = Guid.NewGuid().ToString("N");
    context.TraceIdentifier = correlationId;
    var inicio = Stopwatch.GetTimestamp();
    context.Response.OnStarting(() =>
    {
        context.Response.Headers["X-Correlation-ID"] = correlationId;
        var duracao = Stopwatch.GetElapsedTime(inicio);
        context.Response.Headers["Server-Timing"] = $"app;dur={duracao.TotalMilliseconds:0}";
        return Task.CompletedTask;
    });
    using var atividade = observabilidade.ActivitySource.StartActivity(
        $"{context.Request.Method} {context.Request.Path}");
    atividade?.SetTag("http.request.method", context.Request.Method);
    atividade?.SetTag("url.path", context.Request.Path.Value);
    try
    {
        await next();
    }
    finally
    {
        var tags = new TagList
        {
            { "http.request.method", context.Request.Method },
            { "http.response.status_code", context.Response.StatusCode }
        };
        requisicoesMetricas.Add(1, tags);
        if (context.Response.StatusCode >= StatusCodes.Status400BadRequest)
            errosMetricas.Add(1, tags);
        atividade?.SetTag("http.response.status_code", context.Response.StatusCode);
    }
});
app.UseExceptionHandler();

var confiarProxy = builder.Configuration.GetValue<bool>("Proxy:TrustForwardedHeaders");
if (!builder.Environment.IsDevelopment() && confiarProxy)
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
    var context = scope.ServiceProvider.GetRequiredService<Context>();
    if (context is SqliteContext sqliteContext)
    {
        SqliteMigrationBootstrapper.Apply(sqliteContext);
    }
    else
    {
        await context.Database.MigrateAsync();
    }

    var seedDemoData = (context is SqliteContext && app.Environment.IsDevelopment())
        || app.Configuration.GetValue<bool>("Database:SeedDemoData");
    if (seedDemoData)
    {
        DatabaseSeeder.Seed(context);
    }
}

var versionDescriptionProvider = app.Services.GetRequiredService<IApiVersionDescriptionProvider>();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(options =>
    {
        foreach (var description in versionDescriptionProvider.ApiVersionDescriptions)
        {
            options.SwaggerEndpoint($"/swagger/{description.GroupName}/swagger.json",
                $"API de Gestão de Vendas - {description.GroupName.ToUpper()}");
        }
    });
}

if (builder.Configuration.GetValue<bool>("Observability:PrometheusEnabled"))
{
    app.MapPrometheusScrapingEndpoint("/metrics");
}
app.MapGet("/health/live", () => Results.Ok(new
{
    status = "ok",
    timestampUtc = DateTime.UtcNow
}));

app.MapGet("/health/ready", async (Context banco, CancellationToken cancelamento) =>
{
    using var prazo = CancellationTokenSource.CreateLinkedTokenSource(cancelamento);
    prazo.CancelAfter(TimeSpan.FromSeconds(3));
    try
    {
        if (await banco.Database.CanConnectAsync(prazo.Token))
            return Results.Ok(new { status = "ready" });
    }
    catch (OperationCanceledException) when (!cancelamento.IsCancellationRequested)
    {
    }

    return Results.Json(new { status = "unavailable" }, statusCode: StatusCodes.Status503ServiceUnavailable);
});

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseRouting();
app.UseCors("webapp");
app.UseRateLimiter();
app.UseStatusCodePages(async statusContext =>
{
    if (statusContext.HttpContext.Response.HasStarted)
        return;

    var statusCode = statusContext.HttpContext.Response.StatusCode;
    var message = statusCode switch
    {
        StatusCodes.Status400BadRequest => "A solicitação é inválida.",
        StatusCodes.Status401Unauthorized => "Autenticação necessária ou token inválido.",
        StatusCodes.Status403Forbidden => "Você não tem permissão para executar esta operação.",
        StatusCodes.Status404NotFound => "Recurso inexistente.",
        StatusCodes.Status503ServiceUnavailable => "O serviço está indisponível no momento.",
        _ => "Não foi possível processar a solicitação."
    };

    statusContext.HttpContext.Response.ContentType = "application/json";
    await statusContext.HttpContext.Response.WriteAsJsonAsync(new { message });
});
app.UseAuthentication();
app.Use(async (context, next) =>
{
    var requerAdministrador = context.GetEndpoint()?.Metadata.GetOrderedMetadata<IAuthorizeData>()
        .Any(data => data.Roles?.Split(',').Any(role =>
            role.Trim().Equals("Administrador", StringComparison.Ordinal)) == true) == true;
    if (!requerAdministrador || context.User.Identity?.IsAuthenticated != true)
    {
        await next();
        return;
    }

    using var request = new HttpRequestMessage(HttpMethod.Post, "api/auth/autorizar-administrador");
    if (!AuthenticationHeaderValue.TryParse(context.Request.Headers.Authorization, out var authorization))
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        await context.Response.WriteAsJsonAsync(new
        {
            message = "Autenticação necessária ou token inválido."
        });
        return;
    }
    request.Headers.Authorization = authorization;
    try
    {
        using var client = context.RequestServices.GetRequiredService<IHttpClientFactory>()
            .CreateClient("WebAppAuthorization");
        using var response = await client.SendAsync(request, context.RequestAborted);
        if (response.Headers.TryGetValues("X-Internal-Auth-Failed", out var erros)
            && erros.Contains("true", StringComparer.OrdinalIgnoreCase))
        {
            app.Logger.LogError("O WebApp rejeitou a autenticação interna da API.");
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            await context.Response.WriteAsJsonAsync(new { message = "O serviço está indisponível no momento." });
            return;
        }
        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            context.Response.StatusCode = (int)response.StatusCode;
            await context.Response.WriteAsJsonAsync(new
            {
                message = response.StatusCode == HttpStatusCode.Forbidden
                    ? "Você não tem permissão para executar esta operação."
                    : "Autenticação necessária ou token inválido."
            });
            return;
        }
        if (response.StatusCode != HttpStatusCode.NoContent)
        {
            app.Logger.LogError("O serviço de autorização retornou HTTP {StatusCode}.", (int)response.StatusCode);
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            await context.Response.WriteAsJsonAsync(new
            {
                message = "O serviço está indisponível no momento."
            });
            return;
        }

    }
    catch (HttpRequestException ex)
    {
        app.Logger.LogError(ex, "Não foi possível consultar o serviço de autorização.");
        context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        await context.Response.WriteAsJsonAsync(new
        {
            message = "O serviço está indisponível no momento."
        });
        return;
    }
    catch (TaskCanceledException ex) when (!context.RequestAborted.IsCancellationRequested)
    {
        app.Logger.LogError(ex, "O serviço de autorização excedeu o tempo limite.");
        context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        await context.Response.WriteAsJsonAsync(new
        {
            message = "O serviço excedeu o tempo limite."
        });
        return;
    }
    if (context.User.Identity is ClaimsIdentity identity && !context.User.IsInRole("Administrador"))
        identity.AddClaim(new Claim(ClaimTypes.Role, "Administrador"));
    await next();
});
app.UseAuthorization();
app.MapControllers();

app.Run();
