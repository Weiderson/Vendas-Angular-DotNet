import { Component, ElementRef, afterNextRender, effect, inject, input, output, signal, viewChild } from '@angular/core';

export type Confirmacao = { mensagem: string; tipo: 'sucesso' | 'edicao' | 'exclusao' };

@Component({
  selector: 'app-aviso',
  template: `
    @if (visivel()) {
      <div class="app-aviso" [attr.data-tipo]="tipo()">
        <i class="fa-solid" [class]="icones[tipo()]" aria-hidden="true"></i>
        <div class="app-aviso-mensagem" [attr.role]="tipo() === 'erro' ? 'alert' : 'status'">
          {{ mensagem() }}<ng-content />
        </div>
        <ng-content select="[acao-aviso]" />
        <button type="button" class="app-aviso-fechar" aria-label="Fechar aviso" (click)="fechar()">×</button>
      </div>
    }
  `,
})
export class AvisoComponent {
  readonly mensagem = input('');
  readonly tipo = input.required<Confirmacao['tipo'] | 'info' | 'aviso' | 'erro'>();
  readonly temporario = input(false);
  readonly fechado = output<void>();
  protected readonly visivel = signal(true);
  protected readonly icones = {
    sucesso: 'fa-circle-check',
    edicao: 'fa-pencil',
    exclusao: 'fa-trash',
    info: 'fa-circle-info',
    aviso: 'fa-triangle-exclamation',
    erro: 'fa-circle-exclamation',
  };

  constructor() {
    effect(limpar => {
      const mensagem = this.mensagem();
      this.visivel.set(true);
      if (this.temporario() && mensagem) {
        const timer = window.setTimeout(() => this.fechar(), 3250);
        limpar(() => window.clearTimeout(timer));
      }
    });
  }

  protected fechar(): void {
    if (!this.visivel()) return;
    this.visivel.set(false);
    this.fechado.emit();
  }
}

@Component({
  selector: 'app-dialogo',
  template: `
    <dialog #dialogo class="pd-dialog" (cancel)="cancelar($event)" aria-labelledby="titulo-dialogo">
      <header class="pd-dialog-header">
        <h2 id="titulo-dialogo">
          @if (icone()) { <i class="fa-solid pd-dialog-title-icon" [class]="icone()" aria-hidden="true"></i> }
          <span>{{ titulo() }}</span>
        </h2>
        <button class="btn-close pd-dialog-close" type="button" aria-label="Fechar" (click)="fechar.emit()" [disabled]="ocupado()"></button>
      </header>
      <ng-content />
    </dialog>
  `,
})
export class DialogoComponent {
  readonly titulo = input.required<string>();
  readonly icone = input('');
  readonly ocupado = input(false);
  readonly fechar = output<void>();
  private readonly dialogo = viewChild.required<ElementRef<HTMLDialogElement>>('dialogo');

  constructor() {
    afterNextRender(() => this.dialogo().nativeElement.showModal());
  }

  protected cancelar(evento: Event) {
    evento.preventDefault();
    if (!this.ocupado()) this.fechar.emit();
  }
}

@Component({
  selector: 'app-paginacao',
  template: `
    <div class="pd-pagination">
      <label>Por página
        <select [value]="tamanho()" (change)="tamanhoMudou.emit(+$any($event.target).value)">
          @for (opcao of opcoes(); track opcao) { <option [value]="opcao">{{ opcao }}</option> }
        </select>
      </label>
      @if (paginas() > 1) {
        <div class="pd-pagination-buttons">
          <button type="button" class="pd-action" [disabled]="pagina() === 0" (click)="paginaMudou.emit(pagina() - 1)">Anterior</button>
          <span>{{ pagina() + 1 }} / {{ paginas() }}</span>
          <button type="button" class="pd-action" [disabled]="pagina() + 1 >= paginas()" (click)="paginaMudou.emit(pagina() + 1)">Próxima</button>
        </div>
      }
    </div>
  `,
})
export class PaginacaoComponent {
  readonly tamanho = input.required<number>();
  readonly pagina = input.required<number>();
  readonly paginas = input.required<number>();
  readonly opcoes = input([7, 15, 30, 50]);
  readonly paginaMudou = output<number>();
  readonly tamanhoMudou = output<number>();
}

export type Formato = 'excel' | 'pdf' | 'print';

@Component({
  selector: 'app-exportacao',
  template: `
    <details class="pd-disclosure">
      <summary>Exportar seleção</summary>
      <div class="pd-links">
        <button class="pd-action" type="button" [disabled]="desabilitado()" (click)="exportar.emit('excel')">Excel</button>
        <button class="pd-action" type="button" [disabled]="desabilitado()" (click)="exportar.emit('pdf')">PDF</button>
        <button class="pd-action" type="button" [disabled]="desabilitado()" (click)="exportar.emit('print')">Imprimir</button>
      </div>
    </details>
  `,
})
export class ExportacaoComponent {
  readonly desabilitado = input(false);
  readonly exportar = output<Formato>();
}
