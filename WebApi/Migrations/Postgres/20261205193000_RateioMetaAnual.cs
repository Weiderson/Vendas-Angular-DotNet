using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using WebApi.Infrastructure;

namespace WebApi.Migrations.Postgres;

[DbContext(typeof(PostgresContext))]
[Migration("20261205193000_RateioMetaAnual")]
public sealed class RateioMetaAnual : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.AddColumn<string>("RateioJson", "Projecoes", type: "text", nullable: true);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropColumn("RateioJson", "Projecoes");
}
