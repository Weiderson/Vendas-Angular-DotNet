using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using WebApi.Application.ViewModel;
using WebApi.Controllers.v3;
using WebApi.Domain.Model;
using WebApi.Infrastructure;
using WebApi.infrastructure;
using SkiaSharp;

namespace Vendas.IntegrationTests.Unitarios;

public sealed class FotoTests : IDisposable
{
    private readonly SqliteConnection connection;
    private readonly SqliteContext db;

    public FotoTests()
    {
        connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        var options = new DbContextOptionsBuilder<SqliteContext>().UseSqlite(connection).Options;
        db = new SqliteContext(options);
        db.Database.EnsureCreated();
    }

    [Fact]
    public async Task DeveRejeitarArquivoQueNaoEImagem()
    {
        var vendedor = VendedorAtivo();
        db.Vendedores.Add(vendedor);
        await db.SaveChangesAsync();
        var controller = CriarController();

        var resultado = await controller.Upload(new FotoVM
        {
            VendedorId = vendedor.Id!.Value,
            File = CriarArquivo("texto.txt", "text/plain", "conteudo nao binario")
        });

        var erro = Assert.IsType<BadRequestObjectResult>(resultado);
        Assert.Contains("JPEG", Assert.IsType<string>(erro.Value));
    }

    [Fact]
    public async Task DeveRejeitarPngComAssinaturaMasEstruturaInvalida()
    {
        var vendedor = VendedorAtivo();
        db.Vendedores.Add(vendedor);
        await db.SaveChangesAsync();
        var controller = CriarController();
        var dados = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

        var resultado = await controller.Upload(new FotoVM
        {
            VendedorId = vendedor.Id!.Value,
            File = CriarArquivo("invalida.png", "image/png", dados)
        });

        Assert.IsType<BadRequestObjectResult>(resultado);
    }

    [Fact]
    public async Task DeveAceitarPngEstruturalmenteValido()
    {
        var vendedor = VendedorAtivo();
        db.Vendedores.Add(vendedor);
        await db.SaveChangesAsync();
        var controller = CriarController();
        var dados = CriarPngValido();

        var resultado = await controller.Upload(new FotoVM
        {
            VendedorId = vendedor.Id!.Value,
            File = CriarArquivo("valida.png", "image/png", dados)
        });

        Assert.IsType<OkResult>(resultado);
        var foto = Assert.Single(db.Fotos);
        using var decodificada = SKBitmap.Decode(foto.ConteudoArquivo);
        Assert.NotNull(decodificada);
        Assert.Equal(1, decodificada.Width);
        Assert.Equal(1, decodificada.Height);
    }

    [Fact]
    public async Task DeveRejeitarImagemComDimensoesExcessivas()
    {
        var vendedor = VendedorAtivo();
        db.Vendedores.Add(vendedor);
        await db.SaveChangesAsync();
        var controller = CriarController();
        using var bitmap = new SKBitmap(4097, 1);
        using var imagem = SKImage.FromBitmap(bitmap);
        using var data = imagem.Encode(SKEncodedImageFormat.Png, 100);

        var resultado = await controller.Upload(new FotoVM
        {
            VendedorId = vendedor.Id!.Value,
            File = CriarArquivo("grande.png", "image/png", data.ToArray())
        });

        Assert.IsType<BadRequestObjectResult>(resultado);
        Assert.Empty(db.Fotos);
    }

    private FotoController CriarController()
    {
        var controller = new FotoController(db, NullLogger<FotoController>.Instance);
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext()
        };
        return controller;
    }

    private static Vendedor VendedorAtivo() => new()
    {
        NomeCompleto = "Pessoa Foto",
        DocumentoTipo = "Outro",
        DocumentoNumero = "123",
        Telefone = "123",
        Relacionamento = "Cliente",
        Situacao = "Ativo",
        Email = "foto@example.invalid"
    };

    private static IFormFile CriarArquivo(string nome, string contentType, string conteudo)
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes(conteudo);
        return CriarArquivo(nome, contentType, bytes);
    }

    private static IFormFile CriarArquivo(string nome, string contentType, byte[] dados)
    {
        var stream = new MemoryStream(dados);
        return new FormFile(stream, 0, dados.Length, "File", nome)
        {
            Headers = new HeaderDictionary(),
            ContentType = contentType
        };
    }

    private static byte[] CriarPngValido()
    {
        using var bitmap = new SKBitmap(1, 1);
        using var imagem = SKImage.FromBitmap(bitmap);
        using var data = imagem.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    public void Dispose()
    {
        db.Dispose();
        connection.Dispose();
    }
}
