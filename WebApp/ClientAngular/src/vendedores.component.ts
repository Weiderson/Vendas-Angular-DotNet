import { Component, ElementRef, DestroyRef, computed, inject, signal } from '@angular/core';
import { AvisoComponent, DialogoComponent, PaginacaoComponent, ExportacaoComponent, Formato } from './controles.component';
import type { Confirmacao } from './controles.component';
import { exportTable } from './exportacoes.js';
import { consultar, formulario, grupo, mensagem, rota, termo, token } from './interface';

type Vendedor = {
  id: number; nomeCompleto: string; documentoTipo: string; documentoNumero: string;
  telefone: string; email: string; relacionamento: string; situacao: string;
  dtInclusao?: string; dtExclusao?: string; fotoCadastrada?: boolean;
};
type Foto = { fotoId: number | null; imagem: string | null };
type Tela = 'detalhes' | 'editar' | 'foto' | 'excluir';

@Component({
  selector: 'app-vendedores',
  imports: [AvisoComponent, DialogoComponent, PaginacaoComponent, ExportacaoComponent],
  templateUrl: './vendedores.component.html',
})
export class VendedoresComponent {
  protected readonly rotas = inject(ElementRef<HTMLElement>).nativeElement.dataset;
  protected readonly admin = this.rotas['administrador'] === 'true';
  protected readonly grupo = grupo;
  protected readonly campos = [
    { nome: 'nomeCompleto', rotulo: 'Nome completo', max: 200, tipo: 'text' },
    { nome: 'documentoTipo', rotulo: 'Tipo de documento', max: 100, tipo: 'text' },
    { nome: 'documentoNumero', rotulo: 'Número do documento', max: 100, tipo: 'text' },
    { nome: 'telefone', rotulo: 'Telefone', max: 50, tipo: 'tel' },
    { nome: 'email', rotulo: 'E-mail', max: 100, tipo: 'email' },
  ] as const;
  protected readonly vendedores = signal<Vendedor[]>([]);
  protected readonly busca = signal('');
  protected readonly situacao = signal('');
  protected readonly pagina = signal(0);
  protected readonly tamanho = signal(15);
  protected readonly carregando = signal(true);
  protected readonly erro = signal('');
  protected readonly aviso = signal<Confirmacao | null>(null);
  protected readonly erroExportacao = signal('');
  protected readonly tela = signal<Tela | null>(null);
  protected readonly selecionado = signal<Vendedor | null>(null);
  protected readonly foto = signal<Foto | null>(null);
  protected readonly arquivo = signal<File | null>(null);
  protected readonly previa = signal('');
  protected readonly confirmarRemocao = signal(false);
  protected readonly erroDialogo = signal('');
  protected readonly ocupado = signal(false);

  protected readonly linhas = computed(() => {
    const busca = termo(this.busca());
    return this.vendedores().filter(v => (!this.situacao() || this.situacao() === v.situacao)
      && [v.nomeCompleto, v.email, v.documentoNumero, grupo(v.relacionamento)].some(campo => termo(campo ?? '').includes(busca)));
  });
  protected readonly paginas = computed(() => Math.ceil(this.linhas().length / this.tamanho()));
  protected readonly visiveis = computed(() => this.linhas().slice(this.pagina() * this.tamanho(), (this.pagina() + 1) * this.tamanho()));
  protected readonly titulo = computed(() => {
    const vendedor = this.selecionado();
    switch (this.tela()) {
      case 'detalhes': return 'Detalhes do vendedor';
      case 'editar': return vendedor ? 'Editar vendedor' : 'Novo vendedor';
      case 'foto': return 'Foto do vendedor';
      case 'excluir': return 'Excluir vendedor';
      default: return '';
    }
  });
  private consultaFoto?: AbortController;

  constructor() {
    inject(DestroyRef).onDestroy(() => this.limparFoto());
    void this.carregar(true);
  }

  protected async carregar(abrirDetalhe = false) {
    this.carregando.set(true);
    this.erro.set('');
    try {
      this.vendedores.set(await this.pedir<Vendedor[]>('urlListar'));
      this.pagina.update(p => Math.min(p, Math.max(0, this.paginas() - 1)));
      if (abrirDetalhe) {
        const id = Number(this.rotas['detalhe']);
        const vendedor = this.vendedores().find(item => item.id === id);
        if (vendedor) this.abrir('detalhes', vendedor);
      }
    } catch (erro) { this.erro.set(mensagem(erro, 'Não foi possível carregar os vendedores.')); }
    finally { this.carregando.set(false); }
  }

  protected abrir(tela: Tela, vendedor: Vendedor | null = this.selecionado()) {
    if (tela !== 'detalhes' && !this.admin) return;
    this.limparFoto();
    this.erroDialogo.set('');
    this.selecionado.set(vendedor);
    this.tela.set(tela);
    if (vendedor && (tela === 'foto' || tela === 'detalhes')) void this.carregarFoto(vendedor, tela === 'detalhes');
  }

  protected fechar() {
    this.limparFoto();
    this.tela.set(null);
    this.selecionado.set(null);
  }

