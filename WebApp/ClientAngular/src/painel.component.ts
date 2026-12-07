import { NgTemplateOutlet } from '@angular/common';
import { Component, ElementRef, DestroyRef, computed, inject, signal } from '@angular/core';
import { AvisoComponent, DialogoComponent, ExportacaoComponent, Formato, PaginacaoComponent } from './controles.component';
import { exportSellers } from './exportacoes.js';
import { consultar, grupo, mensagem, moeda, percentual, rota, termo, token } from './interface';

type Vendedor = { id: number; nomeCompleto: string; email?: string; relacionamento: string; valorTotal: number; metaIndividual: number; situacao: string; inativo: boolean };
type Venda = { id: number; data: string; descricao: string; valor: number };
type Detalhe = { nomeCompleto: string; situacao: string; ano: number; foto?: string; valorTotal: number; vendas: Venda[]; projecaoAnual: number; metaIndividual: number };
type Painel = {
  totalVendasAtivas: number; vendasInativosAno: number; projecao: number; anoSelecionado: number; anosComVendas: number[];
  vendedores: Vendedor[]; quantidadeVendedoresPlanejada: number; projecaoIndividual: number; projecaoIndividualOriginal: number;
  metasPorGrupo?: { grupo: string; meta: number; realizado: number }[];
};
type Coluna = 'nomeCompleto' | 'valorTotal' | 'metaIndividual' | 'situacao' | 'atingimento';
const parametros = new URLSearchParams(location.search);

@Component({
  selector: 'app-painel',
  imports: [AvisoComponent, NgTemplateOutlet, DialogoComponent, ExportacaoComponent, PaginacaoComponent],
  templateUrl: './painel.component.html',
})
export class PainelComponent {
  protected readonly rotas = inject(ElementRef<HTMLElement>).nativeElement.dataset;
  protected readonly demo = this.rotas['demonstracao'] === 'true';
  protected readonly admin = this.rotas['editarMeta'] === 'true';
  protected readonly moeda = moeda;
  protected readonly percentual = percentual;
  protected readonly grupo = grupo;
  protected readonly ano = signal<number | null>(parametros.get('ano') ? Number(parametros.get('ano')) : null);
  protected readonly inativos = signal(!this.demo && parametros.get('incluirInativos') === 'true');
  protected readonly painel = signal<Painel | null>(null);
  protected readonly carregando = signal(true);
  protected readonly erro = signal('');
  protected readonly aviso = signal('');
  protected readonly erroExportacao = signal('');
  protected readonly busca = signal('');
  protected readonly tamanho = signal(7);
  protected readonly pagina = signal(0);
  protected readonly coluna = signal<Coluna>('valorTotal');
  protected readonly ordem = signal(-1);
  protected readonly detalhe = signal<Detalhe | null>(null);
  protected readonly vendedorDetalhe = signal<Vendedor | null>(null);
  protected readonly vendedorStatus = signal<Vendedor | null>(null);
  protected readonly erroDialogo = signal('');
  protected readonly ocupado = signal(false);
  protected readonly exportando = signal(false);
  protected readonly anoVisivel = computed(() => this.painel()?.anoSelecionado ?? this.ano());
  protected readonly anos = computed(() => [...new Set([...(this.painel()?.anosComVendas ?? []), this.anoVisivel()])]
    .filter((val): val is number => val !== null && Number.isInteger(val)).sort((a, b) => b - a));
  protected readonly realizado = computed(() => (this.painel()?.totalVendasAtivas ?? 0) + (this.painel()?.vendasInativosAno ?? 0));
  protected readonly meta = computed(() => this.painel()?.projecao ?? 0);
  protected readonly ranking = computed(() => (this.painel()?.vendedores ?? []).filter(v => !v.inativo && v.valorTotal > 0)
    .sort((a, b) => b.valorTotal - a.valorTotal).slice(0, 3));
  protected readonly linhas = computed(() => {
    const pesquisa = termo(this.busca());
    const coluna = this.coluna();
    const ordem = this.ordem();
    return (this.painel()?.vendedores ?? []).filter(v => termo([v.nomeCompleto, v.email, grupo(v.relacionamento), v.situacao].join(' ')).includes(pesquisa))
      .sort((a, b) => {
        const x = coluna === 'atingimento' ? this.atingimento(a) : a[coluna];
        const y = coluna === 'atingimento' ? this.atingimento(b) : b[coluna];
        return (typeof x === 'number' && typeof y === 'number' ? x - y : String(x).localeCompare(String(y), 'pt-BR')) * ordem;
      });
  });
  protected readonly paginas = computed(() => Math.ceil(this.linhas().length / this.tamanho()));
  protected readonly visiveis = computed(() => this.linhas().slice(this.pagina() * this.tamanho(), (this.pagina() + 1) * this.tamanho()));
  private consulta?: AbortController;
  private consultaDetalhe?: AbortController;

