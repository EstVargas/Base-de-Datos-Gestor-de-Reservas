import { useState } from 'react';
import { useNavigate, useParams } from 'react-router';
import { useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { z } from 'zod';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api } from '../api/client';
import type { CalendarException, CancellationPolicy, CancellationRule, Schedule, ScheduleDays, ScheduleInput, Tour } from '../api/types';
import { useAuth } from '../auth/AuthContext';
import { P } from '../auth/permissions';
import { Button, Card, DataTable, ErrorBanner, Field, Loading, Modal, PageHeader, StatusChanger } from '../components/ui';
import { CurrencyInput } from '../components/inputs';
import { WEEK_DAYS } from '../lib/constants';
import { applyServerErrors } from '../lib/forms';
import { today, useFormat } from '../lib/format';
import { currency } from '../lib/validation';
import { TourForm, formatDuration } from './ToursPage';
import { TourInclusionList } from '../components/forms/Inclusions';
import { PolicySummary } from './BookPage';

export function TourDetailPage() {
  const { id = '' } = useParams();
  const { t } = useTranslation();
  const { can, isSuperAdmin, user } = useAuth();
  const fmt = useFormat();
  const navigate = useNavigate();
  const qc = useQueryClient();
  const [editing, setEditing] = useState(false);
  const [scheduleForm, setScheduleForm] = useState<Schedule | 'new' | null>(null);
  const [exceptionsFor, setExceptionsFor] = useState<Schedule | null>(null);
  const [editingPolicy, setEditingPolicy] = useState(false);
  const [error, setError] = useState<unknown>(null);

  const tour = useQuery({ queryKey: ['tour', id], queryFn: () => api.get<Tour>(`/api/tours/${id}`) });
  const refresh = () => {
    qc.invalidateQueries({ queryKey: ['tour', id] });
    qc.invalidateQueries({ queryKey: ['tours'] });
  };

  if (tour.isPending) return <Loading />;
  if (!tour.data) return <ErrorBanner error={tour.error} />;
  const x = tour.data;
  const isOwner = isSuperAdmin || x.operatorCompanyId === user?.companyId;
  const tourStatuses = ['ACTIVE', 'INACTIVE', 'BLOCKED'].filter(
    (s) => s === x.status || (s === 'ACTIVE' ? can(P.tourPublish) : s === 'INACTIVE' ? can(P.tourArchive) : can(P.tourUpdate)),
  );

  const dayNames = (d: ScheduleDays) => {
    const on = WEEK_DAYS.filter((k) => d[k]);
    return on.length === 7 ? t('days.everyDay') : on.map((k) => t(`days.short.${k}`)).join(', ');
  };

  return (
    <>
      <PageHeader
        title={x.name}
        subtitle={`${x.code} · ${formatDuration(x.durationMinutes, t)} · ${x.operatorName}`}
        actions={
          isOwner ? (
            <>
              {can(P.tourDelete) ? (
                <Button
                  variant="danger"
                  onClick={async () => {
                    if (!window.confirm(t('tour.confirmDelete', { name: x.name }))) return;
                    setError(null);
                    try {
                      await api.del(`/api/tours/${id}`);
                      qc.invalidateQueries({ queryKey: ['tours'] });
                      navigate('/tours');
                    } catch (e) {
                      setError(e);
                    }
                  }}
                >
                  {t('common.delete')}
                </Button>
              ) : null}
              {can(P.tourUpdate) ? (
                <Button variant="primary" onClick={() => setEditing(true)}>
                  {t('common.edit')}
                </Button>
              ) : null}
            </>
          ) : null
        }
      />
      <ErrorBanner error={error} />
      {x.status !== 'ACTIVE' && isOwner ? <div className="alert alert-info">{t('tour.notPublishedHelp')}</div> : null}

      <div className="stack">
        <Card title={t('tour.details')}>
          <dl className="details">
            <dt>{t('common.status')}</dt>
            <dd>
              <StatusChanger
                current={x.status}
                options={tourStatuses}
                disabled={!isOwner}
                onChange={async (status) => {
                  await api.post(`/api/tours/${id}/status`, { status });
                  refresh();
                }}
              />
            </dd>
            <dt>{t('common.timeZone')}</dt>
            <dd>{x.timeZoneId}</dd>
            <dt>{t('tour.description')}</dt>
            <dd className="pre">{x.description || '—'}</dd>
            <dt>{t('tour.restrictions')}</dt>
            <dd className="pre">{x.restrictions || '—'}</dd>
            <dt>{t('tour.recommendations')}</dt>
            <dd className="pre">{x.recommendations || '—'}</dd>
            <dt>{t('inclusion.title')}</dt>
            <dd>
              <TourInclusionList inclusions={x.inclusions} />
            </dd>
            <dt>{t('pickup.title')}</dt>
            <dd>{x.offersPickup ? t('tour.pickupYes') : t('tour.pickupNo')}</dd>
            <dt>{t('tour.meetingPoint')}</dt>
            <dd>{x.operatorAddress || '—'}</dd>
          </dl>
        </Card>

        <Card
          title={t('policy.title')}
          actions={isOwner && can(P.tourUpdate) ? <Button onClick={() => setEditingPolicy(true)}>{t('common.edit')}</Button> : null}
        >
          <p>
            <PolicySummary policy={x.cancellationPolicy} />
          </p>
          <p className="muted small">{t('policy.help')}</p>
        </Card>

        <Card
          title={t('schedule.title')}
          actions={isOwner && can(P.scheduleCreate) ? <Button onClick={() => setScheduleForm('new')}>+ {t('schedule.new')}</Button> : null}
        >
          <DataTable
            rows={[...x.schedules].sort((a, b) => a.startTime.localeCompare(b.startTime))}
            rowKey={(s) => s.tourScheduleId}
            empty={t('schedule.empty')}
            columns={[
              {
                header: t('schedule.time'),
                cell: (s) => (
                  <>
                    <strong>{s.startTime}</strong>
                    <div className="muted small">{dayNames(s.days)}</div>
                  </>
                ),
              },
              { header: t('schedule.capacity'), cell: (s) => s.capacity },
              { header: t('schedule.price'), cell: (s) => fmt.money(s.price, s.currencyCode) },
              {
                header: t('common.status'),
                cell: (s) => (
                  <StatusChanger
                    current={s.status}
                    options={['ACTIVE', 'BLOCKED', 'INACTIVE'].filter(
                      (o) => o === s.status || (o === 'BLOCKED' ? can(P.scheduleBlock) : o === 'ACTIVE' ? can(P.scheduleUnblock) : can(P.scheduleUpdate)),
                    )}
                    disabled={!isOwner}
                    onChange={async (status) => {
                      await api.post(`/api/schedules/${s.tourScheduleId}/status`, { status });
                      refresh();
                    }}
                  />
                ),
              },
              {
                header: '',
                className: 'actions-cell',
                cell: (s) =>
                  isOwner ? (
                    <div className="row-actions">
                      <Button variant="ghost" onClick={() => setExceptionsFor(s)}>
                        {t('schedule.closedDates')}
                      </Button>
                      {can(P.scheduleUpdate) ? (
                        <Button variant="ghost" onClick={() => setScheduleForm(s)}>
                          {t('common.edit')}
                        </Button>
                      ) : null}
                      {can(P.scheduleDelete) ? (
                        <Button
                          variant="ghost"
                          onClick={async () => {
                            if (!window.confirm(t('schedule.confirmDelete', { time: s.startTime }))) return;
                            setError(null);
                            try {
                              await api.del(`/api/schedules/${s.tourScheduleId}`);
                              refresh();
                            } catch (e) {
                              setError(e);
                            }
                          }}
                        >
                          {t('common.delete')}
                        </Button>
                      ) : null}
                    </div>
                  ) : null,
              },
            ]}
          />
        </Card>
      </div>

      <Modal title={t('policy.title')} open={editingPolicy} onClose={() => setEditingPolicy(false)}>
        {editingPolicy ? (
          <PolicyForm
            tourId={id}
            initial={x.cancellationPolicy}
            onDone={() => {
              setEditingPolicy(false);
              refresh();
            }}
            onCancel={() => setEditingPolicy(false)}
          />
        ) : null}
      </Modal>

      <Modal title={t('tour.edit')} open={editing} onClose={() => setEditing(false)}>
        {editing ? (
          <TourForm
            initial={x}
            onSaved={() => {
              refresh();
              setEditing(false);
            }}
            onCancel={() => setEditing(false)}
          />
        ) : null}
      </Modal>
      <Modal title={scheduleForm === 'new' ? t('schedule.new') : t('schedule.edit')} open={scheduleForm !== null} onClose={() => setScheduleForm(null)}>
        {scheduleForm !== null ? (
          <ScheduleForm
            tourId={id}
            initial={scheduleForm === 'new' ? undefined : scheduleForm}
            onDone={() => {
              refresh();
              setScheduleForm(null);
            }}
            onCancel={() => setScheduleForm(null)}
          />
        ) : null}
      </Modal>
      <Modal
        title={exceptionsFor ? t('schedule.closedDatesFor', { time: exceptionsFor.startTime }) : ''}
        open={exceptionsFor !== null}
        onClose={() => setExceptionsFor(null)}
      >
        {exceptionsFor ? <ExceptionsPanel schedule={exceptionsFor} /> : null}
      </Modal>
    </>
  );
}

