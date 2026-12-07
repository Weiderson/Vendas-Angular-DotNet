using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using WebApi.Infrastructure;

#nullable disable

namespace WebApi.Migrations.Sqlite;

[DbContext(typeof(SqliteContext))]
[Migration("20261202193000_UniqueProjecaoAno")]
public partial class UniqueProjecaoAno : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateIndex(
            name: "IX_Projecoes_Ano",
            table: "Projecoes",
            column: "Ano",
            unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_Projecoes_Ano",
            table: "Projecoes");
    }
}
