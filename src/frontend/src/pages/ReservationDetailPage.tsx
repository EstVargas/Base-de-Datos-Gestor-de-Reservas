import { useState } from 'react';
import { useLocation, useParams } from 'react-router';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api } from '../api/client';
import type { Participant, PaymentMode, PickupInput, Reservation, Tour } from '../api/types';
import { PickupFields } from '../components/forms/PickupFields';
import { PickupTimeSelect } from '../components/forms/PickupTimeSelect';
import { useAuth } from '../auth/AuthContext';
import { P } from '../auth/permissions';
import { Button, Card, DataTable, ErrorBanner, Field, Loading, Modal, Notice, PageHeader, StatusBadge } from '../components/ui';
import { ParticipantsForm } from '../components/forms/ParticipantsForm';
import { today, useFormat } from '../lib/format';
import { PolicySummary } from './BookPage';

type Action = 'confirm' | 'reject' | 'cancel' | 'complete' | 'no-show';

// Qué acciones ofrecer según el estado (spec 6.1). El servidor vuelve a validar cada transición.
const ACTIONS: Record<string, { action: Action; perm: string; reason: boolean; variant: 'primary' | 'secondary' | 'danger' }[]> = {
  REQUESTED: [
    { action: 'confirm', perm: P.reservationConfirm, reason: false, variant: 'primary' },
    { action: 'reject', perm: P.reservationReject, reason: true, variant: 'danger' },
    { action: 'cancel', perm: P.reservationCancel, reason: true, variant: 'secondary' },
  ],
  CONFIRMED: [
    { action: 'complete', perm: P.reservationComplete, reason: false, variant: 'primary' },
    { action: 'no-show', perm: P.reservationNoshow, reason: true, variant: 'secondary' },
    { action: 'cancel', perm: P.reservationCancel, reason: true, variant: 'danger' },
  ],
};

const noticeFor = (state: { created?: boolean; confirmed?: boolean } | null, t: (key: string) => string) =>
  !state?.created ? null : t(state.confirmed ? 'booking.createdConfirmed' : 'booking.created');

