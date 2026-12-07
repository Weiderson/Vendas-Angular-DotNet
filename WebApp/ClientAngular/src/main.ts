import { provideHttpClient } from '@angular/common/http';
import { createApplication } from '@angular/platform-browser';
import { ContaComponent } from './conta.component';
import { MetasComponent } from './metas.component';
import { PainelComponent } from './painel.component';
import { SiteComponent } from './site.component';
import { UsuariosComponent } from './usuarios.component';
import { VendedoresComponent } from './vendedores.component';
import { CONFIGURACAO_VENDAS, lerConfiguracao } from './vendas-api';
import { VendasComponent } from './vendas.component';

const vendas = document.querySelector<HTMLElement>('app-vendas');

async function iniciar() {
  const app = await createApplication({
    providers: [
      provideHttpClient(),
      ...(vendas ? [{ provide: CONFIGURACAO_VENDAS, useValue: lerConfiguracao(vendas) }] : []),
    ],
  });

  const paginas = [
    ['app-site', SiteComponent],
    ['app-conta', ContaComponent],
    ['app-painel', PainelComponent],
    ['app-vendas', VendasComponent],
    ['app-vendedores', VendedoresComponent],
    ['app-metas', MetasComponent],
    ['app-usuarios', UsuariosComponent],
  ] as const;
  for (const [seletor, componente] of paginas) {
    document.querySelectorAll<HTMLElement>(seletor).forEach(host => {
      app.bootstrap<unknown>(componente, host);
    });
  }
}

void iniciar().catch(erro => {
  console.error(erro);
  document.querySelector('main')?.append(document.createTextNode('Não foi possível iniciar a tela.'));
});
