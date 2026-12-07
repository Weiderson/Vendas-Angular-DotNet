namespace WebApi.Infrastructure;

public static class HoraBrasil
{
    private static readonly TimeZoneInfo Zona =
        TryObter("America/Sao_Paulo")
        ?? TryObter("E. South America Standard Time")
        ?? TimeZoneInfo.CreateCustomTimeZone(
            "UTC_Menos_Tres",
            TimeSpan.FromHours(-3),
            "Brasil",
            "Brasil");

    public static DateTime Hoje => TimeZoneInfo
        .ConvertTimeFromUtc(DateTime.UtcNow, Zona)
        .Date;

    public static DateTime ParaDataComercial(DateTime data)
    {
        return DateTime.SpecifyKind(data.Date, DateTimeKind.Unspecified);
    }

    public static DateTime ParaBrasil(DateTime utc)
    {
        var valorUtc = utc.Kind == DateTimeKind.Utc
            ? utc
            : DateTime.SpecifyKind(utc, DateTimeKind.Utc);
        return TimeZoneInfo.ConvertTimeFromUtc(valorUtc, Zona);
    }

    private static TimeZoneInfo? TryObter(string id)
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(id);
        }
        catch (TimeZoneNotFoundException)
        {
            return null;
        }
        catch (InvalidTimeZoneException)
        {
            return null;
        }
    }
}