export function ReservationDetailPage() {
  const { id = '' } = useParams();
  const { t } = useTranslation();
  const { can } = useAuth();
  const fmt = useFormat();
  const location = useLocation();
  const qc = useQueryClient();
  const [pending, setPending] = useState<Action | null>(null);
  const [reason, setReason] = useState('');
  const [busy, setBusy] = useState<Action | null>(null);
  const [error, setError] = useState<unknown>(null);
  const [notice, setNotice] = useState<string | null>(noticeFor(location.state as { created?: boolean; confirmed?: boolean } | null, t));
  const [editing, setEditing] = useState(false);
  // Confirmar con hora de pick up, o cambiar la hora de una reserva ya confirmada.
  const [timeDialog, setTimeDialog] = useState<'confirm' | 'pickup-time' | null>(null);
  const [pickupTime, setPickupTime] = useState('');
  const [adjusting, setAdjusting] = useState(false);

  const res = useQuery({ queryKey: ['reservation', id], queryFn: () => api.get<Reservation>(`/api/reservations/${id}`) });
  const refresh = () => {
    qc.invalidateQueries({ queryKey: ['reservation', id] });
    qc.invalidateQueries({ queryKey: ['reservations'] });
    qc.invalidateQueries({ queryKey: ['availability'] });
  };

  const run = async (action: Action | 'pickup-time', withReason: boolean, body?: object) => {
    setBusy(action === 'pickup-time' ? 'confirm' : action);
    setError(null);
    setNotice(null);
    try {
      await api.post(`/api/reservations/${id}/${action}`, body ?? (withReason ? { reason: reason || null } : undefined));
      setPending(null);
      setTimeDialog(null);
      setReason('');
      setNotice(t(`reservation.done.${action}`));
      refresh();
    } catch (e) {
      setError(e);
    } finally {
      setBusy(null);
    }
  };

  if (res.isPending) return <Loading />;
  if (!res.data) return <ErrorBanner error={res.error} />;
  const r = res.data;
  const direct = r.allianceId === null;
  // Cancelar y editar es de la empresa que hizo la reserva.
  const actions = (ACTIONS[r.status] ?? []).filter((a) => can(a.perm) && (a.action !== 'cancel' || r.canManage));
  const pendingDef = actions.find((a) => a.action === pending);

  return (
    <>
      <PageHeader
        title={r.tourName}
        subtitle={
          <>
            {fmt.date(r.tourDate)} · {r.startTime} ({r.timeZoneId}) · <StatusBadge status={r.status} />
          </>
        }
        actions={
          <>
            {r.canModify && r.canManage && can(P.reservationUpdate) ? <Button onClick={() => setEditing(true)}>{t('common.edit')}</Button> : null}
            {actions.map((a) => (
              <Button
                key={a.action}
                variant={a.variant}
                busy={busy === a.action}
                onClick={() => {
                  if (a.reason) setPending(a.action);
                  else if (a.action === 'confirm' && r.pickup.needsTime) {
                    setPickupTime(r.pickup.time ?? '');
                    setTimeDialog('confirm');
                  } else run(a.action, false);
                }}
              >
                {t(`reservation.action.${a.action}`)}
              </Button>
            ))}
            {r.status === 'CONFIRMED' && r.pickup.needsTime && can(P.reservationConfirm) ? (
              <Button
                onClick={() => {
                  setPickupTime(r.pickup.time ?? '');
                  setTimeDialog('pickup-time');
                }}
              >
                {t('pickup.changeTime')}
              </Button>
            ) : null}
          </>
        }
      />
      {notice ? <Notice>{notice}</Notice> : null}
      <ErrorBanner error={error} />
      {r.tourPrice ? (
        <div className="alert alert-info">
          {t('websites.otherPrice', { price: fmt.money(r.unitPrice, r.currencyCode), tour: fmt.money(r.tourPrice.unitPrice, r.tourPrice.currencyCode) })}
        </div>
      ) : null}
      {!r.canModify && r.canManage && !direct && ['REQUESTED', 'CONFIRMED'].includes(r.status) && can(P.reservationUpdate) ? (
        <div className="alert alert-info">{t('reservation.windowClosed')}</div>
      ) : null}

      <div className="grid-2">
        <Card title={t('reservation.summary')}>
          <dl className="details">
            <dt>{t('companyType.OPERATOR')}</dt>
            <dd>{r.operatorName}</dd>
            <dt>{t('companyType.RESERVANT')}</dt>
            <dd>
              {r.reservantName ?? t('booking.direct')} · {r.branchName}
            </dd>
            {r.website ? (
              <>
                <dt>{t('websites.origin')}</dt>
                <dd>
                  {r.website.name}
                  {r.website.reference.startsWith('sha256:') ? null : <div className="muted small">{t('websites.reference', { value: r.website.reference })}</div>}
                </dd>
              </>
            ) : null}
            <dt>{t('reservation.people')}</dt>
            <dd>{r.numberOfParticipants}</dd>
            {r.pickup.type ? (
              <>
                <dt>{r.pickup.type === 'OWN_WAY' ? t('pickup.meetingPoint') : t('pickup.title')}</dt>
                <dd>
                  {r.pickup.type === 'OWN_WAY' ? (
                    <>
                      {t('pickup.ownWayShort')}
                      {r.pickup.address ? <div className="muted small">{r.pickup.address}</div> : null}
                    </>
                  ) : (
                    <>
                      <strong>{r.pickup.time ?? t('pickup.timePending')}</strong> · {r.pickup.address}
                      {r.pickup.notes ? <div className="muted small">{r.pickup.notes}</div> : null}
                      <div className="muted small">{t(`pickup.type.${r.pickup.type}`)}</div>
                    </>
                  )}
                </dd>
              </>
            ) : null}
            <dt>{t('reservation.unitPrice')}</dt>
            <dd>{fmt.money(r.unitPrice, r.currencyCode)}</dd>
            <dt>{t('reservation.total')}</dt>
            <dd>
              <strong>{fmt.money(r.totalPrice, r.currencyCode)}</strong>
            </dd>
            {direct ? null : (
              <>
                <dt>{t('alliance.commission')}</dt>
                <dd>
                  {fmt.money(r.commissionAmount, r.commissionCurrencyCode)}{' '}
                  <span className="muted">
                    (
                    {r.commissionType === 'PERCENTAGE'
                      ? `${r.commissionValue}%`
                      : t('alliance.perPerson', { amount: fmt.money(r.commissionValue, r.commissionCurrencyCode) })}
                    )
                  </span>
                </dd>
              </>
            )}
            <dt>{t('reservation.created')}</dt>
            <dd>{fmt.dateTime(r.createdAt)}</dd>
            {r.confirmationDate ? (
              <>
                <dt>{t('reservation.confirmedAt')}</dt>
                <dd>{fmt.dateTime(r.confirmationDate)}</dd>
              </>
            ) : null}
            {r.cancellationDate ? (
              <>
                <dt>{t('reservation.closedAt')}</dt>
                <dd>
                  {fmt.dateTime(r.cancellationDate)}
                  {r.cancellationReason ? <div className="muted">{r.cancellationReason}</div> : null}
                </dd>
              </>
            ) : null}
          </dl>
        </Card>

        <Card title={t('reservation.participants')}>
          <DataTable
            rows={r.participants}
            rowKey={(p) => p.participantId ?? `${p.firstName}-${p.lastName}`}
            empty="—"
            columns={[
              { header: t('common.name'), cell: (p) => `${p.firstName} ${p.lastName}` },
              { header: t('common.email'), cell: (p) => p.email ?? '—' },
              { header: t('common.phone'), cell: (p) => p.phone ?? '—' },
              { header: t('common.notes'), cell: (p) => p.notes ?? '—' },
            ]}
          />
        </Card>
      </div>

      <PaymentCard reservation={r} onAdjust={() => setAdjusting(true)} />

      <Card title={t('reservation.history')}>
        <ol className="timeline">
          {[...r.history]
            .sort((a, b) => a.changedAt.localeCompare(b.changedAt))
            .map((h, i) => (
              <li key={i}>
                <StatusBadge status={h.newStatus} />
                <span className="muted small">{fmt.dateTime(h.changedAt)}</span>
                {h.notes ? <span className="small">{h.notes}</span> : null}
              </li>
            ))}
        </ol>
      </Card>

      <Modal
        title={pending ? t(`reservation.action.${pending}`) : ''}
        open={pending !== null}
        onClose={() => setPending(null)}
        footer={
          <>
            <Button onClick={() => setPending(null)}>{t('common.back')}</Button>
            {pendingDef ? (
              <Button
                variant={pendingDef.variant === 'secondary' ? 'primary' : pendingDef.variant}
                busy={busy !== null}
                onClick={() => run(pendingDef.action, true)}
              >
                {t(`reservation.action.${pendingDef.action}`)}
              </Button>
            ) : null}
          </>
        }
      >
        <p>{pending ? t(`reservation.confirmText.${pending}`) : null}</p>
        <Field label={t('reservation.reason')}>
          <textarea rows={3} value={reason} onChange={(e) => setReason(e.target.value)} />
        </Field>
      </Modal>

      <Modal
        title={timeDialog === 'confirm' ? t('reservation.action.confirm') : t('pickup.changeTime')}
        open={timeDialog !== null}
        onClose={() => setTimeDialog(null)}
        footer={
          <>
            <Button onClick={() => setTimeDialog(null)}>{t('common.back')}</Button>
            <Button
              variant="primary"
              busy={busy !== null}
              disabled={!pickupTime}
              onClick={() => timeDialog && run(timeDialog, false, { pickupTime })}
            >
              {timeDialog === 'confirm' ? t('reservation.action.confirm') : t('common.save')}
            </Button>
          </>
        }
      >
        <ErrorBanner error={error} />
        <p>
          {t('pickup.confirmText', { place: r.pickup.address ?? '', start: r.startTime })}
          {r.pickup.notes ? <span className="muted"> ({r.pickup.notes})</span> : null}
        </p>
        <Field label={t('pickup.time')} hint={t('pickup.timeBefore', { start: r.startTime })}>
          <PickupTimeSelect value={pickupTime} before={r.startTime} onChange={setPickupTime} />
        </Field>
      </Modal>

      <Modal title={t('payment.adjustTitle')} open={adjusting} onClose={() => setAdjusting(false)}>
        {adjusting ? (
          <AdjustCharge
            reservation={r}
            onDone={() => {
              setAdjusting(false);
              setNotice(t('payment.adjusted'));
              refresh();
            }}
            onCancel={() => setAdjusting(false)}
          />
        ) : null}
      </Modal>

      <Modal title={t('reservation.edit')} open={editing} onClose={() => setEditing(false)}>
        {editing ? (
          <EditReservation
            reservation={r}
            onDone={() => {
              setEditing(false);
              setNotice(t('reservation.updated'));
              refresh();
            }}
            onCancel={() => setEditing(false)}
          />
        ) : null}
      </Modal>
    </>
  );
}

