export const moeda = new Intl.NumberFormat('pt-BR', { style: 'currency', currency: 'BRL' });
export const percentual = new Intl.NumberFormat('pt-BR', { style: 'percent', maximumFractionDigits: 1 });

export function dados<T>(host: HTMLElement, chave: string, padrao: T): T {
  const texto = host.dataset[chave];
  return texto ? JSON.parse(texto) as T : padrao;
}

export function termo(texto: string) {
  return texto.normalize('NFD').replace(/\p{Diacritic}/gu, '').toLowerCase().trim();
}

export function grupo(vinculo: string | null | undefined) {
  return vinculo === 'Contratado' ? 'Interno' : vinculo ?? '';
}

export function rota(caminho: string, parametros: Record<string, string | number | boolean | null | undefined> = {}) {
  const url = new URL(caminho || location.pathname, location.origin);
  if (url.origin !== location.origin) throw new Error('Endereço inválido.');
  for (const [chave, valor] of Object.entries(parametros)) {
    if (valor !== null && valor !== undefined) url.searchParams.set(chave, String(valor));
  }
  return url.pathname + url.search;
}

export function token(id: string) {
  return document.querySelector<HTMLInputElement>('#' + id + ' input[name="__RequestVerificationToken"]')?.value ?? '';
}

export function mensagem(erro: unknown, padrao: string) {
  return erro instanceof Error ? erro.message : padrao;
}

export async function consultar<T>(url: string, opcoes: RequestInit & { token?: string; login?: string } = {}): Promise<T> {
  const { token: csrf, login, headers, ...pedido } = opcoes;
  const cabecalhos = new Headers(headers);
  cabecalhos.set('Accept', 'application/json');
  cabecalhos.set('X-Requested-With', 'XMLHttpRequest');
  if (csrf) cabecalhos.set('RequestVerificationToken', csrf);
  const resposta = await fetch(rota(url), { cache: 'no-store', ...pedido, headers: cabecalhos });
  if ((resposta.redirected || resposta.status === 401) && login) {
    location.assign(rota(login, { returnUrl: location.pathname + location.search }));
    throw new Error('Entre no sistema novamente.');
  }
  const corpo = await resposta.text();
  let conteudo: unknown = null;
  if (corpo) {
    try { conteudo = JSON.parse(corpo); } catch { conteudo = corpo; }
  }
  if (!resposta.ok) {
    const erro = conteudo as { message?: string; detail?: string; title?: string } | null;
    throw new Error(erro?.message || erro?.detail || erro?.title ||
      (typeof conteudo === 'string' && !conteudo.includes('<') ? conteudo : 'Não foi possível concluir a solicitação.'));
  }
  return conteudo as T;
}

export function formulario(form: HTMLFormElement) {
  const valores = new URLSearchParams();
  for (const [chave, valor] of new FormData(form)) {
    if (typeof valor === 'string') valores.append(chave, valor);
  }
  return valores;
}
