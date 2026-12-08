function nomeGrupo(valor) { return valor === "Contratado" ? "Interno" : valor || ""; }

let dependencies;

async function loadDependencies(url) {
  if (!dependencies) {
    dependencies = new Promise((resolve, reject) => {
      const libraries = () => {
        const buttons = window.jQuery?.fn?.dataTable?.Buttons;
        return {
          Zip: window.JSZip ?? buttons?.jszip?.(),
          pdf: window.pdfMake ?? buttons?.pdfMake?.(),
        };
      };
      const existing = libraries();
      if (existing.Zip && existing.pdf) {
        resolve(existing);
        return;
      }
      const script = document.createElement("script");
      script.src = url;
      script.onload = () => {
        const loaded = libraries();
        if (loaded.Zip && loaded.pdf) resolve(loaded);
        else reject(new Error("Bibliotecas de exportação indisponíveis."));
      };
      script.onerror = () => reject(new Error("Não foi possível carregar a exportação."));
      document.head.append(script);
    }).catch((error) => {
      dependencies = undefined;
      throw error;
    });
  }
  return dependencies;
}

const columns = ["ID", "Vendedor", "E-mail", "Grupo", "Total vendido", "Meta individual", "Situação"];

function xml(value) {
  return String(value ?? "").replace(/[\u0000-\u0008\u000B\u000C\u000E-\u001F<>&]/g,
    (character) => ({ "<": "&lt;", ">": "&gt;", "&": "&amp;" })[character] ?? "");
}

async function spreadsheet(Zip, columns, rows, sheetName) {
  const zip = new Zip();
  const main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
  const relationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
  const packageRelationships = "http://schemas.openxmlformats.org/package/2006/relationships";
  const contents = "application/vnd.openxmlformats-officedocument.spreadsheetml";
  zip.file("[Content_Types].xml",
    `<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Override PartName="/xl/workbook.xml" ContentType="${contents}.sheet.main+xml"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="${contents}.worksheet+xml"/></Types>`);
  zip.file("_rels/.rels",
    `<Relationships xmlns="${packageRelationships}"><Relationship Id="rId1" Type="${relationships}/officeDocument" Target="xl/workbook.xml"/></Relationships>`);
  zip.file("xl/workbook.xml",
    `<workbook xmlns="${main}" xmlns:r="${relationships}"><sheets><sheet name="${sheetName}" sheetId="1" r:id="rId1"/></sheets></workbook>`);
  zip.file("xl/_rels/workbook.xml.rels",
    `<Relationships xmlns="${packageRelationships}"><Relationship Id="rId1" Type="${relationships}/worksheet" Target="worksheets/sheet1.xml"/></Relationships>`);
  const sheet = [columns, ...rows].map((row, index) =>
    `<row r="${index + 1}">${row.map((value, column) => {
      const ref = String.fromCharCode(65 + column) + (index + 1);
      return typeof value === "number" && Number.isFinite(value)
        ? `<c r="${ref}"><v>${value}</v></c>`
        : `<c r="${ref}" t="inlineStr"><is><t xml:space="preserve">${xml(value)}</t></is></c>`;
    }).join("")}</row>`).join("");
  zip.file("xl/worksheets/sheet1.xml", `<worksheet xmlns="${main}"><sheetData>${sheet}</sheetData></worksheet>`);
  return zip.generateAsync({ type: "blob", mimeType: "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet" });
}

function download(blob, fileName) {
  const url = URL.createObjectURL(blob);
  const link = document.createElement("a");
  link.href = url;
  link.download = fileName;
  document.body.append(link);
  link.click();
  link.remove();
  window.setTimeout(() => URL.revokeObjectURL(url), 10_000);
}

function printRows(headers, rows, title) {
  const popup = window.open("", "_blank");
  if (!popup) throw new Error("A janela de impressão foi bloqueada.");

  const doc = popup.document;
  doc.title = title;
  const style = doc.createElement("style");
  style.textContent = "body{font:12pt sans-serif;margin:1cm}table{width:100%;border-collapse:collapse}td,th{border:1px solid #aaa;padding:6px;text-align:left}";
  doc.head.append(style);
  const heading = doc.createElement("h1");
  heading.textContent = doc.title;
  const table = doc.createElement("table");
  const head = table.createTHead().insertRow();
  for (const label of headers) {
    const th = doc.createElement("th");
    th.textContent = label;
    head.append(th);
  }
  const body = table.createTBody();
  for (const values of rows) {
    const row = body.insertRow();
    for (const value of values) row.insertCell().textContent = String(value ?? "");
  }
  doc.body.append(heading, table);
  popup.focus();
  popup.print();
}

export async function exportSellers(format, sellers, year, currency, dependencyUrl) {
  const rows = sellers.map((seller) => [
    seller.id, seller.nomeCompleto, seller.email, nomeGrupo(seller.relacionamento) || seller.relacionamento,
    seller.valorTotal, seller.metaIndividual, seller.situacao,
  ]);

  const printData = rows.map((row) => row.map((value, index) => index === 4 || index === 5 ? currency.format(value) : String(value ?? "")));
  return exportTable(format, {
    columns, rows, printData, dependencyUrl,
    title: `Vendedores de ${year}`,
    sheetName: "Vendedores",
    fileName: `vendedores-${year}`,
  });
}

export async function exportTable(format, { columns, rows, printData, title, sheetName, fileName, dependencyUrl }) {
  const displayRows = printData ?? rows;

  if (format === "print") {
    printRows(columns, displayRows, title);
    return;
  }

  const { Zip, pdf } = await loadDependencies(dependencyUrl);
  if (format === "excel") {
    download(await spreadsheet(Zip, columns, rows, sheetName), `${fileName}.xlsx`);
    return;
  }

  const body = [columns, ...displayRows.map(row => row.map(value => String(value ?? "")))];
  pdf.createPdf({
    pageOrientation: "landscape",
    content: [
      { text: title, fontSize: 16, margin: [0, 0, 0, 12] },
      { table: { headerRows: 1, body }, layout: "lightHorizontalLines" },
    ],
    defaultStyle: { fontSize: 9 },
  }).download(`${fileName}.pdf`);
}
