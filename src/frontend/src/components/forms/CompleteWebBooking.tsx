import { useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api } from '../../api/client';
import type { Availability, Paged, PickupInput, Tour, TourSummary, WebBooking } from '../../api/types';
import { useAuth } from '../../auth/AuthContext';
import { today, useFormat } from '../../lib/format';
import { CurrencyInput } from '../inputs';
import { Button, ErrorBanner, Field } from '../ui';
import { PickupFields } from './PickupFields';
import { PickupTimeSelect } from './PickupTimeSelect';

/** Por qué una reserva de una web espera revisión. */
export function useIssueText() {
  const { t, i18n } = useTranslation();
  return (b: WebBooking) => {
    for (const key of [`websites.issue.${b.issue}`, `errors.${b.issue}`]) if (i18n.exists(key)) return t(key);
    return b.issueDetail ?? t('websites.issue.processing');
  };
}

/** Corrige o completa lo que mandó la web y crea la reserva, con las mismas reglas que una hecha a mano. */
export function CompleteWebBooking({ booking: b, onDone, onCancel }: { booking: WebBooking; onDone: () => void; onCancel: () => void }) {
  const { t } = useTranslation();
  const { user } = useAuth();
  const fmt = useFormat();
  const issueText = useIssueText();
  const direct = user?.companyType === 'OPERATOR';
  const [tourId, setTourId] = useState(b.tourId ?? '');
  const [date, setDate] = useState(b.tourDate ?? '');
  const [scheduleId, setScheduleId] = useState(b.tourScheduleId ?? '');
  const [v, setV] = useState({
    people: String(b.people ?? ''),
    firstName: b.firstName ?? '',
    lastName: b.lastName ?? '',
    email: b.email ?? '',
    phone: b.phone ?? '',
    notes: b.notes ?? '',
    unitPrice: String(b.unitPrice ?? ''),
    currencyCode: b.currencyCode ?? '',
  });
  const [pickup, setPickup] = useState<PickupInput>({ type: 'CUSTOM', address: b.pickup, notes: null });
  const [pickupTime, setPickupTime] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);

  const tours = useQuery({ queryKey: ['tours', 'all'], queryFn: () => api.get<Paged<TourSummary>>('/api/tours', { pageSize: 200 }) });
  const tour = useQuery({ queryKey: ['tour', tourId], queryFn: () => api.get<Tour>(`/api/tours/${tourId}`), enabled: tourId !== '' });
  const slots = useQuery({
    queryKey: ['availability', tourId, date, date],
    queryFn: () => api.get<Availability[]>(`/api/tours/${tourId}/availability`, { from: date, to: date }),
    enabled: tourId !== '' && date !== '',
  });
  const slot = slots.data?.find((s) => s.tourScheduleId === scheduleId);
  const needsPickup = tour.data?.offersPickup ?? false;
  // Si la web mandó un precio que no se entiende, no se cambia por el del tour sin que alguien lo decida.
  const priceOk = v.unitPrice === '' ? !b.sentPrice : Number(v.unitPrice) > 0;
  const ready =
    !!slot?.bookable && priceOk && Number(v.people) > 0 && v.firstName.trim() !== '' && (!needsPickup || pickup.type !== 'CUSTOM' || !!pickup.address?.trim());

  const text = (key: keyof typeof v, label: string, props: React.InputHTMLAttributes<HTMLInputElement> = {}) => (
    <Field label={label}>
      <input value={v[key]} onChange={(e) => setV({ ...v, [key]: e.target.value })} {...props} />
    </Field>
  );

  const save = async () => {
    setBusy(true);
    setError(null);
    try {
      await api.post(`/api/web-bookings/${b.websiteBookingId}/create`, {
        tourScheduleId: scheduleId,
        tourDate: date,
        people: Number(v.people),
        firstName: v.firstName.trim(),
        lastName: v.lastName.trim(),
        email: v.email || null,
        phone: v.phone || null,
        notes: v.notes || null,
        unitPrice: v.unitPrice === '' ? null : Number(v.unitPrice),
        currencyCode: v.currencyCode || slot?.currencyCode || null,
        pickup: needsPickup ? pickup : null,
        pickupTime: needsPickup && pickup.type !== 'OWN_WAY' ? pickupTime || null : null,
      });
      onDone();
    } catch (e) {
      setError(e);
    } finally {
      setBusy(false);
    }
  };

  return (
    <div className="form">
      <div className="alert alert-info">{issueText(b)}</div>
      <ErrorBanner error={error ?? tours.error ?? slots.error} />
      <div className="form-grid">
        <Field label={t('reservation.tour')} hint={b.product ? t('websites.inSite', { value: b.product }) : undefined}>
          <select
            value={tourId}
            onChange={(e) => {
              setTourId(e.target.value);
              setScheduleId('');
            }}
          >
            <option value="">{t('common.choose')}</option>
            {(tours.data?.items ?? []).map((x) => (
              <option key={x.tourId} value={x.tourId}>
                {x.name} · {x.operatorName}
              </option>
            ))}
          </select>
        </Field>
        <Field label={t('common.date')}>
          <input type="date" min={today()} value={date} onChange={(e) => setDate(e.target.value)} />
        </Field>
        <Field
          label={t('schedule.time')}
          hint={slots.data?.length === 0 ? t('booking.noDates') : b.startTime ? t('websites.inSite', { value: b.startTime }) : undefined}
        >
          <select value={slot ? scheduleId : ''} disabled={!slots.data?.length} onChange={(e) => setScheduleId(e.target.value)}>
            <option value="">{t('common.choose')}</option>
            {(slots.data ?? []).map((s) => (
              <option key={s.tourScheduleId} value={s.tourScheduleId} disabled={!s.bookable}>
                {s.startTime} · {t('booking.seatsLeft', { count: s.available })} · {fmt.money(s.price, s.currencyCode)}
              </option>
            ))}
          </select>
        </Field>
        {text('people', t('reservation.people'), { type: 'number', min: 1, max: 100 })}
        <Field
          label={t('websites.unitPrice')}
          hint={b.sentPrice && b.unitPrice === null ? t('websites.priceUnclearHint') : b.sentPrice ? t('websites.priceFromSite') : t('websites.priceMissingHint')}
        >
          <input
            type="number"
            min={0}
            step="0.01"
            value={v.unitPrice}
            placeholder={!b.sentPrice && slot ? String(slot.price) : undefined}
            onChange={(e) => setV({ ...v, unitPrice: e.target.value })}
          />
        </Field>
        <Field label={t('common.currency')}>
          <CurrencyInput
            value={v.currencyCode}
            placeholder={slot?.currencyCode}
            onChange={(e) => setV({ ...v, currencyCode: e.target.value.toUpperCase() })}
          />
        </Field>
        {text('firstName', t('user.firstName'), { maxLength: 100 })}
        {text('lastName', t('user.lastName'), { maxLength: 100 })}
        {text('email', t('common.email'), { type: 'email', maxLength: 255 })}
        {text('phone', t('common.phone'), { maxLength: 50 })}
        <Field label={t('common.notes')} wide>
          <input value={v.notes} maxLength={1000} onChange={(e) => setV({ ...v, notes: e.target.value })} />
        </Field>
      </div>
      {needsPickup ? (
        <>
          <PickupFields value={pickup} onChange={setPickup} branchAddress={undefined} operatorAddress={tour.data?.operatorAddress} direct={direct} confirming={direct} />
          {direct && pickup.type !== 'OWN_WAY' && slot ? (
            <Field label={t('pickup.time')} hint={t('websites.pickupLater')}>
              <PickupTimeSelect value={pickupTime} before={slot.startTime} onChange={setPickupTime} />
            </Field>
          ) : null}
        </>
      ) : null}
      <details className="tour-info">
        <summary>{t('websites.rawData')}</summary>
        <dl className="details small">
          {Object.entries(b.fields).map(([k, value]) => (
            <div key={k} className="contents">
              <dt>{k}</dt>
              <dd>{value}</dd>
            </div>
          ))}
        </dl>
      </details>
      <div className="form-actions">
        <Button onClick={onCancel}>{t('common.cancel')}</Button>
        <Button variant="primary" busy={busy} disabled={!ready} onClick={save}>
          {t('booking.submitOperator')}
        </Button>
      </div>
    </div>
  );
}
