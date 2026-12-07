using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace WebApi.Infrastructure;

public sealed class ObservabilidadeApi
{
    public ActivitySource ActivitySource { get; } = new("WebApi");
    public Meter Meter { get; } = new("WebApi");
}
