import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { inject, Injectable, InjectionToken } from '@angular/core';
import { firstValueFrom, Observable } from 'rxjs';

export interface Venda {
  id: number;
  descricao: string;
  valor: number;
  vendedorId: number;
  vendedorNome: string;
  grupoVendedor?: string | null;
  dtInclusao: string;
  dtInclusaoStr: string;
}

export interface Vendedor {
  id: number;
  nomeCompleto: string;
}

export interface VendaInput {
  id?: number;
  vendedorId: number;
  descricao: string;
  valor: number;
  dtInclusao: string;
}

export type ResultadoVenda = Venda[] | { operacaoConcluida: true; message: string };

export type ConfiguracaoVendas = {
  dados: string;
  vendedores: string;
  criar: string;
  editar: string;
  excluir: string;
  painel: string;
  classico: string;
  voltarPadrao: boolean;
  exportacoes: string;
  login: string;
  hoje: string;
  administrador: boolean;
  token: string;
};

export const CONFIGURACAO_VENDAS = new InjectionToken<ConfiguracaoVendas>('Configuração de Vendas');

export function lerConfiguracao(host: HTMLElement): ConfiguracaoVendas {
  function rota(chave: string): string {
    const valor = host.dataset[chave];
    const url = new URL(valor ?? '', window.location.href);
    if (!valor || url.origin !== window.location.origin) {
      throw new Error('Uma rota de Vendas não está configurada.');
    }
    return url.pathname + url.search;
  }

  return {
    dados: rota('urlDados'),
    vendedores: rota('urlVendedores'),
    criar: rota('urlCriar'),
    editar: rota('urlEditar'),
    excluir: rota('urlExcluir'),
    painel: rota('urlPainel'),
    classico: rota('urlClassico'),
    voltarPadrao: host.dataset['classico'] === 'true',
    exportacoes: rota('urlExportacoes'),
    login: rota('urlLogin'),
    hoje: host.dataset['hoje'] ?? '',
    administrador: host.dataset['administrador'] === 'true',
    token: document.querySelector<HTMLInputElement>(
      '#vendas-angular-token input[name="__RequestVerificationToken"]',
    )?.value ?? '',
  };
}

@Injectable({ providedIn: 'root' })
export class VendasApi {
  private readonly http = inject(HttpClient);
  private readonly config = inject(CONFIGURACAO_VENDAS);
  private readonly headers = { Accept: 'application/json', 'X-Requested-With': 'XMLHttpRequest' };

  listar(): Promise<Venda[]> {
    return this.requisitar(this.http.get<Venda[]>(this.config.dados, { headers: this.headers }));
  }

  listarVendedores(): Promise<Vendedor[]> {
    return this.requisitar(this.http.get<Vendedor[]>(this.config.vendedores, { headers: this.headers }));
  }

  salvar(input: VendaInput): Promise<ResultadoVenda> {
    const metodo = input.id === undefined ? 'POST' : 'PUT';
    const url = input.id === undefined ? this.config.criar : this.config.editar;
    return this.alterar(metodo, url, input);
  }

  excluir(id: number): Promise<ResultadoVenda> {
    const url = new URL(this.config.excluir, window.location.origin);
    url.searchParams.set('id', String(id));
    return this.alterar('DELETE', url.pathname + url.search);
  }

  private alterar(metodo: string, url: string, body?: VendaInput): Promise<ResultadoVenda> {
    if (!this.config.administrador || !this.config.token) {
      return Promise.reject(new Error('Seu perfil não tem permissão para alterar vendas.'));
    }

    return this.requisitar(this.http.request<ResultadoVenda>(metodo, url, {
      body, headers: { ...this.headers, RequestVerificationToken: this.config.token },
    }));
  }

  private async requisitar<T>(requisicao: Observable<T>): Promise<T> {
    try {
      return await firstValueFrom(requisicao);
    } catch (erro) {
      if (erro instanceof HttpErrorResponse) {
        const login = new URL(this.config.login, window.location.origin);
        if (erro.status === 401 || (erro.url && new URL(erro.url, window.location.origin).pathname === login.pathname)) {
          login.searchParams.set('returnUrl', window.location.pathname + window.location.search);
          window.location.assign(login);
          throw new Error('Entre novamente para continuar.');
        }
        if (erro.status === 403) throw new Error('Seu perfil não tem permissão para alterar vendas.');
        if (typeof erro.error?.message === 'string') throw new Error(erro.error.message);
      }
      throw new Error('Não foi possível concluir a solicitação. Confira a lista antes de tentar novamente.');
    }
  }
}
