using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using WebApi.Infrastructure;

namespace WebApi.Migrations.Sqlite;

[DbContext(typeof(SqliteContext))]
[Migration("20261205193000_RateioMetaAnual")]
public sealed class RateioMetaAnual : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.AddColumn<string>("RateioJson", "Projecoes", type: "TEXT", nullable: true);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropColumn("RateioJson", "Projecoes");
}
