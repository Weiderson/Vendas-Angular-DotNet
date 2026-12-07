import type { Formato } from './controles.component';

export function exportTable(formato: Formato, configuracao: {
  columns: string[];
  rows: (string | number)[][];
  printData?: (string | number)[][];
  title: string;
  sheetName: string;
  fileName: string;
  dependencyUrl: string;
}): Promise<void>;

export function exportSellers<T>(formato: Formato, vendedores: T[], ano: number,
  moeda: Intl.NumberFormat, dependencyUrl: string): Promise<void>;
