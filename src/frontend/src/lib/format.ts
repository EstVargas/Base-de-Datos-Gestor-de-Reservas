import { useTranslation } from 'react-i18next';

/** Formatos según el idioma activo. Las fechas de tour (yyyy-mm-dd) se muestran tal cual el día, sin zona horaria. */
export function useFormat() {
  const { i18n } = useTranslation();
  const locale = i18n.language === 'en' ? 'en-US' : 'es-CR';
  return {
    money: (amount: number, currency: string) => {
      try {
        return new Intl.NumberFormat(locale, { style: 'currency', currency }).format(amount);
      } catch {
        return `${amount.toFixed(2)} ${currency}`;
      }
    },
    date: (isoDate: string) => {
      const [y, m, d] = isoDate.split('-').map(Number);
      return new Intl.DateTimeFormat(locale, { weekday: 'short', day: 'numeric', month: 'short', year: 'numeric' }).format(
        new Date(y, m - 1, d),
      );
    },
    dateTime: (iso: string) => {
      // La API devuelve UTC; si no trae zona, se interpreta como UTC.
      const value = /Z|[+-]\d\d:\d\d$/.test(iso) ? iso : `${iso}Z`;
      return new Intl.DateTimeFormat(locale, { dateStyle: 'medium', timeStyle: 'short' }).format(new Date(value));
    },
  };
}

/** Fecha local de hoy en formato yyyy-mm-dd. */
export function today(offsetDays = 0): string {
  const d = new Date();
  d.setDate(d.getDate() + offsetDays);
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
}

export function addDays(isoDate: string, days: number): string {
  const [y, m, d] = isoDate.split('-').map(Number);
  const date = new Date(y, m - 1, d + days);
  return `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, '0')}-${String(date.getDate()).padStart(2, '0')}`;
}

/** Convierte "" en null para campos opcionales antes de enviarlos a la API. */
export function nullIfEmpty<T extends Record<string, unknown>>(values: T): T {
  const out: Record<string, unknown> = {};
  for (const [k, v] of Object.entries(values)) out[k] = v === '' ? null : v;
  return out as T;
}
