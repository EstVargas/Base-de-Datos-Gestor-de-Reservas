import { useTranslation } from 'react-i18next';
import type { PickupInput, PickupType } from '../../api/types';
import { Field } from '../ui';

const TYPES: PickupType[] = ['BRANCH', 'CUSTOM', 'OWN_WAY'];

/**
 * Dónde recoger al cliente: donde siempre (la dirección de la sucursal), en otra dirección, o llega por su cuenta
 * a la oficina de la operadora. La hora la pone la operadora al confirmar.
 */
export function PickupFields({
  value,
  onChange,
  branchAddress,
  operatorAddress,
  error,
  direct = false,
  confirming = false,
}: {
  value: PickupInput;
  onChange: (value: PickupInput) => void;
  branchAddress: string | null | undefined;
  operatorAddress: string | null | undefined;
  error?: string | null;
  /** Reserva directa de la operadora: no hay sucursal reservante donde recoger. */
  direct?: boolean;
  /** La operadora ya pone la hora en este mismo formulario. */
  confirming?: boolean;
}) {
  const { t } = useTranslation();
  const set = (patch: Partial<PickupInput>) => onChange({ ...value, ...patch });

  const hint = (type: PickupType) => {
    if (type === 'BRANCH') return branchAddress || t('pickup.branchNoAddress');
    if (type === 'OWN_WAY') return operatorAddress || null;
    return null;
  };

  return (
    <fieldset className="pickup-fields">
      <legend className="field-label">{t('pickup.where')}</legend>
      <div className="choice-list">
        {TYPES.filter((type) => !direct || type !== 'BRANCH').map((type) => (
          <label key={type} className="choice choice-top">
            <input
              type="radio"
              name="pickup-type"
              checked={value.type === type}
              disabled={type === 'BRANCH' && !branchAddress && branchAddress !== undefined}
              onChange={() => set({ type })}
            />
            <span>
              {direct && type === 'CUSTOM' ? t('pickup.customDirect') : t(`pickup.type.${type}`)}
              {hint(type) ? <span className="muted small block">{hint(type)}</span> : null}
            </span>
          </label>
        ))}
      </div>
      {value.type === 'CUSTOM' ? (
        <Field label={t('pickup.address')} error={error ?? undefined} wide>
          <input
            value={value.address ?? ''}
            maxLength={500}
            onChange={(e) => set({ address: e.target.value || null })}
            placeholder={t('pickup.addressPlaceholder')}
          />
        </Field>
      ) : null}
      {value.type !== 'OWN_WAY' ? (
        <Field label={t('pickup.notes')} hint={t('pickup.notesHint')} wide>
          <input value={value.notes ?? ''} maxLength={500} onChange={(e) => set({ notes: e.target.value || null })} />
        </Field>
      ) : null}
      {value.type === 'OWN_WAY' || !confirming ? (
        <p className="field-hint">{value.type === 'OWN_WAY' ? t('pickup.ownWayHint') : t('pickup.timeHint')}</p>
      ) : null}
    </fieldset>
  );
}

/** Texto corto del pick up para tablas y detalles. */
export function usePickupText() {
  const { t } = useTranslation();
  return (p: { type: PickupType | null; address: string | null; time: string | null; needsTime: boolean }) => {
    if (!p.type) return '—';
    if (p.type === 'OWN_WAY') return t('pickup.ownWayShort');
    return `${p.time ?? t('pickup.timePending')} · ${p.address ?? ''}`;
  };
}
