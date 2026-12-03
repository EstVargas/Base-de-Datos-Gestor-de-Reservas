import type { InputHTMLAttributes } from 'react';
import { CURRENCIES, TIME_ZONES } from '../lib/constants';

/** Campo de texto con sugerencias de zonas horarias IANA; se puede escribir cualquier otra. */
export function TimeZoneInput(props: InputHTMLAttributes<HTMLInputElement>) {
  return (
    <>
      <input list="time-zones" {...props} />
      <datalist id="time-zones">
        {TIME_ZONES.map((z) => (
          <option key={z} value={z} />
        ))}
      </datalist>
    </>
  );
}

/** Código de moneda ISO de 3 letras, con sugerencias. */
export function CurrencyInput(props: InputHTMLAttributes<HTMLInputElement>) {
  return (
    <>
      <input list="currencies" maxLength={3} {...props} />
      <datalist id="currencies">
        {CURRENCIES.map((c) => (
          <option key={c} value={c} />
        ))}
      </datalist>
    </>
  );
}