function ScheduleForm({ tourId, initial, onDone, onCancel }: { tourId: string; initial?: Schedule; onDone: () => void; onCancel: () => void }) {
  const { t } = useTranslation();
  const [error, setError] = useState<unknown>(null);
  const schema = z
    .object({
      startTime: z.string().regex(/^([01]\d|2[0-3]):[0-5]\d$/, t('validation.time')),
      capacity: z.coerce.number<string>().int().min(1, t('validation.positive')),
      price: z.coerce.number<string>().min(0, t('validation.notNegative')),
      currencyCode: currency(t),
      days: z.object(Object.fromEntries(WEEK_DAYS.map((d) => [d, z.boolean()])) as Record<(typeof WEEK_DAYS)[number], z.ZodBoolean>),
      priceChangeReason: z.string().optional(),
    })
    .refine((v) => Object.values(v.days).some(Boolean), { path: ['days'], message: t('validation.pickDay') });
  type In = z.input<typeof schema>;
  type Out = z.output<typeof schema>;
  const { register, handleSubmit, formState, watch, setValue, setError: setFieldError } = useForm<In, unknown, Out>({
    resolver: zodResolver(schema),
    defaultValues: {
      startTime: initial?.startTime ?? '08:00',
      capacity: String(initial?.capacity ?? 10),
      price: String(initial?.price ?? 0),
      currencyCode: initial?.currencyCode ?? 'USD',
      days: initial?.days ?? (Object.fromEntries(WEEK_DAYS.map((d) => [d, true])) as unknown as ScheduleDays),
      priceChangeReason: '',
    },
  });
  const e = formState.errors;
  const price = watch('price');
  const priceChanged = !!initial && Number(price) !== initial.price;

  const submit = handleSubmit(async (v) => {
    setError(null);
    const body: ScheduleInput = { ...v, currencyCode: v.currencyCode.toUpperCase(), priceChangeReason: v.priceChangeReason || null };
    try {
      if (initial) await api.put(`/api/schedules/${initial.tourScheduleId}`, body);
      else await api.post(`/api/tours/${tourId}/schedules`, body);
      onDone();
    } catch (err) {
      if (!applyServerErrors(err, setFieldError, Object.keys(schema.shape))) setError(err);
    }
  });

  return (
    <form onSubmit={submit} noValidate className="form">
      <ErrorBanner error={error} />
      <div className="form-grid">
        <Field label={t('schedule.time')} error={e.startTime?.message} hint={t('schedule.timeHint')}>
          <input type="time" {...register('startTime')} />
        </Field>
        <Field label={t('schedule.capacity')} error={e.capacity?.message} hint={t('schedule.capacityHint')}>
          <input type="number" min={1} inputMode="numeric" {...register('capacity')} />
        </Field>
        <Field label={t('schedule.price')} error={e.price?.message} hint={t('schedule.priceHint')}>
          <input type="number" min={0} step="0.01" inputMode="decimal" {...register('price')} />
        </Field>
        <Field label={t('common.currency')} error={e.currencyCode?.message}>
          <CurrencyInput {...register('currencyCode')} />
        </Field>
        <fieldset className="field field-wide days">
          <legend className="field-label">{t('schedule.days')}</legend>
          <div className="day-picks">
            {WEEK_DAYS.map((d) => (
              <label key={d} className="day-pick">
                <input type="checkbox" {...register(`days.${d}`)} />
                <span>{t(`days.short.${d}`)}</span>
              </label>
            ))}
            <button
              type="button"
              className="link-btn"
              onClick={() => WEEK_DAYS.forEach((d) => setValue(`days.${d}`, true, { shouldValidate: true }))}
            >
              {t('days.everyDay')}
            </button>
          </div>
          {e.days?.message || e.days?.root?.message ? <span className="field-error">{e.days?.message ?? e.days?.root?.message}</span> : null}
        </fieldset>
        {priceChanged ? (
          <Field label={t('schedule.priceChangeReason')} error={e.priceChangeReason?.message} wide>
            <input {...register('priceChangeReason')} />
          </Field>
        ) : null}
      </div>
      <div className="form-actions">
        <Button onClick={onCancel}>{t('common.cancel')}</Button>
        <Button type="submit" variant="primary" busy={formState.isSubmitting}>
          {t('common.save')}
        </Button>
      </div>
    </form>
  );
}

