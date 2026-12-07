namespace WebApp.Services;

public sealed record WebApiClientSettings(Uri BaseAddress)
{
    public const string ClientName = "WebApi";
}
