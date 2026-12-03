import { useState } from 'react';
import { useLocation, useParams } from 'react-router';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api } from '../api/client';
import type { Participant, Reservation, Tour } from '../api/types';
import { useAuth } from '../auth/AuthContext';
import { P } from '../auth/permissions';
import { Button, Card, DataTable, ErrorBanner, Field, Loading, Modal, Notice, PageHeader, StatusBadge } from '../components/ui';
import { ParticipantsForm } from '../components/forms/ParticipantsForm';
import { today, useFormat } from '../lib/format';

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
  const [notice, setNotice] = useState<string | null>((location.state as { created?: boolean } | null)?.created ? t('booking.created') : null);
  const [editing, setEditing] = useState(false);

  const res = useQuery({ queryKey: ['reservation', id], queryFn: () => api.get<Reservation>(`/api/reservations/${id}`) });
  const refresh = () => {
    qc.invalidateQueries({ queryKey: ['reservation', id] });
    qc.invalidateQueries({ queryKey: ['reservations'] });
    qc.invalidateQueries({ queryKey: ['availability'] });
  };

  const run = async (action: Action, withReason: boolean) => {
    setBusy(action);
    setError(null);
    setNotice(null);
    try {
      await api.post(`/api/reservations/${id}/${action}`, withReason ? { reason: reason || null } : undefined);
      setPending(null);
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
  const actions = (ACTIONS[r.status] ?? []).filter((a) => can(a.perm));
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
            {r.canModify && can(P.reservationUpdate) ? <Button onClick={() => setEditing(true)}>{t('common.edit')}</Button> : null}
            {actions.map((a) => (
              <Button
                key={a.action}
                variant={a.variant}
                busy={busy === a.action}
                onClick={() => (a.reason ? setPending(a.action) : run(a.action, false))}
              >
                {t(`reservation.action.${a.action}`)}
              </Button>
            ))}
          </>
        }
      />
      {notice ? <Notice>{notice}</Notice> : null}
      <ErrorBanner error={error} />
      {!r.canModify && ['REQUESTED', 'CONFIRMED'].includes(r.status) && can(P.reservationUpdate) ? (
        <div className="alert alert-info">{t('reservation.windowClosed')}</div>
      ) : null}

      <div className="grid-2">
        <Card title={t('reservation.summary')}>
          <dl className="details">
            <dt>{t('companyType.OPERATOR')}</dt>
            <dd>{r.operatorName}</dd>
            <dt>{t('companyType.RESERVANT')}</dt>
            <dd>
              {r.reservantName} · {r.branchName}
            </dd>
            <dt>{t('reservation.people')}</dt>
            <dd>{r.numberOfParticipants}</dd>
            <dt>{t('reservation.unitPrice')}</dt>
            <dd>{fmt.money(r.unitPrice, r.currencyCode)}</dd>
            <dt>{t('reservation.total')}</dt>
            <dd>
              <strong>{fmt.money(r.totalPrice, r.currencyCode)}</strong>
            </dd>
            <dt>{t('alliance.commission')}</dt>
            <dd>
              {fmt.money(r.commissionAmount, r.commissionCurrencyCode)}{' '}
              <span className="muted">
                ({r.commissionType === 'PERCENTAGE'
                  ? `${r.commissionValue}%`
                  : t('alliance.perPerson', { amount: fmt.money(r.commissionValue, r.commissionCurrencyCode) })}
                )
              </span>
            </dd>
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
              <Button variant={pendingDef.variant === 'secondary' ? 'primary' : pendingDef.variant} busy={busy !== null} onClick={() => run(pendingDef.action, true)}>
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
  const [error, setError] = useState<unknown>(null);
  const tour = useQuery({ queryKey: ['tour', r.tourId], queryFn: () => api.get<Tour>(`/api/tours/${r.tourId}`) });

  const save = async (participants: Participant[]) => {
    setError(null);
    try {
      await api.put(`/api/reservations/${r.reservationId}`, { tourScheduleId: scheduleId, tourDate: date, participants });
      onDone();
    } catch (e) {
      setError(e);
    }
  };

  return (
    <div className="form">
      {r.status === 'CONFIRMED' ? <div className="alert alert-info">{t('reservation.editConfirmedHelp')}</div> : null}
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
      </div>
      <ParticipantsForm initial={r.participants} submitLabel={t('common.save')} onSubmit={save} onCancel={onCancel} />
    </div>
  );
}
