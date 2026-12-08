import { deepEqual, equal } from 'node:assert/strict';
import { test } from 'node:test';
import { exportTable } from '../src/exportacoes.js';

const vendas = {
  columns: ['Descrição', 'Valor'],
  rows: [['Venda de teste', 1234.56]],
  title: 'Vendas',
  sheetName: 'Vendas',
  fileName: 'vendas',
  dependencyUrl: '/script/datatable/datatables.min.js',
};

test('PDF usa as linhas da tabela quando a tela não fornece uma versão formatada', async t => {
  let tabela;
  let arquivo;
  globalThis.window = {
    JSZip: class {},
    pdfMake: {
      createPdf: ({ content }) => {
        tabela = content.find(item => item.table).table.body;
        return { download: nome => { arquivo = nome; } };
      },
    },
  };
  t.after(() => delete globalThis.window);

  await exportTable('pdf', vendas);

  deepEqual(tabela, [vendas.columns, ['Venda de teste', '1234.56']]);
  equal(arquivo, 'vendas.pdf');
});

test('impressão inclui as linhas da tabela quando faltam linhas formatadas', async t => {
  const celulas = [];
  let imprimiu = false;
  const cabecalho = { append() {} };
  const linha = {
    insertCell() {
      const celula = {};
      celulas.push(celula);
      return celula;
    },
  };
  const corpo = { insertRow: () => linha };
  const tabela = { createTHead: () => ({ insertRow: () => cabecalho }), createTBody: () => corpo };
  const documento = {
    head: { append() {} },
    body: { append() {} },
    createElement: nome => nome === 'table' ? tabela : {},
  };
  globalThis.window = {
    open: () => ({ document: documento, focus() {}, print: () => { imprimiu = true; } }),
  };
  t.after(() => delete globalThis.window);

  await exportTable('print', vendas);

  deepEqual(celulas.map(celula => celula.textContent), ['Venda de teste', '1234.56']);
  equal(imprimiu, true);
});