function EditReservation({ reservation: r, onDone, onCancel }: { reservation: Reservation; onDone: () => void; onCancel: () => void }) {
  const { t } = useTranslation();
  const [date, setDate] = useState(r.tourDate);
  const [scheduleId, setScheduleId] = useState(r.tourScheduleId);
  const [paymentMode, setPaymentMode] = useState<PaymentMode>(r.payment.paymentMode);
  const [error, setError] = useState<unknown>(null);
  // Reservas viejas (sin tipo de pick up) se quedan igual si no se toca.
  const [pickup, setPickup] = useState<PickupInput | null>(
    r.offersPickup ? { type: r.pickup.type ?? 'BRANCH', address: r.pickup.type === 'CUSTOM' ? r.pickup.address : null, notes: r.pickup.notes } : null,
  );
  const [pickupError, setPickupError] = useState<string | null>(null);
  const tour = useQuery({ queryKey: ['tour', r.tourId], queryFn: () => api.get<Tour>(`/api/tours/${r.tourId}`) });

  const save = async (participants: Participant[]) => {
    setError(null);
    if (pickup?.type === 'CUSTOM' && !pickup.address?.trim()) {
      setPickupError(t('validation.required'));
      return;
    }
    setPickupError(null);
    try {
      await api.put(`/api/reservations/${r.reservationId}`, { tourScheduleId: scheduleId, tourDate: date, participants, pickup, paymentMode });
      onDone();
    } catch (e) {
      setError(e);
    }
  };

  return (
    <div className="form">
      {r.status === 'CONFIRMED' ? (
        <div className="alert alert-info">{t(r.allianceId === null ? 'reservation.editDirectHelp' : 'reservation.editConfirmedHelp')}</div>
      ) : null}
      <ErrorBanner error={error} />
      <div className="form-grid">
        <Field label={t('common.date')}>
          <input type="date" min={today()} value={date} onChange={(e) => setDate(e.target.value)} />
        </Field>
        <Field label={t('schedule.time')}>
          <select value={scheduleId} onChange={(e) => setScheduleId(e.target.value)}>
            {(tour.data?.schedules ?? [{ tourScheduleId: r.tourScheduleId, startTime: r.startTime }]).map((s) => (
              <option key={s.tourScheduleId} value={s.tourScheduleId}>
                {s.startTime}
              </option>
            ))}
          </select>
        </Field>
        {r.allianceId === null ? null : (
          <Field label={t('payment.title')}>
            <select value={paymentMode} onChange={(e) => setPaymentMode(e.target.value as PaymentMode)}>
              {(['FULL_AT_TOUR', 'COMMISSION_PREPAID', 'CREDIT'] as PaymentMode[]).map((m) => (
                <option key={m} value={m}>
                  {t(`payment.mode.${m}`)}
                </option>
              ))}
            </select>
          </Field>
        )}
      </div>
      {pickup ? (
        <PickupFields
          value={pickup}
          onChange={setPickup}
          branchAddress={r.branchAddress}
          operatorAddress={r.operatorAddress}
          error={pickupError}
          direct={r.allianceId === null}
        />
      ) : null}
      <ParticipantsForm initial={r.participants} submitLabel={t('common.save')} onSubmit={save} onCancel={onCancel} />
    </div>
  );
}

