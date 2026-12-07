import { Component, ElementRef, inject, signal } from '@angular/core';
import { AvisoComponent } from './controles.component';
import { dados, token } from './interface';

type Site = {
  atual?: string;
  usuario?: string;
  admin?: boolean;
  existeAdmin?: boolean;
  aviso?: boolean;
  ano?: number;
  erro?: { statusCode?: number; url?: string; site?: string; mensagem?: string };
};
const menu = [
  { nome: 'Início', url: '/', controller: 'Home', icone: '' },
  { nome: 'Projeção', url: '/Projecao', controller: 'VendedorApp', icone: 'fa-chart-column' },
  { nome: 'Vendas', url: '/Vendas', controller: 'VendaApi', icone: 'fa-receipt' },
  { nome: 'Vendedores', url: '/Vendedores', controller: 'VendedorApi', icone: 'fa-users' },
  { nome: 'Metas', url: '/Metas', controller: 'ProjecaoApi', icone: 'fa-bullseye' },
  { nome: 'Usuários', url: '/Usuarios', controller: 'Usuarios', icone: '' },
];

@Component({
  selector: 'app-site',
  imports: [AvisoComponent],
  templateUrl: './site.component.html',
})
export class SiteComponent {
  protected readonly host = inject(ElementRef<HTMLElement>).nativeElement;
  protected readonly tipo = this.host.dataset['pagina'];
  protected readonly config = dados<Site>(this.host, 'config', {});
  protected readonly itens = menu.filter(item => item.controller !== 'Usuarios' || this.config.admin);
  protected readonly atalhos = menu.slice(2, 5);
  protected readonly aberto = signal(false);
  protected readonly csrf = token('sessao-token');
}
