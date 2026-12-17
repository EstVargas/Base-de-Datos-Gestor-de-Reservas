import { useTranslation } from 'react-i18next';
import { TOUR_FEATURES, type TourFeature, type TourFeatureCode } from '../../api/types';

/** Casillas con lo que incluye el tour; al marcar una se puede agregar un detalle, como "Almuerzo típico". */
export function TourFeaturesEditor({ value, onChange }: { value: TourFeature[]; onChange: (features: TourFeature[]) => void }) {
  const { t } = useTranslation();
  const find = (code: TourFeatureCode) => value.find((f) => f.code === code);
  const toggle = (code: TourFeatureCode, on: boolean) =>
    onChange(on ? [...value, { code, details: null }] : value.filter((f) => f.code !== code));
  const setDetails = (code: TourFeatureCode, details: string) =>
    onChange(value.map((f) => (f.code === code ? { ...f, details: details || null } : f)));

  return (
    <div className="feature-editor">
      {TOUR_FEATURES.map((code) => {
        const current = find(code);
        return (
          <div key={code} className="feature-row">
            <label className="day-pick">
              <input type="checkbox" checked={!!current} onChange={(e) => toggle(code, e.target.checked)} />
              <span>{t(`feature.${code}`)}</span>
            </label>
            {current ? (
              <input
                aria-label={t('feature.detailsFor', { name: t(`feature.${code}`) })}
                placeholder={t(`feature.placeholder.${code}`)}
                maxLength={500}
                value={current.details ?? ''}
                onChange={(e) => setDetails(code, e.target.value)}
              />
            ) : null}
          </div>
        );
      })}
      <p className="field-hint">{t('feature.pickupHint')}</p>
    </div>
  );
}

/** Lista corta de lo que incluye el tour, para el detalle y para reservar. */
export function TourFeatureList({ features }: { features: TourFeature[] }) {
  const { t } = useTranslation();
  if (features.length === 0) return <span className="muted">{t('feature.none')}</span>;
  return (
    <ul className="feature-list">
      {features.map((f) => (
        <li key={f.code}>
          <span className="badge badge-green">{t(`feature.${f.code}`)}</span>
          {f.details ? <span className="small"> {f.details}</span> : null}
        </li>
      ))}
    </ul>
  );
}