function ExceptionsPanel({ schedule }: { schedule: Schedule }) {
  const { t } = useTranslation();
  const { can } = useAuth();
  const fmt = useFormat();
  const qc = useQueryClient();
  const [date, setDate] = useState(today(1));
  const [type, setType] = useState<CalendarException['type']>('BLOCKED');
  const [reason, setReason] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);
  const key = ['exceptions', schedule.tourScheduleId];
  const list = useQuery({
    queryKey: key,
    queryFn: () => api.get<CalendarException[]>(`/api/schedules/${schedule.tourScheduleId}/exceptions`, { from: today() }),
  });
  const canEdit = can(P.scheduleBlock) || can(P.scheduleUpdate);

  return (
    <div className="form">
      <p className="muted">{t('schedule.closedDatesHelp')}</p>
      <ErrorBanner error={error} />
      {canEdit ? (
        <form
          className="inline-form"
          onSubmit={async (e) => {
            e.preventDefault();
            setBusy(true);
            setError(null);
            try {
              await api.post(`/api/schedules/${schedule.tourScheduleId}/exceptions`, { date, type, reason: reason || null });
              setReason('');
              qc.invalidateQueries({ queryKey: key });
            } catch (err) {
              setError(err);
            } finally {
              setBusy(false);
            }
          }}
        >
          <Field label={t('common.date')}>
            <input type="date" min={today()} value={date} onChange={(e) => setDate(e.target.value)} required />
          </Field>
          <Field label={t('schedule.reasonType')}>
            <select value={type} onChange={(e) => setType(e.target.value as CalendarException['type'])}>
              {(['BLOCKED', 'HOLIDAY', 'SUSPENDED'] as const).map((k) => (
                <option key={k} value={k}>
                  {t(`exceptionType.${k}`)}
                </option>
              ))}
            </select>
          </Field>
          <Field label={t('common.notes')}>
            <input value={reason} onChange={(e) => setReason(e.target.value)} />
          </Field>
          <Button type="submit" variant="primary" busy={busy}>
            {t('schedule.closeDate')}
          </Button>
        </form>
      ) : null}
      {list.isPending ? (
        <Loading />
      ) : (
        <DataTable
          rows={list.data ?? []}
          rowKey={(x) => x.operationCalendarExceptionId}
          empty={t('schedule.noClosedDates')}
          columns={[
            { header: t('common.date'), cell: (x) => fmt.date(x.date) },
            { header: t('schedule.reasonType'), cell: (x) => t(`exceptionType.${x.type}`) },
            { header: t('common.notes'), cell: (x) => x.reason ?? '—' },
            {
              header: '',
              className: 'actions-cell',
              cell: (x) =>
                canEdit ? (
                  <Button
                    variant="ghost"
                    onClick={async () => {
                      setError(null);
                      try {
                        await api.del(`/api/schedules/${schedule.tourScheduleId}/exceptions/${x.operationCalendarExceptionId}`);
                        qc.invalidateQueries({ queryKey: key });
                      } catch (err) {
                        setError(err);
                      }
                    }}
                  >
                    {t('schedule.reopen')}
                  </Button>
                ) : null,
            },
          ]}
        />
      )}
    </div>
  );
}

