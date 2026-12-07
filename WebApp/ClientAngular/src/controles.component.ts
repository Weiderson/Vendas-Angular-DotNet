import { Component, ElementRef, afterNextRender, inject, input, output, viewChild } from '@angular/core';

@Component({
  selector: 'app-dialogo',
  template: `
    <dialog #dialogo class="pd-dialog" (cancel)="cancelar($event)" aria-labelledby="titulo-dialogo">
      <header class="pd-dialog-header">
        <h2 id="titulo-dialogo">{{ titulo() }}</h2>
        <button class="pd-action" type="button" aria-label="Fechar" (click)="fechar.emit()" [disabled]="ocupado()">×</button>
      </header>
      <ng-content />
    </dialog>
  `,
})
export class DialogoComponent {
  readonly titulo = input.required<string>();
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