/** Quién cobra, cuánto se cobra el día del tour y, cuando termina, cómo queda el dinero entre las dos empresas. */
function PaymentCard({ reservation: r, onAdjust }: { reservation: Reservation; onAdjust: () => void }) {
  const { t } = useTranslation();
  const { can } = useAuth();
  const fmt = useFormat();
  const p = r.payment;
  const paidOnline = r.website?.paidOnline;
  const money = (n: number | null) => (n === null ? '—' : fmt.money(n, r.currencyCode));
  return (
    <Card
      title={t('payment.title')}
      actions={
        p.canAdjustCharge && can(P.commissionUpdate) ? (
          <Button variant="ghost" onClick={onAdjust}>
            {t('payment.adjust')}
          </Button>
        ) : null
      }
    >
      <dl className="details">
        <dt>{t('payment.modeLabel')}</dt>
        <dd>
          <strong>{t(paidOnline ? 'websites.payment.PAID_ONLINE' : `payment.mode.${p.paymentMode}`)}</strong>
          <div className="muted small">{paidOnline ? t('websites.paymentHelp.PAID_ONLINE') : r.allianceId === null ? t('payment.help.DIRECT') : t(`payment.help.${p.paymentMode}`)}</div>
        </dd>
        {p.chargedAmount === null ? (
          <>
            {p.paymentMode === 'COMMISSION_PREPAID' ? (
              <>
                <dt>{t('reservation.total')}</dt>
                <dd>{money(r.totalPrice)}</dd>
                <dt>{t('payment.commissionCollected')}</dt>
                <dd>− {money(r.commissionAmount)}</dd>
              </>
            ) : null}
            {paidOnline ? (
              <>
                <dt>{t('operations.paidOnline')}</dt>
                <dd>− {money(paidOnline)}</dd>
              </>
            ) : null}
            <dt>{t('payment.balanceAtTour')}</dt>
            <dd>
              <strong>{money(p.dueAtTour)}</strong>
            </dd>
          </>
        ) : null}
        <dt>{t('policy.title')}</dt>
        <dd className="small">
          <PolicySummary policy={p.cancellationPolicy} />
        </dd>
        {p.chargedAmount !== null ? (
          <>
            <dt>{t('payment.charged')}</dt>
            <dd>
              <strong>{money(p.chargedAmount)}</strong>
              {p.penaltyPercent !== null ? <span className="muted"> ({t('payment.penalty', { percent: p.penaltyPercent })})</span> : null}
              {p.chargeAdjustmentReason ? (
                <div className="muted small">{t('payment.adjustedBecause', { reason: p.chargeAdjustmentReason })}</div>
              ) : null}
            </dd>
            {r.allianceId === null ? null : (
              <>
                <dt>{t('payment.finalCommission')}</dt>
                <dd>
                  {money(p.finalCommission)}
                  <span className="muted small">
                    {' '}
                    ({p.commissionOverridden ? t('payment.commissionSetByAdmin') : t('payment.commissionProportional')})
                  </span>
                </dd>
                <dt>{t('accounts.collectedByOperator')}</dt>
                <dd>
                  <strong>{money(p.dueAtTour)}</strong>
                </dd>
                <dt>{t('accounts.operatorOwes')}</dt>
                <dd>{money(p.operatorOwes)}</dd>
                <dt>{t('accounts.reservantOwes')}</dt>
                <dd>{money(p.reservantOwes)}</dd>
                <dt>{t('accounts.settlement')}</dt>
                <dd>{p.settlementStatus ? <StatusBadge status={p.settlementStatus} /> : t('accounts.notSettled')}</dd>
              </>
            )}
          </>
        ) : null}
      </dl>
    </Card>
  );
}