/** Reglas: cancelar con X horas o más de anticipación cobra Y % del total. Las reservas hechas conservan la política de cuando se hicieron. */
function PolicyForm({ tourId, initial, onDone, onCancel }: { tourId: string; initial: CancellationPolicy; onDone: () => void; onCancel: () => void }) {
  const { t } = useTranslation();
  const [noShow, setNoShow] = useState(String(initial.noShowPenaltyPercent));
  const [rules, setRules] = useState<{ minHoursBefore: string; penaltyPercent: string }[]>(
    initial.rules.map((r) => ({ minHoursBefore: String(r.minHoursBefore), penaltyPercent: String(r.penaltyPercent) })),
  );
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);
  const update = (i: number, patch: Partial<(typeof rules)[number]>) => setRules(rules.map((r, j) => (j === i ? { ...r, ...patch } : r)));

  const save = async () => {
    setBusy(true);
    setError(null);
    try {
      const body: CancellationPolicy = {
        noShowPenaltyPercent: Number(noShow),
        rules: rules.map((r): CancellationRule => ({ minHoursBefore: Number(r.minHoursBefore), penaltyPercent: Number(r.penaltyPercent) })),
      };
      await api.put(`/api/tours/${tourId}/cancellation-policy`, body);
      onDone();
    } catch (e) {
      setError(e);
    } finally {
      setBusy(false);
    }
  };

  return (
    <div className="form">
      <p className="muted">{t('policy.formHelp')}</p>
      <ErrorBanner error={error} />
      {rules.map((r, i) => (
        <div key={i} className="form-grid">
          <Field label={t('policy.hoursBefore')}>
            <input type="number" min="0" step="1" value={r.minHoursBefore} onChange={(e) => update(i, { minHoursBefore: e.target.value })} />
          </Field>
          <Field label={t('policy.penaltyPercent')}>
            <input type="number" min="0" max="100" step="0.01" value={r.penaltyPercent} onChange={(e) => update(i, { penaltyPercent: e.target.value })} />
          </Field>
          <div className="field">
            <span className="field-label">&nbsp;</span>
            <Button variant="ghost" onClick={() => setRules(rules.filter((_, j) => j !== i))}>
              {t('common.remove')}
            </Button>
          </div>
        </div>
      ))}
      <Button variant="ghost" onClick={() => setRules([...rules, { minHoursBefore: '24', penaltyPercent: '50' }])}>
        + {t('policy.addRule')}
      </Button>
      <div className="form-grid">
        <Field label={t('policy.noShowPercent')}>
          <input type="number" min="0" max="100" step="0.01" value={noShow} onChange={(e) => setNoShow(e.target.value)} />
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
