using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using WebApi.Infrastructure;

#nullable disable

namespace WebApi.Migrations.Sqlite;

[DbContext(typeof(SqliteContext))]
[Migration("20261127233930_InitialSqlite")]
public sealed class InitialSqlite : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Fotos",
            columns: table => new
            {
                Id = table.Column<long>(type: "INTEGER", nullable: false).Annotation("Sqlite:Autoincrement", true),
                VendedorId = table.Column<long>(type: "INTEGER", nullable: false),
                NomeArquivo = table.Column<string>(type: "TEXT", nullable: true),
                TipoArquivo = table.Column<string>(type: "TEXT", nullable: false),
                ConteudoArquivo = table.Column<byte[]>(type: "BLOB", nullable: false),
                DtInclusao = table.Column<DateTime>(type: "TEXT", nullable: false),
                DtExclusao = table.Column<DateTime>(type: "TEXT", nullable: true)
            },
            constraints: table => table.PrimaryKey("PK_Fotos", x => x.Id));

        migrationBuilder.CreateTable(
            name: "Projecoes",
            columns: table => new
            {
                Id = table.Column<long>(type: "INTEGER", nullable: false).Annotation("Sqlite:Autoincrement", true),
                Ano = table.Column<string>(type: "TEXT", nullable: false),
                Valor = table.Column<long>(type: "INTEGER", nullable: false),
                DtInclusao = table.Column<DateTime>(type: "TEXT", nullable: true),
                DtAlteracao = table.Column<DateTime>(type: "TEXT", nullable: true),
                DtExclusao = table.Column<DateTime>(type: "TEXT", nullable: true)
            },
            constraints: table => table.PrimaryKey("PK_Projecoes", x => x.Id));

        migrationBuilder.CreateTable(
            name: "Vendas",
            columns: table => new
            {
                Id = table.Column<long>(type: "INTEGER", nullable: false).Annotation("Sqlite:Autoincrement", true),
                VendedorId = table.Column<long>(type: "INTEGER", nullable: false),
                Descricao = table.Column<string>(type: "TEXT", nullable: false),
                Valor = table.Column<decimal>(type: "TEXT", nullable: false),
                DtInclusao = table.Column<DateTime>(type: "TEXT", nullable: false),
                DtAlteracao = table.Column<DateTime>(type: "TEXT", nullable: true),
                DtExclusao = table.Column<DateTime>(type: "TEXT", nullable: true)
            },
            constraints: table => table.PrimaryKey("PK_Vendas", x => x.Id));

        migrationBuilder.CreateTable(
            name: "Vendedores",
            columns: table => new
            {
                Id = table.Column<long>(type: "INTEGER", nullable: false).Annotation("Sqlite:Autoincrement", true),
                NomeCompleto = table.Column<string>(type: "TEXT", nullable: false),
                DocumentoTipo = table.Column<string>(type: "TEXT", nullable: false),
                DocumentoNumero = table.Column<string>(type: "TEXT", nullable: false),
                Telefone = table.Column<string>(type: "TEXT", nullable: false),
                Relacionamento = table.Column<string>(type: "TEXT", nullable: false),
                Situacao = table.Column<string>(type: "TEXT", nullable: false),
                Email = table.Column<string>(type: "TEXT", nullable: false),
                DtInclusao = table.Column<DateTime>(type: "TEXT", nullable: false),
                DtAlteracao = table.Column<DateTime>(type: "TEXT", nullable: true),
                DtExclusao = table.Column<DateTime>(type: "TEXT", nullable: true)
            },
            constraints: table => table.PrimaryKey("PK_Vendedores", x => x.Id));
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "Fotos");
        migrationBuilder.DropTable(name: "Projecoes");
        migrationBuilder.DropTable(name: "Vendas");
        migrationBuilder.DropTable(name: "Vendedores");
    }
}
