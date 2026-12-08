import { ChangeDetectionStrategy, Component, computed, inject, OnInit, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { AvisoComponent, ExportacaoComponent, Formato } from './controles.component';
import type { Confirmacao } from './controles.component';
import { exportTable } from './exportacoes.js';
import { lerValorVenda } from './valor-venda';
import { CONFIGURACAO_VENDAS, ResultadoVenda, Venda, VendasApi, Vendedor } from './vendas-api';

type CampoOrdenacao = 'dtInclusao' | 'vendedorNome' | 'descricao' | 'valor';
type Editor = { tipo: 'nova' } | { tipo: 'editar' | 'excluir'; venda: Venda };

function buscaNormalizada(texto: string): string {
  return texto.normalize('NFD').replace(/\p{Diacritic}/gu, '').toLocaleLowerCase('pt-BR').trim();
}

function dataVenda(venda: Venda): string {
  return venda.dtInclusao.slice(0, 10);
}

function mensagem(erro: unknown, fallback: string): string {
  return erro instanceof Error ? erro.message : fallback;
}

@Component({
  selector: 'app-vendas',
  imports: [AvisoComponent, ReactiveFormsModule, ExportacaoComponent],
  templateUrl: './vendas.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class VendasComponent implements OnInit {
  protected readonly config = inject(CONFIGURACAO_VENDAS);
  private readonly api = inject(VendasApi);
  private readonly fb = inject(NonNullableFormBuilder);
  private sessaoEditor = 0;
  private readonly moeda = new Intl.NumberFormat('pt-BR', { style: 'currency', currency: 'BRL' });

  protected readonly vendas = signal<Venda[] | null>(null);
  protected readonly carregando = signal(true);
  protected readonly falha = signal('');
  protected readonly aviso = signal<Confirmacao | { mensagem: string; tipo: 'erro' } | null>(null);
  protected readonly ano = signal(this.anoInicial());
  protected readonly vendedor = signal('');
  protected readonly busca = signal('');
  protected readonly pagina = signal(0);
  protected readonly porPagina = signal(10);
  protected readonly ordem = signal<{ campo: CampoOrdenacao; crescente: boolean }>({
    campo: 'dtInclusao', crescente: false,
  });
  protected readonly editor = signal<Editor | null>(null);
  protected readonly vendedoresAtivos = signal<Vendedor[] | null>(null);
  protected readonly erroEditor = signal('');
  protected readonly salvando = signal(false);
  protected readonly formulario = this.fb.group({
    vendedorId: ['', Validators.required],
    descricao: ['', Validators.required],
    valor: ['', Validators.required],
    data: ['', Validators.required],
  });

  protected readonly anos = computed(() =>
    [...new Set([...(this.vendas() ?? []).map(venda => dataVenda(venda).slice(0, 4)), this.ano()].filter(Boolean))]
      .sort((a, b) => b.localeCompare(a)),
  );
  protected readonly vendedores = computed(() =>
    [...new Map((this.vendas() ?? []).map(venda => [String(venda.vendedorId), venda.vendedorNome]))]
      .sort((a, b) => a[1].localeCompare(b[1], 'pt-BR')),
  );
  protected readonly filtradas = computed(() => {
    const termo = buscaNormalizada(this.busca());
    const { campo, crescente } = this.ordem();
    return (this.vendas() ?? []).filter(venda =>
      (!this.ano() || dataVenda(venda).startsWith(this.ano())) &&
      (!this.vendedor() || String(venda.vendedorId) === this.vendedor()) &&
      buscaNormalizada(venda.descricao + ' ' + venda.vendedorNome).includes(termo),
    ).sort((a, b) => {
      const comparacao = typeof a[campo] === 'number'
        ? Number(a[campo]) - Number(b[campo])
        : String(a[campo]).localeCompare(String(b[campo]), 'pt-BR');
      return comparacao ? (crescente ? comparacao : -comparacao) : b.id - a.id;
    });
  });
  protected readonly total = computed(() =>
    this.filtradas().reduce((soma, venda) => soma + Math.round(venda.valor * 100), 0) / 100,
  );
  protected readonly paginas = computed(() => Math.max(1, Math.ceil(this.filtradas().length / this.porPagina())));
  protected readonly paginaAtual = computed(() => Math.min(this.pagina(), this.paginas() - 1));
  protected readonly visiveis = computed(() => {
    const inicio = this.paginaAtual() * this.porPagina();
    return this.filtradas().slice(inicio, inicio + this.porPagina());
  });
  protected readonly painel = computed(() => this.linkComAno(this.config.painel));
  protected readonly colunas: ReadonlyArray<{ campo: CampoOrdenacao; rotulo: string }> = [
    { campo: 'dtInclusao', rotulo: 'Data' }, { campo: 'vendedorNome', rotulo: 'Vendedor' },
    { campo: 'descricao', rotulo: 'Descrição' }, { campo: 'valor', rotulo: 'Valor' },
  ];

  ngOnInit(): void {
    void this.carregar();
  }

  protected async carregar(): Promise<void> {
    this.carregando.set(true);
    this.falha.set('');
    try {
      const vendas = await this.api.listar();
      if (!Array.isArray(vendas)) throw new Error('A lista de vendas chegou em um formato inesperado.');
      this.vendas.set(vendas);
    } catch (erro) {
      this.falha.set(mensagem(erro, 'Não foi possível carregar as vendas.'));
    } finally {
      this.carregando.set(false);
    }
  }

  protected async exportar(formato: Formato) {
    try {
      await exportTable(formato, {
        columns: ['Data', 'Vendedor', 'Grupo', 'Descrição', 'Valor'],
        rows: this.filtradas().map(v => [v.dtInclusaoStr, v.vendedorNome, v.grupoVendedor ?? '', v.descricao, v.valor]),
        title: 'Vendas', sheetName: 'Vendas', fileName: 'vendas', dependencyUrl: this.config.exportacoes,
      });
    } catch (erro) {
      this.aviso.set({ mensagem: mensagem(erro, 'Não foi possível exportar as vendas.'), tipo: 'erro' });
    }
  }

  protected formatar(valor: number): string {
    return this.moeda.format(valor);
  }

  protected ordenar(campo: CampoOrdenacao): void {
    this.pagina.set(0);
    this.ordem.update(atual => ({ campo, crescente: atual.campo === campo ? !atual.crescente : campo === 'vendedorNome' }));
  }

  protected mudarAno(ano: string): void {
    this.ano.set(ano);
    this.pagina.set(0);
    history.replaceState(history.state, '', this.linkComAno(window.location.pathname + window.location.search));
  }

  protected mudarVendedor(vendedor: string): void {
    this.vendedor.set(vendedor);
    this.pagina.set(0);
  }

  protected mudarBusca(busca: string): void {
    this.busca.set(busca);
    this.pagina.set(0);
  }

  protected mudarTamanho(tamanho: string): void {
    this.porPagina.set(Number(tamanho));
    this.pagina.set(0);
  }

  protected async abrir(dialogo: HTMLDialogElement, editor: Editor): Promise<void> {
    if (!this.config.administrador || dialogo.open) return;
    const sessao = ++this.sessaoEditor;
    this.editor.set(editor);
    this.erroEditor.set('');
    this.vendedoresAtivos.set(null);
    const venda = editor.tipo === 'nova' ? null : editor.venda;
    this.formulario.reset({
      vendedorId: venda ? String(venda.vendedorId) : '',
      descricao: venda?.descricao ?? '',
      valor: venda ? venda.valor.toFixed(2).replace('.', ',') : '',
      data: venda ? dataVenda(venda) : this.config.hoje,
    });
    dialogo.showModal();
    if (editor.tipo === 'excluir') return;
    try {
      const vendedores = await this.api.listarVendedores();
      if (sessao === this.sessaoEditor) {
        this.vendedoresAtivos.set(vendedores);
        if (venda && !vendedores.some(vendedor => vendedor.id === venda.vendedorId)) {
          this.erroEditor.set('Não é possível editar uma venda de vendedor inativo ou indisponível.');
        }
      }
    } catch (erro) {
      if (sessao === this.sessaoEditor) {
        this.erroEditor.set(mensagem(erro, 'Não foi possível carregar os vendedores ativos.'));
      }
    }
  }

  protected cancelar(evento: Event, dialogo: HTMLDialogElement): void {
    evento.preventDefault();
    if (!this.salvando()) this.fechar(dialogo);
  }

  protected async confirmar(dialogo: HTMLDialogElement): Promise<void> {
    const editor = this.editor();
    if (!editor || this.salvando()) return;
    this.erroEditor.set('');

    if (editor.tipo === 'excluir') {
      await this.executar(dialogo, () => this.api.excluir(editor.venda.id), { mensagem: 'Venda excluída com sucesso.', tipo: 'exclusao' });
      return;
    }

    const { vendedorId, descricao, valor, data } = this.formulario.getRawValue();
    const numeroVendedor = Number(vendedorId);
    const quantia = lerValorVenda(valor);
    if (!this.vendedoresAtivos()?.some(vendedor => vendedor.id === numeroVendedor)) {
      this.erroEditor.set('Selecione um vendedor ativo.');
      return;
    }
    if (!descricao.trim()) {
      this.erroEditor.set('Informe a descrição da venda.');
      return;
    }
    if (quantia < 0.01 || !Number.isSafeInteger(Math.round(quantia * 100))) {
      this.erroEditor.set('Informe um valor a partir de R$ 0,01, com até duas casas decimais.');
      return;
    }
    if (!/^\d{4}-\d{2}-\d{2}$/.test(data) || data > this.config.hoje) {
      this.erroEditor.set('Informe uma data de venda válida, sem usar uma data futura.');
      return;
    }
    const criando = editor.tipo === 'nova';
    await this.executar(dialogo, () => this.api.salvar({
      id: criando ? undefined : editor.venda.id,
      vendedorId: numeroVendedor,
      descricao: descricao.trim(),
      valor: quantia,
      dtInclusao: data + 'T12:00:00',
    }), criando
      ? { mensagem: 'Venda cadastrada com sucesso.', tipo: 'sucesso' }
      : { mensagem: 'Venda atualizada com sucesso.', tipo: 'edicao' }, data.slice(0, 4));
  }

  private async executar(
    dialogo: HTMLDialogElement, operacao: () => Promise<ResultadoVenda>, confirmacao: Confirmacao, ano?: string,
  ): Promise<void> {
    this.salvando.set(true);
    try {
      const resultado = await operacao();
      if (Array.isArray(resultado)) {
        this.vendas.set(resultado);
        this.aviso.set(confirmacao);
      } else {
        this.aviso.set({ mensagem: resultado.message, tipo: 'erro' });
        void this.carregar();
      }
      if (ano && this.ano()) this.mudarAno(ano);
      this.pagina.set(0);
      this.fechar(dialogo);
    } catch (erro) {
      this.erroEditor.set(mensagem(erro, 'Não foi possível confirmar a alteração.'));
    } finally {
      this.salvando.set(false);
    }
  }

  private fechar(dialogo: HTMLDialogElement): void {
    dialogo.close();
    this.editor.set(null);
    this.sessaoEditor++;
  }

  private anoInicial(): string {
    const ano = new URLSearchParams(window.location.search).get('ano') ?? '';
    return /^[1-9]\d{3}$/.test(ano) ? ano : '';
  }

  private linkComAno(caminho: string): string {
    const url = new URL(caminho, window.location.origin);
    if (this.ano()) url.searchParams.set('ano', this.ano());
    else url.searchParams.delete('ano');
    return url.pathname + url.search;
  }
}
