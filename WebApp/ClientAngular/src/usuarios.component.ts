import { Component, ElementRef, computed, inject, signal } from '@angular/core';
import { AvisoComponent, DialogoComponent, ExportacaoComponent, Formato, PaginacaoComponent } from './controles.component';
import { exportTable } from './exportacoes.js';
import { dados, mensagem, termo, token } from './interface';

type Conta = { id: string; email: string; perfil: string; confirmado: boolean };
type Coluna = keyof Omit<Conta, 'id'>;

@Component({
  selector: 'app-usuarios',
  imports: [AvisoComponent, DialogoComponent, ExportacaoComponent, PaginacaoComponent],
  templateUrl: './usuarios.component.html',
})
export class UsuariosComponent {
  protected readonly rotas = inject(ElementRef<HTMLElement>).nativeElement.dataset;
  protected readonly contas = dados<Conta[]>(inject(ElementRef<HTMLElement>).nativeElement, 'contas', []);
  protected readonly csrf = token('usuarios-token');
  protected readonly busca = signal('');
  protected readonly perfil = signal('');
  protected readonly pagina = signal(0);
  protected readonly tamanho = signal(7);
  protected readonly coluna = signal<Coluna>('email');
  protected readonly ordem = signal(1);
  protected readonly conta = signal<Conta | null>(null);
  protected readonly novoPerfil = signal('');
  protected readonly ocupado = signal(false);
  protected readonly exportando = signal(false);
  protected readonly erroExportacao = signal('');
  protected readonly linhas = computed(() => {
    const busca = termo(this.busca());
    const perfil = this.perfil();
    const coluna = this.coluna();
    const ordem = this.ordem();
    return this.contas.filter(conta => (!perfil || conta.perfil === perfil) && termo(conta.email).includes(busca))
      .sort((a, b) => String(a[coluna]).localeCompare(String(b[coluna]), 'pt-BR') * ordem);
  });
  protected readonly paginas = computed(() => Math.ceil(this.linhas().length / this.tamanho()));
  protected readonly visiveis = computed(() => this.linhas().slice(this.pagina() * this.tamanho(), (this.pagina() + 1) * this.tamanho()));

  protected ordenar(coluna: Coluna) {
    this.ordem.set(this.coluna() === coluna ? -this.ordem() : 1);
    this.coluna.set(coluna);
    this.pagina.set(0);
  }

  protected abrir(conta: Conta) {
    this.novoPerfil.set(conta.perfil);
    this.conta.set(conta);
  }

  protected async exportar(formato: Formato) {
    if (!this.linhas().length || this.exportando()) return;
    this.exportando.set(true);
    this.erroExportacao.set('');
    try {
      await exportTable(formato, {
        columns: ['E-mail', 'Confirmação', 'Perfil'],
        rows: this.linhas().map(conta => [conta.email, conta.confirmado ? 'Confirmado' : 'Pendente', conta.perfil]),
        title: 'Usuários e perfis', sheetName: 'Usuários', fileName: 'usuarios', dependencyUrl: this.rotas['urlExportacoes'] ?? '',
      });
    } catch (erro) {
      this.erroExportacao.set(mensagem(erro, 'Não foi possível exportar os usuários.'));
    } finally {
      this.exportando.set(false);
    }
  }
}
