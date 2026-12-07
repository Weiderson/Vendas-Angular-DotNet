namespace WebApp.Services;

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

    public static DateTime Converter(DateTime data)
    {
        if (data.Kind == DateTimeKind.Unspecified)
            return data;
        if (data.TimeOfDay == TimeSpan.Zero)
            return data.Date;
        var valorUtc = data.Kind == DateTimeKind.Utc
            ? data
            : DateTime.SpecifyKind(data, DateTimeKind.Utc);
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
