using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using WebApi.Infrastructure;

namespace WebApi.Migrations.Sqlite;

[DbContext(typeof(SqliteContext))]
[Migration("20261204120000_VinculosVendedor")]
public sealed class VinculosVendedor : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => Rebuild(migrationBuilder, true);

    protected override void Down(MigrationBuilder migrationBuilder) => Rebuild(migrationBuilder, false);

    private static void Rebuild(MigrationBuilder migrationBuilder, bool enforceRelationships)
    {
        var foreignKey = enforceRelationships
            ? """, FOREIGN KEY ("VendedorId") REFERENCES "Vendedores" ("Id") ON DELETE RESTRICT"""
            : "";
        migrationBuilder.Sql($"""
            CREATE TEMP TABLE "__vinculos_sequencias" AS
                SELECT name, seq FROM sqlite_sequence WHERE name IN ('Fotos', 'Vendas');
            CREATE TABLE "__Fotos_rebuild" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_Fotos" PRIMARY KEY AUTOINCREMENT,
                "VendedorId" INTEGER NOT NULL,
                "NomeArquivo" TEXT NULL,
                "TipoArquivo" TEXT NOT NULL,
                "ConteudoArquivo" BLOB NOT NULL,
                "DtInclusao" TEXT NOT NULL,
                "DtExclusao" TEXT NULL
                {foreignKey}
            );
            INSERT INTO "__Fotos_rebuild" SELECT * FROM "Fotos";
            DROP TABLE "Fotos";
            ALTER TABLE "__Fotos_rebuild" RENAME TO "Fotos";
            CREATE TABLE "__Vendas_rebuild" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_Vendas" PRIMARY KEY AUTOINCREMENT,
                "VendedorId" INTEGER NOT NULL,
                "Descricao" TEXT NOT NULL,
                "Valor" TEXT NOT NULL,
                "DtInclusao" TEXT NOT NULL,
                "DtAlteracao" TEXT NULL,
                "DtExclusao" TEXT NULL
                {foreignKey}
            );
            INSERT INTO "__Vendas_rebuild" SELECT * FROM "Vendas";
            DROP TABLE "Vendas";
            ALTER TABLE "__Vendas_rebuild" RENAME TO "Vendas";
            UPDATE sqlite_sequence
                SET seq = MAX(seq, COALESCE((SELECT seq FROM "__vinculos_sequencias" WHERE name = sqlite_sequence.name), 0))
                WHERE name IN ('Fotos', 'Vendas');
            INSERT INTO sqlite_sequence (name, seq)
                SELECT name, seq FROM "__vinculos_sequencias" AS anterior
                WHERE NOT EXISTS (SELECT 1 FROM sqlite_sequence WHERE name = anterior.name);
            DROP TABLE "__vinculos_sequencias";
            """);
        if (enforceRelationships)
        {
            migrationBuilder.CreateIndex("IX_Fotos_VendedorId", "Fotos", "VendedorId", unique: true);
            migrationBuilder.CreateIndex("IX_Vendas_VendedorId", "Vendas", "VendedorId");
        }
    }
}
