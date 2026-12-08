import { Component, ElementRef, DestroyRef, computed, inject, signal } from '@angular/core';
import { AvisoComponent, DialogoComponent, ExportacaoComponent, Formato, PaginacaoComponent } from './controles.component';
import type { Confirmacao } from './controles.component';
import { exportTable } from './exportacoes.js';
import { consultar, mensagem, moeda, rota, token } from './interface';

type Meta = { ano: number; valor: number; percentualExterno?: number | null; versao: string };
type Rateio = { vendedores: { vendedor: { id: number; nome: string; externo: boolean }; centavos: number }[] };
type Coluna = 'ano' | 'valor';
const moedaInteira = new Intl.NumberFormat('pt-BR', { style: 'currency', currency: 'BRL', maximumFractionDigits: 0 });

@Component({
  selector: 'app-metas',
  imports: [AvisoComponent, DialogoComponent, ExportacaoComponent, PaginacaoComponent],
  templateUrl: './metas.component.html',
})
export class MetasComponent {
  protected readonly rotas = inject(ElementRef<HTMLElement>).nativeElement.dataset;
  protected readonly admin = this.rotas['administrador'] === 'true';
  protected readonly moeda = moeda;
  protected readonly moedaInteira = moedaInteira;
  protected readonly anoInicial = Number(new URLSearchParams(location.search).get('ano'));
  protected readonly metas = signal<Meta[]>([]);
  protected readonly busca = signal('');
  protected readonly pagina = signal(0);
  protected readonly tamanho = signal(7);
  protected readonly coluna = signal<Coluna>('ano');
  protected readonly ordem = signal(-1);
  protected readonly carregando = signal(true);
  protected readonly erro = signal('');
  protected readonly aviso = signal<Confirmacao | null>(null);
  protected readonly erroExportacao = signal('');
  protected readonly aberto = signal(false);
  protected readonly editando = signal(false);
  protected readonly ano = signal('');
  protected readonly valor = signal('');
  protected readonly acrescimo = signal('0');
  protected readonly ocupado = signal(false);
  protected readonly erroFormulario = signal('');
  protected readonly previa = signal<Rateio | null>(null);
  protected readonly calculando = signal(false);
  protected readonly grupos = computed(() => [false, true].map(externo => {
    const pessoas = this.previa()?.vendedores.filter(item => item.vendedor.externo === externo) ?? [];
    return { nome: externo ? 'Externos' : 'Internos', pessoas: pessoas.length, total: pessoas.reduce((a, b) => a + b.centavos, 0) };
  }));
  protected readonly linhas = computed(() => this.metas().filter(meta => String(meta.ano).includes(this.busca().trim()))
    .sort((a, b) => (a[this.coluna()] - b[this.coluna()]) * this.ordem()));
  protected readonly paginas = computed(() => Math.ceil(this.linhas().length / this.tamanho()));
  protected readonly visiveis = computed(() => this.linhas().slice(this.pagina() * this.tamanho(), (this.pagina() + 1) * this.tamanho()));
  private requisicao?: AbortController;
  private atraso?: number;
  private versao?: string;

  constructor() {
    inject(DestroyRef).onDestroy(() => this.cancelarPrevia());
    void this.carregar(true);
  }

  protected async carregar(abrirMeta = false) {
    this.carregando.set(true);
    this.erro.set('');
    try {
      this.metas.set(await consultar<Meta[]>(this.rotas['urlListar']!, { login: this.rotas['urlLogin'] }));
      if (abrirMeta && this.admin && this.anoInicial >= 1000 && this.anoInicial <= 9998)
        this.abrir(this.metas().find(meta => meta.ano === this.anoInicial), this.anoInicial);
    } catch (erro) {
      this.erro.set(mensagem(erro, 'Não foi possível carregar as metas.'));
    } finally { this.carregando.set(false); }
  }

  protected painel(ano: number) { return rota(this.rotas['urlPainel']!, { ano }); }