  constructor() {
    const aoVoltar = () => { if (document.visibilityState === 'visible') void this.carregar(); };
    document.addEventListener('visibilitychange', aoVoltar);
    inject(DestroyRef).onDestroy(() => {
      document.removeEventListener('visibilitychange', aoVoltar);
      this.consulta?.abort();
      this.consultaDetalhe?.abort();
    });
    void this.carregar(true);
  }

  protected rotaAno(caminho?: string, comInativos = false) {
    return rota(caminho ?? location.pathname, { ano: this.anoVisivel(), incluirInativos: comInativos && this.inativos() ? true : null });
  }

  protected async carregar(abrirDetalhe = false) {
    this.consulta?.abort();
    const controle = new AbortController();
    this.consulta = controle;
    this.carregando.set(true);
    this.erro.set('');
    try {
      const url = rota(this.rotas['urlDados']!, { ano: this.ano(), incluirInativos: this.inativos() || null });
      const painel = await consultar<Painel>(url, { signal: controle.signal, login: this.demo ? undefined : this.rotas['urlLogin'] });
      if (controle.signal.aborted) return;
      this.painel.set(painel);
      this.pagina.update(p => Math.min(p, Math.max(0, this.paginas() - 1)));
      const novo = new URL(location.href);
      novo.searchParams.set('ano', String(painel.anoSelecionado));
      if (this.inativos()) novo.searchParams.set('incluirInativos', 'true');
      else novo.searchParams.delete('incluirInativos');
      history.replaceState(history.state, '', novo);
      if (abrirDetalhe) {
        const id = Number(this.rotas['detalhe']);
        const vendedor = painel.vendedores.find(v => v.id === id);
        if (id > 0) void this.abrirDetalhe(vendedor ?? { id, nomeCompleto: 'vendedor' } as Vendedor);
      }
    } catch (erro) {
      if (!controle.signal.aborted) this.erro.set(mensagem(erro, 'Não foi possível carregar o painel.'));
    } finally { if (!controle.signal.aborted) this.carregando.set(false); }
  }

  protected ordenar(coluna: Coluna) {
    this.ordem.set(this.coluna() === coluna ? -this.ordem() : 1);
    this.coluna.set(coluna);
    this.pagina.set(0);
  }

  protected atingimento(v: Vendedor) { return v.metaIndividual > 0 ? v.valorTotal / v.metaIndividual : 0; }

  protected limite(valor: number) { return Math.min(Math.max(valor, 0), 1); }

  protected async abrirDetalhe(vendedor: Vendedor) {
    this.fecharDetalhe();
    this.vendedorDetalhe.set(vendedor);
    this.erroDialogo.set('');
    const controle = new AbortController();
    this.consultaDetalhe = controle;
    try {
      const url = rota(this.rotas['urlDetalhes']!, { id: vendedor.id, ano: this.anoVisivel() });
      const detalhe = await consultar<Detalhe>(url, { signal: controle.signal, login: this.rotas['urlLogin'] });
      if (!controle.signal.aborted) this.detalhe.set(detalhe);
    } catch (erro) {
      if (!controle.signal.aborted) this.erroDialogo.set(mensagem(erro, 'Não foi possível carregar os detalhes das vendas.'));
    }
  }

  protected fecharDetalhe() {
    this.consultaDetalhe?.abort();
    this.vendedorDetalhe.set(null);
    this.detalhe.set(null);
  }

  protected abrirStatus(vendedor: Vendedor) {
    this.erroDialogo.set('');
    this.vendedorStatus.set(vendedor);
  }

  protected async alterarStatus(vendedor: Vendedor) {
    const ano = this.anoVisivel();
    if (!this.admin || !ano || this.ocupado()) return;
    const caminho = vendedor.inativo ? 'urlReativar' : 'urlDesativar';
    this.ocupado.set(true);
    this.erroDialogo.set('');
    try {
      const body = new URLSearchParams({ id: String(vendedor.id), ano: String(ano), incluirInativos: String(this.inativos()) });
      await consultar(this.rotas[caminho]!, { method: 'POST', body, token: token('painel-token'), login: this.rotas['urlLogin'] });
      this.vendedorStatus.set(null);
      this.aviso.set(vendedor.inativo ? 'Vendedor reativado.' : 'Vendedor inativado.');
      await this.carregar();
    } catch (erro) { this.erroDialogo.set(mensagem(erro, 'Não foi possível confirmar a mudança.')); }
    finally { this.ocupado.set(false); }
  }

  protected async exportar(formato: Formato) {
    const ano = this.anoVisivel();
    if (!ano || this.exportando()) return;
    this.erroExportacao.set('');
    this.exportando.set(true);
    try {
      await exportSellers(formato, this.linhas(), ano, moeda, this.rotas['urlExportacoes'] ?? '');
    } catch (erro) { this.erroExportacao.set(mensagem(erro, 'Não foi possível exportar a tabela.')); }
    finally { this.exportando.set(false); }
  }

  protected distancia(total: number, meta: number) { return Math.abs(total - meta); }
}
