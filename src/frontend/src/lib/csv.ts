export type CsvCell = string | number | null | undefined;

/** Un texto que empieza con = + - @ se ejecutaría como fórmula en Excel; con un apóstrofo queda como texto. Un teléfono (+506 8800 1122) no. */
function cell(value: CsvCell): string {
  const text = String(value ?? '');
  const safe = typeof value === 'string' && /^[=+\-@\t\r]/.test(text) && !/^\+[\d ]+$/.test(text) ? `'${text}` : text;
  return `"${safe.replace(/"/g, '""')}"`;
}

/** Descarga filas como CSV. El BOM hace que Excel lea bien las tildes. */
export function downloadCsv(rows: CsvCell[][], fileName: string) {
  const csv = rows.map((r) => r.map(cell).join(',')).join('\r\n');
  const url = URL.createObjectURL(new Blob(['\uFEFF' + csv], { type: 'text/csv;charset=utf-8' }));
  const a = document.createElement('a');
  a.href = url;
  a.download = fileName;
  a.click();
  URL.revokeObjectURL(url);
}
