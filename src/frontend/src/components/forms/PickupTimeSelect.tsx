import { useTranslation } from 'react-i18next';

const STEP = 5;
const two = (n: number) => String(n).padStart(2, '0');
const toMinutes = (time: string) => {
  const [h, m] = time.split(':').map(Number);
  return h * 60 + m;
};

/**
 * Hora (HH:mm) con minutos de 5 en 5, siempre antes de `before`. Son dos listas y no un input de hora
 * porque varios navegadores ignoran el intervalo de minutos.
 */
export function PickupTimeSelect({
  value,
  onChange,
  before,
  id,
  'aria-describedby': describedBy,
}: {
  value: string;
  onChange: (time: string) => void;
  before: string;
  id?: string;
  'aria-describedby'?: string;
}) {
  const { t } = useTranslation();
  const limit = toMinutes(before);
  const [hour, minute] = value ? value.split(':') : ['', ''];

  const minutesFor = (h: string) => {
    const options = [];
    for (let m = 0; m < 60; m += STEP) if (Number(h) * 60 + m < limit) options.push(two(m));
    return options;
  };
  const hours = Array.from({ length: 24 }, (_, h) => two(h)).filter((h) => minutesFor(h).length > 0);
  const minutes = hour ? minutesFor(hour) : [];
  // Una hora guardada antes de este cambio (07:13) se sigue mostrando tal cual hasta que la cambien.
  if (minute && !minutes.includes(minute)) minutes.push(minute);
  minutes.sort();

  const pickHour = (h: string) => {
    if (!h) return onChange('');
    onChange(`${h}:${minutesFor(h).includes(minute) ? minute : '00'}`);
  };

  return (
    <div className="time-select">
      <select id={id} aria-describedby={describedBy} value={hour} onChange={(e) => pickHour(e.target.value)} required>
        <option value="">{t('pickup.hour')}</option>
        {hours.map((h) => (
          <option key={h} value={h}>
            {h}
          </option>
        ))}
      </select>
      <span aria-hidden>:</span>
      <select aria-label={t('pickup.minutes')} value={minute} disabled={!hour} onChange={(e) => onChange(`${hour}:${e.target.value}`)}>
        {!hour ? <option value="">{t('pickup.minutes')}</option> : null}
        {minutes.map((m) => (
          <option key={m} value={m}>
            {m}
          </option>
        ))}
      </select>
    </div>
  );
}