/** La operadora corrige lo que pagó el cliente, con un motivo que la reservante ve. */
function AdjustCharge({ reservation: r, onDone, onCancel }: { reservation: Reservation; onDone: () => void; onCancel: () => void }) {
  const { t } = useTranslation();
  const fmt = useFormat();
  const [amount, setAmount] = useState(String(r.payment.chargedAmount ?? r.totalPrice));
  const [reason, setReason] = useState('');
  // Comisión: proporcional (por defecto), otro monto, o sin comisión.
  const [commissionMode, setCommissionMode] = useState<'proportional' | 'custom' | 'none'>(
    r.payment.commissionOverridden ? (r.payment.finalCommission === 0 ? 'none' : 'custom') : 'proportional',
  );
  const [commission, setCommission] = useState(String(r.payment.finalCommission ?? 0));
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);
  const save = async () => {
    setBusy(true);
    setError(null);
    try {
      await api.post(`/api/reservations/${r.reservationId}/charge`, {
        amount: Number(amount),
        reason: reason || null,
        commission: commissionMode === 'proportional' ? null : commissionMode === 'none' ? 0 : Number(commission),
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
      <p className="muted">
        {t(r.allianceId === null ? 'payment.adjustHelpDirect' : 'payment.adjustHelp', { total: fmt.money(r.totalPrice, r.currencyCode) })}
      </p>
      <ErrorBanner error={error} />
      <div className="form-grid">
        <Field label={t('payment.charged')}>
          <input
            type="number"
            step="0.01"
            min="0"
            max={r.totalPrice}
            inputMode="decimal"
            value={amount}
            onChange={(e) => setAmount(e.target.value)}
          />
        </Field>
        {r.allianceId === null ? null : (
          <Field label={t('payment.commissionMode')}>
            <select value={commissionMode} onChange={(e) => setCommissionMode(e.target.value as typeof commissionMode)}>
              <option value="proportional">{t('payment.commissionProportional')}</option>
              <option value="custom">{t('payment.commissionCustom')}</option>
              <option value="none">{t('payment.commissionNone')}</option>
            </select>
          </Field>
        )}
        {commissionMode === 'custom' ? (
          <Field label={t('payment.finalCommission')}>
            <input type="number" step="0.01" min="0" inputMode="decimal" value={commission} onChange={(e) => setCommission(e.target.value)} />
          </Field>
        ) : null}
        <Field label={t('reservation.reason')} wide>
          <textarea rows={2} value={reason} onChange={(e) => setReason(e.target.value)} />
        </Field>
      </div>
      <div className="form-actions">
        <Button onClick={onCancel}>{t('common.cancel')}</Button>
        <Button variant="primary" busy={busy} onClick={save}>
          {t('common.save')}
        </Button>
      </div>
    </div>
  );
}
