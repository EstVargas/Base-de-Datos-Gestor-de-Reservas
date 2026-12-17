import { useTranslation } from 'react-i18next';
import { TOUR_FEATURES, type TourFeature, type TourFeatureCode } from '../../api/types';
import { Button } from '../ui';

const MAX_CUSTOM = 20;

/**
 * Casillas con lo que incluye el tour; al marcar una se puede agregar un detalle, como "Almuerzo típico".
 * Debajo, las características propias de la operadora (por ejemplo "Kayak"), con nombre y detalle.
 */
export function TourFeaturesEditor({ value, onChange }: { value: TourFeature[]; onChange: (features: TourFeature[]) => void }) {
  const { t } = useTranslation();
  const find = (code: TourFeatureCode) => value.find((f) => f.code === code);
  const toggle = (code: TourFeatureCode, on: boolean) =>
    onChange(on ? [...value, { code, name: null, details: null }] : value.filter((f) => f.code !== code));
  const setDetails = (code: TourFeatureCode, details: string) =>
    onChange(value.map((f) => (f.code === code ? { ...f, details: details || null } : f)));

  const standard = value.filter((f) => f.code !== 'CUSTOM');
  const custom = value.filter((f) => f.code === 'CUSTOM');
  const setCustom = (list: TourFeature[]) => onChange([...standard, ...list]);
  const updateCustom = (i: number, patch: Partial<TourFeature>) => setCustom(custom.map((f, j) => (j === i ? { ...f, ...patch } : f)));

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

      <span className="field-label">{t('feature.custom')}</span>
      {custom.map((f, i) => (
        <div key={i} className="feature-row feature-custom">
          <input
            aria-label={t('feature.customName')}
            placeholder={t('feature.customNamePlaceholder')}
            maxLength={100}
            value={f.name ?? ''}
            onChange={(e) => updateCustom(i, { name: e.target.value })}
          />
          <div className="feature-custom-details">
            <input
              aria-label={t('feature.detailsFor', { name: f.name || t('feature.customName') })}
              placeholder={t('feature.customDetailsPlaceholder')}
              maxLength={500}
              value={f.details ?? ''}
              onChange={(e) => updateCustom(i, { details: e.target.value || null })}
            />
            <Button variant="ghost" onClick={() => setCustom(custom.filter((_, j) => j !== i))} aria-label={t('common.remove')}>
              ✕
            </Button>
          </div>
        </div>
      ))}
      <div>
        <Button onClick={() => setCustom([...custom, { code: 'CUSTOM', name: '', details: null }])} disabled={custom.length >= MAX_CUSTOM}>
          + {t('feature.addCustom')}
        </Button>
      </div>
    </div>
  );
}

/** Quita las propias sin nombre antes de guardar. */
export function cleanFeatures(features: TourFeature[]): TourFeature[] {
  return features
    .filter((f) => f.code !== 'CUSTOM' || (f.name ?? '').trim() !== '')
    .map((f) => (f.code === 'CUSTOM' ? { ...f, name: f.name!.trim() } : f));
}

/** Lista corta de lo que incluye el tour, para el detalle y para reservar. */
export function TourFeatureList({ features }: { features: TourFeature[] }) {
  const { t } = useTranslation();
  if (features.length === 0) return <span className="muted">{t('feature.none')}</span>;
  return (
    <ul className="feature-list">
      {features.map((f, i) => (
        <li key={`${f.code}-${i}`}>
          <span className="badge badge-green">{f.code === 'CUSTOM' ? f.name : t(`feature.${f.code}`)}</span>
          {f.details ? <span className="small"> {f.details}</span> : null}
        </li>
      ))}
    </ul>
  );
}