  protected ordenar(coluna: Coluna) {
    this.ordem.set(this.coluna() === coluna ? -this.ordem() : 1);
    this.coluna.set(coluna);
    this.pagina.set(0);
  }

  protected abrir(meta?: Meta, ano?: number) {
    if (!this.admin) return;
    this.editando.set(!!meta);
    this.versao = meta?.versao;
    this.ano.set(String(meta?.ano ?? ano ?? ''));
    this.valor.set(String(meta?.valor ?? ''));
    this.acrescimo.set(String(meta?.percentualExterno ?? 0));
    this.aberto.set(true);
    this.atualizarPrevia();
  }

  protected fechar() {
    this.cancelarPrevia();
    this.aberto.set(false);
  }

  private cancelarPrevia() {
    this.requisicao?.abort();
    clearTimeout(this.atraso);
  }

  private get pedido() {
    const ano = Number(this.ano());
    const valor = Number(this.valor());
    const percentualExterno = this.acrescimo() === '' ? NaN : Number(this.acrescimo());
    const valido = Number.isInteger(ano) && ano >= 1000 && ano <= 9998 &&
      Number.isInteger(valor) && valor > 0 && valor <= 2147483647 &&
      percentualExterno >= 0 && percentualExterno <= 1000 &&
      Number(percentualExterno.toFixed(2)) === percentualExterno;
    return { ano, valido, corpo: { valor, percentualExterno, editar: this.editando(), versao: this.versao } };
  }

  protected atualizarPrevia() {
    this.cancelarPrevia();
    this.previa.set(null);
    this.erroFormulario.set('');
    const { ano, corpo, valido } = this.pedido;
    this.calculando.set(valido);
    if (!valido) return;
    const controle = new AbortController();
    this.requisicao = controle;
    this.atraso = window.setTimeout(async () => {
      try {
        const resultado = await this.enviar('urlPrevia', 'POST', ano, corpo, controle.signal);
        if (!controle.signal.aborted) this.previa.set(resultado);
      } catch (erro) {
        if (!controle.signal.aborted) this.erroFormulario.set(mensagem(erro, 'Não foi possível simular o rateio.'));
      } finally {
        if (!controle.signal.aborted) this.calculando.set(false);
      }
    }, 240);
  }

  protected async salvar(evento: SubmitEvent) {
    evento.preventDefault();
    const { ano, corpo, valido } = this.pedido;
    if (!valido || this.ocupado() || !this.previa()) return;
    this.ocupado.set(true);
    try {
      await this.enviar('urlRateio', 'PUT', ano, corpo);
      this.aviso.set(this.editando()
        ? { mensagem: 'Meta e rateio atualizados.', tipo: 'edicao' }
        : { mensagem: 'Meta e rateio cadastrados.', tipo: 'sucesso' });
      this.fechar();
      await this.carregar();
    } catch (erro) {
      this.erroFormulario.set(mensagem(erro, 'Não foi possível salvar a meta.'));
    } finally { this.ocupado.set(false); }
  }

  private enviar(caminho: string, method: string, ano: number, corpo: object, signal?: AbortSignal) {
    const destino = this.rotas[caminho]!.replace('/1000/', '/' + ano + '/');
    return consultar<Rateio>(destino, { method, signal, login: this.rotas['urlLogin'], token: token('metas-token'),
      body: JSON.stringify(corpo), headers: { 'Content-Type': 'application/json' } });
  }

  protected async exportar(formato: Formato) {
    this.erroExportacao.set('');
    try {
      await exportTable(formato, {
        columns: ['Ano', 'Meta anual', 'Acréscimo para externos'], rows: this.linhas().map(m => [m.ano, m.valor, m.percentualExterno ?? '—']),
        title: 'Metas anuais', sheetName: 'Metas', fileName: 'metas', dependencyUrl: this.rotas['urlExportacoes'] ?? '',
      });
    } catch (erro) { this.erroExportacao.set(mensagem(erro, 'Não foi possível exportar as metas.')); }
  }
}
