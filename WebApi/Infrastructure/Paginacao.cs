using System.Linq.Expressions;

namespace WebApi.Infrastructure;

internal static class Paginacao
{
    public const string MensagemLimite = "Página solicitada excede o limite permitido.";

    public static bool TentarAplicar<T, TId>(
        IQueryable<T> consulta,
        int? pagina,
        int? tamanhoPagina,
        Expression<Func<T, TId>> ordenarPor,
        out IQueryable<T> resultado)
    {
        resultado = consulta;
        if (!pagina.HasValue && !tamanhoPagina.HasValue)
            return true;

        var paginaAtual = Math.Max(pagina ?? 1, 1);
        var tamanho = Math.Clamp(tamanhoPagina ?? 50, 1, 200);
        var deslocamento = ((long)paginaAtual - 1) * tamanho;
        if (deslocamento > int.MaxValue)
            return false;

        resultado = consulta.OrderBy(ordenarPor).Skip((int)deslocamento).Take(tamanho);
        return true;
    }
}
