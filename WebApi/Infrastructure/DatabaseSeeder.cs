using WebApi.Domain.Model;
using WebApi.infrastructure;

namespace WebApi.Infrastructure;

public static class DatabaseSeeder
{
    public static void Seed(Context context)
    {
        if (context.Vendedores.Any()
            || context.Vendas.Any()
            || context.Fotos.Any()
            || context.Projecoes.Any())
        {
            return;
        }

        using var transaction = context.Database.BeginTransaction();

        var vendedores = new[]
        {
            new Vendedor
            {
                NomeCompleto = "Ana Costa",
                DocumentoTipo = "CPF",
                DocumentoNumero = "11266798528",
                Telefone = "11999990001",
                Relacionamento = "Contratado",
                Situacao = "Ativo",
                Email = "ana.costa@example.com",
                DtInclusao = new DateTime(HoraBrasil.Hoje.Year, 1, 1)
            },
            new Vendedor
            {
                NomeCompleto = "Bruno Lima",
                DocumentoTipo = "CPF",
                DocumentoNumero = "44304640143",
                Telefone = "11999990002",
                Relacionamento = "Contratado",
                Situacao = "Ativo",
                Email = "bruno.lima@example.com"
            },
            new Vendedor
            {
                NomeCompleto = "Carla Mendes",
                DocumentoTipo = "CPF",
                DocumentoNumero = "63286277002",
                Telefone = "11999990003",
                Relacionamento = "Contratado",
                Situacao = "Ativo",
                Email = "carla.mendes@example.com"
            },
            new Vendedor
            {
                NomeCompleto = "Diego Alves",
                DocumentoTipo = "CPF",
                DocumentoNumero = "67151452454",
                Telefone = "11999990004",
                Relacionamento = "Contratado",
                Situacao = "Ativo",
                Email = "diego.alves@example.com"
            },
            new Vendedor
            {
                NomeCompleto = "João Pereira",
                DocumentoTipo = "CPF",
                DocumentoNumero = "84405537224",
                Telefone = "11999990005",
                Relacionamento = "Contratado",
                Situacao = "Ativo",
                Email = "joao.pereira@example.com"
            },
            new Vendedor
            {
                NomeCompleto = "Mariana Souza",
                DocumentoTipo = "CPF",
                DocumentoNumero = "93750083711",
                Telefone = "11999990006",
                Relacionamento = "Externo",
                Situacao = "Ativo",
                Email = "mariana.souza@example.com"
            }
        };

        context.Vendedores.AddRange(vendedores);
        context.SaveChanges();

        if (vendedores.Any(vendedor => vendedor.Id is null))
        {
            throw new InvalidOperationException("Não foi possível gerar os IDs dos vendedores de demonstração.");
        }

        var vendas = new List<Venda>();
        var meses = new[] { 1, 3, 5, 7, 10 };
        var totaisPorVendedor = new Dictionary<int, decimal[]>
        {
            [2025] = [700_000m, 690_000m, 680_000m, 675_000m, 635_000m, 625_000m],
            [2026] = [740_000m, 710_000m, 700_000m, 690_000m, 680_000m, 670_000m]
        };
        var pesos = new[] { 0.18m, 0.22m, 0.16m, 0.24m, 0.20m };

        foreach (var vendedor in vendedores)
        {
            var indiceVendedor = Array.IndexOf(vendedores, vendedor);

            foreach (var (ano, totais) in totaisPorVendedor)
            {
                var alvo = totais[indiceVendedor];
                var valoresAno = new decimal[5];
                var acumulado = 0m;

                for (var indice = 0; indice < 5; indice++)
                {
                    var peso = pesos[indice];
                    var valor = indice == 4
                        ? alvo - acumulado
                        : Math.Round(alvo * peso, 0, MidpointRounding.AwayFromZero);
                    valoresAno[indice] = valor;
                    acumulado += valor;
                }

                for (var indice = 0; indice < 5; indice++)
                {
                    vendas.Add(new Venda
                    {
                        VendedorId = vendedor.Id!.Value,
                        Descricao = $"Venda de demonstração {ano} - mês {meses[indice % meses.Length]:00}",
                        Valor = valoresAno[indice],
                        DtInclusao = new DateTime(
                            ano,
                            meses[indice % meses.Length],
                            10 + indiceVendedor)
                    });
                }
            }
        }

        context.Vendas.AddRange(vendas);
        context.Projecoes.AddRange(
            new Projecao
            {
                Ano = "2025",
                Valor = 4_000_000,
                DtInclusao = DateTime.UtcNow
            },
            new Projecao
            {
                Ano = "2026",
                Valor = 4_300_000,
                DtInclusao = DateTime.UtcNow
            });

        SeedMissingDemoPhotos(context);
        context.SaveChanges();
        transaction.Commit();
    }

    private static void SeedMissingDemoPhotos(Context context)
    {
        var photoSeeds = new (string Email, string FileName)[]
        {
            ("ana.costa@example.com", "ana-costa.jpg"),
            ("bruno.lima@example.com", "bruno-lima.jpg"),
            ("carla.mendes@example.com", "carla-mendes.jpg"),
            ("diego.alves@example.com", "diego-alves.jpg"),
            ("joao.pereira@example.com", "joao-pereira.jpg"),
            ("mariana.souza@example.com", "mariana-souza.jpg")
        };
        var assembly = typeof(DatabaseSeeder).Assembly;

        foreach (var (email, fileName) in photoSeeds)
        {
            var vendedor = context.Vendedores.FirstOrDefault(v => v.Email == email);
            if (vendedor?.Id is not long vendedorId
                || context.Fotos.Any(f => f.VendedorId == vendedorId))
            {
                continue;
            }

            var resourceName = $"WebApi.Infrastructure.SeedImages.{fileName}";
            using var imageStream = assembly.GetManifestResourceStream(resourceName)
                ?? throw new InvalidOperationException($"Seed image '{resourceName}' was not found.");
            using var imageBuffer = new MemoryStream();
            imageStream.CopyTo(imageBuffer);

            context.Fotos.Add(new Foto
            {
                VendedorId = vendedorId,
                NomeArquivo = fileName,
                TipoArquivo = "image/jpeg",
                ConteudoArquivo = imageBuffer.ToArray()
            });
        }
    }
}