  private limparFoto() {
    this.consultaFoto?.abort();
    if (this.previa()) URL.revokeObjectURL(this.previa());
    this.previa.set('');
    this.foto.set(null);
    this.arquivo.set(null);
    this.confirmarRemocao.set(false);
  }

  private async carregarFoto(vendedor: Vendedor, cadastro: boolean) {
    const controle = new AbortController();
    this.consultaFoto = controle;
    try {
      if (cadastro) {
        const detalhe = await this.pedir<{ vendedor: Vendedor; imagem: string | null }>(
          'urlDetalhes', { signal: controle.signal }, { id: vendedor.id });
        if (controle.signal.aborted) return;
        this.selecionado.set(detalhe.vendedor);
        this.foto.set({ fotoId: null, imagem: detalhe.imagem });
      } else {
        const foto = await this.pedir<Foto>('urlFoto', { signal: controle.signal }, { vendedorId: vendedor.id });
        if (!controle.signal.aborted) this.foto.set(foto);
      }
    } catch (erro) {
      if (!controle.signal.aborted) this.erroDialogo.set(mensagem(erro, 'Não foi possível carregar a foto.'));
    }
  }

  protected escolherArquivo(arquivos: FileList | null) {
    this.erroDialogo.set('');
    if (this.previa()) URL.revokeObjectURL(this.previa());
    this.previa.set('');
    this.arquivo.set(null);
    const arquivo = arquivos?.item(0);
    if (!arquivo) return;
    if (!['image/jpeg', 'image/png'].includes(arquivo.type) || arquivo.size > 5 * 1024 * 1024) {
      this.erroDialogo.set('Selecione uma imagem PNG ou JPEG de até 5 MiB.');
      return;
    }
    this.arquivo.set(arquivo);
    this.previa.set(URL.createObjectURL(arquivo));
  }

  protected async salvarVendedor(evento: SubmitEvent) {
    evento.preventDefault();
    const body = formulario(evento.currentTarget as HTMLFormElement);
    for (const [chave, valor] of body) {
      if (!valor.trim()) { this.erroDialogo.set('Preencha todos os campos.'); return; }
      body.set(chave, valor.trim());
    }
    const vendedor = this.selecionado();
    if (vendedor) body.set('id', String(vendedor.id));
    await this.executar(() => this.pedir(vendedor ? 'urlEditar' : 'urlCriar', { method: vendedor ? 'PUT' : 'POST', body }),
      vendedor ? { mensagem: 'Vendedor atualizado.', tipo: 'edicao' } : { mensagem: 'Vendedor cadastrado.', tipo: 'sucesso' });
  }

  protected async excluirVendedor() {
    const vendedor = this.selecionado();
    if (vendedor) await this.executar(() => this.pedir('urlExcluir', { method: 'DELETE' }, { id: vendedor.id }),
      { mensagem: 'Vendedor excluído.', tipo: 'exclusao' });
  }

  protected async salvarFoto() {
    const vendedor = this.selecionado();
    const arquivo = this.arquivo();
    if (!vendedor || !arquivo) return;
    const body = new FormData();
    body.set('file', arquivo);
    body.set('vendedorId', String(vendedor.id));
    const fotoId = this.foto()?.fotoId;
    if (fotoId) body.set('fotoId', String(fotoId));
    await this.executar(() => this.pedir('urlSalvarFoto', { method: 'POST', body }),
      fotoId ? { mensagem: 'Foto atualizada.', tipo: 'edicao' } : { mensagem: 'Foto cadastrada.', tipo: 'sucesso' });
  }

  protected async excluirFoto() {
    const fotoId = this.foto()?.fotoId;
    if (fotoId) await this.executar(() => this.pedir('urlExcluirFoto', { method: 'DELETE' }, { fotoId }),
      { mensagem: 'Foto excluída.', tipo: 'exclusao' });
  }

  private async executar(operacao: () => Promise<unknown>, confirmacao: Confirmacao) {
    if (!this.admin || this.ocupado()) return;
    this.ocupado.set(true);
    this.erroDialogo.set('');
    try {
      await operacao();
      this.aviso.set(confirmacao);
      this.fechar();
      await this.carregar();
    } catch (erro) {
      this.erroDialogo.set(mensagem(erro, 'Não foi possível concluir a operação.'));
    } finally { this.ocupado.set(false); }
  }

  protected async exportar(formato: Formato) {
    this.erroExportacao.set('');
    try {
      await exportTable(formato, {
        columns: ['ID', 'Nome', 'E-mail', 'Telefone', 'Grupo', 'Situação'],
        rows: this.linhas().map(v => [v.id, v.nomeCompleto, v.email, v.telefone, grupo(v.relacionamento), v.situacao]),
        title: 'Vendedores', sheetName: 'Vendedores', fileName: 'vendedores', dependencyUrl: this.rotas['urlExportacoes'] ?? '',
      });
    } catch (erro) { this.erroExportacao.set(mensagem(erro, 'Não foi possível exportar os vendedores.')); }
  }

  private pedir<T>(destino: string, opcoes: RequestInit = {}, parametros: Record<string, string | number> = {}) {
    return consultar<T>(rota(this.rotas[destino]!, parametros),
      { ...opcoes, login: this.rotas['urlLogin'], token: opcoes.method ? token('vendedores-token') : undefined });
  }
}
