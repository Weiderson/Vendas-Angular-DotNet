using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using WebApi.Domain.Model;
using WebApi.infrastructure;

namespace WebApi.Infrastructure;

public sealed class PostgresContext : Context
{
    public PostgresContext(DbContextOptions<PostgresContext> options)
        : base(options)
    {
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Venda>().Property(v => v.DtInclusao)
            .HasColumnType("timestamp without time zone")
            .HasConversion(
                value => DateTime.SpecifyKind(value, DateTimeKind.Unspecified),
                value => value);

        // As datas de auditoria sem fuso dos registros antigos representam UTC.
        var utc = new ValueConverter<DateTime, DateTime>(
            value => value.Kind == DateTimeKind.Local
                ? value.ToUniversalTime()
                : DateTime.SpecifyKind(value, DateTimeKind.Utc),
            value => value);
        modelBuilder.Entity<Vendedor>().Property(v => v.DtInclusao).HasConversion(utc);
        modelBuilder.Entity<Projecao>().Property(p => p.DtInclusao).HasConversion(utc);
    }
}
