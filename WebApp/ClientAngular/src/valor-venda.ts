export function lerValorVenda(entrada: string): number {
  const texto = entrada.trim().replace(/^R\$\s*/, "");
  const agrupado = /^\d{1,3}(?:\.\d{3})+(?:,\d{1,2})?$/.test(texto);
  if (!agrupado && !/^\d+(?:[.,]\d{1,2})?$/.test(texto)) return NaN;
  const semAgrupamento = agrupado ? texto.replace(/\./g, "") : texto;
  return Number(semAgrupamento.replace(",", "."));
}
