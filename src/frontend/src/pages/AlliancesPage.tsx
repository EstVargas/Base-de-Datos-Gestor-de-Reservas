import { useState } from 'react';
import { useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { z } from 'zod';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api } from '../api/client';
import type { Alliance, AllianceInput, CompanyOption, Paged, TourCommission, TourSummary } from '../api/types';
import { useAuth } from '../auth/AuthContext';
import { P } from '../auth/permissions';
import { Button, DataTable, ErrorBanner, Field, Loading, Modal, PageHeader, StatusChanger } from '../components/ui';
import { AllianceAlerts } from '../components/AllianceAlerts';
import { CurrencyInput } from '../components/inputs';
import { applyServerErrors } from '../lib/forms';
import { addDays, today, useFormat } from '../lib/format';
import { currency } from '../lib/validation';

export function AlliancesPage() {
  const { t } = useTranslation();
  const { can, isSuperAdmin, user } = useAuth();
  const fmt = useFormat();
  const qc = useQueryClient();
  const [status, setStatus] = useState('');
  const [form, setForm] = useState<Alliance | 'new' | null>(null);
  const [tourCommissions, setTourCommissions] = useState<Alliance | null>(null);

  const list = useQuery({
    queryKey: ['alliances', status],
    queryFn: () => api.get<Alliance[]>('/api/alliances', { status }),
  });
  const refresh = () => qc.invalidateQueries({ queryKey: ['alliances'] });
  const canManage = (a?: Alliance) =>
    can(P.companyUpdate) && (isSuperAdmin || !a || a.operatorCompanyId === user?.companyId);
  // Solo la reservante contesta una alianza pendiente; ni el Super Admin puede aceptar por ella.
  const canAnswer = (a: Alliance) => a.status === 'PENDING' && can(P.companyUpdate) && a.reservantCompanyId === user?.companyId;
  const answer = useMutation({
    mutationFn: ({ a, action }: { a: Alliance; action: 'accept' | 'reject' | 'withdraw' }) =>
      action === 'withdraw'
        ? api.del(`/api/alliances/${a.allianceId}`)
        : api.post(`/api/alliances/${a.allianceId}/${action}`, action === 'accept' ? { termsToken: a.termsToken } : undefined),
    // También si falla: si las condiciones cambiaron, la tabla muestra las nuevas.
    onSettled: () => qc.invalidateQueries(),
  });
  // Solo la operadora (o el Super Admin) crea alianzas.
  const canCreate = can(P.companyUpdate) && (isSuperAdmin || user?.companyId != null);

  return (
    <>
      <PageHeader
        title={t('nav.alliances')}
        subtitle={t('alliance.subtitle')}
        actions={
          canCreate ? (
            <Button variant="primary" onClick={() => setForm('new')}>
              + {t('alliance.new')}
            </Button>
          ) : null
        }
      />
      <AllianceAlerts />
      <div className="filters">
        <select value={status} onChange={(e) => setStatus(e.target.value)}>
          <option value="">{t('common.allStatuses')}</option>
          {['PENDING', 'ACTIVE', 'SUSPENDED', 'FINISHED', 'REJECTED'].map((s) => (
            <option key={s} value={s}>
              {t(`status.${s}`)}
            </option>
          ))}
        </select>
      </div>
      <ErrorBanner error={list.error ?? answer.error} />
      {list.isPending ? (
        <Loading />
      ) : (
        <DataTable
          rows={list.data ?? []}
          rowKey={(a) => a.allianceId}
          empty={t('alliance.empty')}
          columns={[
            { header: t('companyType.OPERATOR'), cell: (a) => <strong>{a.operatorName}</strong> },
            { header: t('companyType.RESERVANT'), cell: (a) => a.reservantName },
            {
              header: t('alliance.commission'),
              cell: (a) => (
                <>
                  {a.commissionType === 'PERCENTAGE'
                    ? `${a.commissionValue}%`
                    : t('alliance.perPerson', { amount: fmt.money(a.commissionValue, a.currencyCode) })}
                  <div className="muted small">
                    {a.currencyMode === 'EXCHANGE_RATE'
                      ? `${a.currencyCode} + ${a.secondaryCurrencyCode} · 1 ${a.secondaryCurrencyCode} = ${a.exchangeRate} ${a.currencyCode}`
                      : a.currencyCode}
                  </div>
                </>
              ),
            },
            {
              header: t('alliance.byTour'),
              cell: (a) =>
                a.tourCommissions.length === 0 ? (
                  <span className="muted">—</span>
                ) : (
                  <span className="small">
                    {a.tourCommissions
                      .map((c) =>
                        `${c.tourName}: ${c.commissionType === 'PERCENTAGE' ? `${c.commissionValue}%` : fmt.money(c.commissionValue, a.currencyCode)}`,
                      )
                      .join(' · ')}
                  </span>
                ),
            },
            {
              header: t('alliance.credit'),
              cell: (a) =>
                a.creditEnabled
                  ? a.creditLimit !== null
                    ? t('alliance.creditUpTo', { amount: fmt.money(a.creditLimit, a.currencyCode) })
                    : t('alliance.creditNoLimit')
                  : t('alliance.noCredit'),
            },
            { header: t('alliance.validity'), cell: (a) => `${fmt.date(a.startDate)} – ${fmt.date(a.endDate)}` },
            {
              header: t('common.status'),
              cell: (a) => (
                <StatusChanger
                  current={a.status}
                  options={['ACTIVE', 'SUSPENDED', 'FINISHED']}
                  // Pendiente la contesta la reservante; finalizada o rechazada no se reabre.
                  disabled={!canManage(a) || !['ACTIVE', 'SUSPENDED'].includes(a.status)}
                  onChange={async (s) => {
                    await api.post(`/api/alliances/${a.allianceId}/status`, { status: s });
                    refresh();
                  }}
                />
              ),
            },
            {
              header: '',
              className: 'actions-cell',
              cell: (a) =>
                canAnswer(a) ? (
                  <>
                    <Button variant="primary" busy={answer.isPending} onClick={() => answer.mutate({ a, action: 'accept' })}>
                      {t('alliance.accept')}
                    </Button>
                    <Button variant="ghost" busy={answer.isPending} onClick={() => answer.mutate({ a, action: 'reject' })}>
                      {t('alliance.reject')}
                    </Button>
                  </>
                ) : canManage(a) && a.status !== 'REJECTED' ? (
                  <>
                    {a.status === 'PENDING' ? (
                      <Button variant="ghost" busy={answer.isPending} onClick={() => answer.mutate({ a, action: 'withdraw' })}>
                        {t('alliance.withdraw')}
                      </Button>
                    ) : null}
                    <Button variant="ghost" onClick={() => setTourCommissions(a)}>
                      {t('alliance.byTour')}
                    </Button>
                    <Button variant="ghost" onClick={() => setForm(a)}>
                      {t('common.edit')}
                    </Button>
                  </>
                ) : null,
            },
          ]}
        />
      )}
      <Modal title={form === 'new' ? t('alliance.new') : t('alliance.edit')} open={form !== null} onClose={() => setForm(null)}>
        {form !== null ? (
          <AllianceForm
            initial={form === 'new' ? undefined : form}
            onDone={() => {
              refresh();
              setForm(null);
            }}
            onCancel={() => setForm(null)}
          />
        ) : null}
      </Modal>
      <Modal title={t('alliance.byTourTitle')} open={tourCommissions !== null} onClose={() => setTourCommissions(null)}>
        {tourCommissions !== null ? (
          <TourCommissionsForm
            alliance={tourCommissions}
            onDone={() => {
              refresh();
              setTourCommissions(null);
            }}
            onCancel={() => setTourCommissions(null)}
          />
        ) : null}
      </Modal>
    </>
  );
}

/** Comisión distinta por tour dentro de la alianza. Los tours sin fila usan la comisión general. */
function TourCommissionsForm({ alliance, onDone, onCancel }: { alliance: Alliance; onDone: () => void; onCancel: () => void }) {
  const { t } = useTranslation();
  const [rows, setRows] = useState<TourCommission[]>(alliance.tourCommissions);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);
  const tours = useQuery({
    queryKey: ['tours', 'operator', alliance.operatorCompanyId],
    queryFn: () => api.get<Paged<TourSummary>>('/api/tours', { operatorCompanyId: alliance.operatorCompanyId, pageSize: 200 }),
    select: (d) => d.items,
  });
  const available = (tours.data ?? []).filter((x) => !rows.some((r) => r.tourId === x.tourId));
  const update = (i: number, patch: Partial<TourCommission>) => setRows(rows.map((r, j) => (j === i ? { ...r, ...patch } : r)));

  const save = async () => {
    setBusy(true);
    setError(null);
    try {
      await api.put(`/api/alliances/${alliance.allianceId}/tour-commissions`, rows.map((r) => ({ ...r, commissionValue: Number(r.commissionValue) })));
      onDone();
    } catch (e) {
      setError(e);
    } finally {
      setBusy(false);
    }
  };

  return (
    <div className="form">
      <p className="muted">{t('alliance.byTourHelp')}</p>
      <ErrorBanner error={error} />
      {rows.map((r, i) => (
        <div key={r.tourId} className="form-grid">
          <Field label={t('reservation.tour')}>
            <input value={r.tourName ?? (tours.data ?? []).find((x) => x.tourId === r.tourId)?.name ?? ''} readOnly />
          </Field>
          <Field label={t('alliance.commissionType')}>
            <select value={r.commissionType} onChange={(e) => update(i, { commissionType: e.target.value as TourCommission['commissionType'] })}>
              <option value="PERCENTAGE">{t('alliance.PERCENTAGE')}</option>
              <option value="FIXED">{t('alliance.FIXED')}</option>
            </select>
          </Field>
          <Field label={r.commissionType === 'PERCENTAGE' ? t('alliance.percent') : t('alliance.amountPerPerson')}>
            <input
              type="number"
              step="0.01"
              min="0"
              inputMode="decimal"
              value={r.commissionValue}
              onChange={(e) => update(i, { commissionValue: e.target.value as unknown as number })}
            />
          </Field>
          <div className="field">
            <span className="field-label">&nbsp;</span>
            <Button variant="ghost" onClick={() => setRows(rows.filter((_, j) => j !== i))}>
              {t('common.remove')}
            </Button>
          </div>
        </div>
      ))}
      {available.length > 0 ? (
        <Field label={t('alliance.addTour')}>
          <select
            value=""
            onChange={(e) => {
              const tour = available.find((x) => x.tourId === e.target.value);
              if (tour)
                setRows([...rows, { tourId: tour.tourId, tourName: tour.name, commissionType: alliance.commissionType, commissionValue: alliance.commissionValue }]);
            }}
          >
            <option value="">{t('common.choose')}</option>
            {available.map((x) => (
              <option key={x.tourId} value={x.tourId}>
                {x.name}
              </option>
            ))}
          </select>
        </Field>
      ) : null}
      <div className="form-actions">
        <Button onClick={onCancel}>{t('common.cancel')}</Button>
        <Button variant="primary" busy={busy} onClick={save}>
          {t('common.save')}
        </Button>
      </div>
    </div>
  );
}

function AllianceForm({ initial, onDone, onCancel }: { initial?: Alliance; onDone: () => void; onCancel: () => void }) {
  const { t } = useTranslation();
  const { isSuperAdmin } = useAuth();
  const [error, setError] = useState<unknown>(null);

  const operators = useQuery({
    queryKey: ['directory', 'OPERATOR'],
    queryFn: () => api.get<CompanyOption[]>('/api/companies/directory', { type: 'OPERATOR' }),
    enabled: isSuperAdmin,
  });
  const reservants = useQuery({
    queryKey: ['directory', 'RESERVANT'],
    queryFn: () => api.get<CompanyOption[]>('/api/companies/directory', { type: 'RESERVANT' }),
  });

  const schema = z
    .object({
      operatorCompanyId: isSuperAdmin ? z.string().min(1, t('validation.required')) : z.string().optional(),
      reservantCompanyId: z.string().min(1, t('validation.required')),
      commissionType: z.enum(['PERCENTAGE', 'FIXED']),
      commissionValue: z.coerce.number<string>().min(0, t('validation.notNegative')),
      currencyCode: currency(t),
      startDate: z.string().min(1, t('validation.required')),
      endDate: z.string().min(1, t('validation.required')),
      notes: z.string().optional(),
      creditEnabled: z.boolean(),
      creditLimit: z.string().optional(),
      settlementPeriod: z.enum(['WEEKLY', 'BIWEEKLY', 'MONTHLY']),
      currencyMode: z.enum(['FIXED', 'EXCHANGE_RATE']),
      secondaryCurrencyCode: z.string().optional(),
      exchangeRate: z.string().optional(),
    })
    .refine((v) => v.currencyMode !== 'EXCHANGE_RATE' || /^[A-Za-z]{3}$/.test(v.secondaryCurrencyCode ?? ''), {
      path: ['secondaryCurrencyCode'],
      message: t('validation.currency'),
    })
    .refine((v) => v.currencyMode !== 'EXCHANGE_RATE' || Number(v.exchangeRate) > 0, { path: ['exchangeRate'], message: t('validation.positive') })
    .refine((v) => v.currencyMode !== 'EXCHANGE_RATE' || !/\.\d{7,}$/.test(v.exchangeRate ?? ''), {
      path: ['exchangeRate'],
      message: t('validation.max6Decimals'),
    })
    .refine((v) => !v.creditLimit || Number(v.creditLimit) >= 0, { path: ['creditLimit'], message: t('validation.notNegative') })
    .refine((v) => v.commissionType !== 'PERCENTAGE' || v.commissionValue <= 100, {
      path: ['commissionValue'],
      message: t('validation.max100'),
    })
    .refine((v) => v.startDate <= v.endDate, { path: ['endDate'], message: t('validation.endAfterStart') });
  type In = z.input<typeof schema>;
  type Out = z.output<typeof schema>;

  const { register, handleSubmit, formState, watch, setError: setFieldError } = useForm<In, unknown, Out>({
    resolver: zodResolver(schema),
    defaultValues: {
      operatorCompanyId: initial?.operatorCompanyId ?? '',
      reservantCompanyId: initial?.reservantCompanyId ?? '',
      commissionType: initial?.commissionType ?? 'PERCENTAGE',
      commissionValue: String(initial?.commissionValue ?? 10),
      currencyCode: initial?.currencyCode ?? 'USD',
      startDate: initial?.startDate ?? today(),
      endDate: initial?.endDate ?? addDays(today(), 364),
      notes: initial?.notes ?? '',
      creditEnabled: initial?.creditEnabled ?? false,
      creditLimit: initial?.creditLimit != null ? String(initial.creditLimit) : '',
      settlementPeriod: initial?.settlementPeriod ?? 'MONTHLY',
      currencyMode: initial?.currencyMode ?? 'FIXED',
      secondaryCurrencyCode: initial?.secondaryCurrencyCode ?? '',
      exchangeRate: initial?.exchangeRate != null ? String(initial.exchangeRate) : '',
    },
  });
  const e = formState.errors;
  const type = watch('commissionType');
  const creditEnabled = watch('creditEnabled');
  const currencyMode = watch('currencyMode');
  const mainCurrency = watch('currencyCode');
  const secondaryCurrency = watch('secondaryCurrencyCode');
  // Decisión 2026-12-10: la moneda se elige al crear; después solo el Super Admin la cambia.
  const currencyLocked = !!initial && !isSuperAdmin;

  const save = useMutation({
    mutationFn: (v: AllianceInput) =>
      initial ? api.put<Alliance>(`/api/alliances/${initial.allianceId}`, v) : api.post<Alliance>('/api/alliances', v),
  });

  const submit = handleSubmit(async (v) => {
    setError(null);
    try {
      await save.mutateAsync({
        operatorCompanyId: v.operatorCompanyId || null,
        reservantCompanyId: v.reservantCompanyId,
        commissionType: v.commissionType,
        commissionValue: v.commissionValue,
        currencyCode: v.currencyCode.toUpperCase(),
        startDate: v.startDate,
        endDate: v.endDate,
        notes: v.notes || null,
        creditEnabled: v.creditEnabled,
        creditLimit: v.creditEnabled && v.creditLimit ? Number(v.creditLimit) : null,
        settlementPeriod: v.settlementPeriod,
        currencyMode: v.currencyMode,
        secondaryCurrencyCode: v.currencyMode === 'EXCHANGE_RATE' ? (v.secondaryCurrencyCode ?? '').toUpperCase() : null,
        exchangeRate: v.currencyMode === 'EXCHANGE_RATE' ? Number(v.exchangeRate) : null,
      });
      onDone();
    } catch (err) {
      if (!applyServerErrors(err, setFieldError, Object.keys(schema.shape))) setError(err);
    }
  });

  return (
    <form onSubmit={submit} noValidate className="form">
      {initial ? null : <p className="muted">{t('alliance.newHelp')}</p>}
      <ErrorBanner error={error} />
      <div className="form-grid">
        {isSuperAdmin ? (
          <Field label={t('companyType.OPERATOR')} error={e.operatorCompanyId?.message}>
            <select {...register('operatorCompanyId')}>
              <option value="">{t('common.choose')}</option>
              {(operators.data ?? []).map((c) => (
                <option key={c.companyId} value={c.companyId}>
                  {c.commercialName}
                </option>
              ))}
            </select>
          </Field>
        ) : null}
        <Field label={t('companyType.RESERVANT')} error={e.reservantCompanyId?.message}>
          <select {...register('reservantCompanyId')}>
            <option value="">{t('common.choose')}</option>
            {(reservants.data ?? []).map((c) => (
              <option key={c.companyId} value={c.companyId}>
                {c.commercialName}
              </option>
            ))}
          </select>
        </Field>
        <Field label={t('alliance.commissionType')} error={e.commissionType?.message}>
          <select {...register('commissionType')}>
            <option value="PERCENTAGE">{t('alliance.PERCENTAGE')}</option>
            <option value="FIXED">{t('alliance.FIXED')}</option>
          </select>
        </Field>
        <Field
          label={type === 'PERCENTAGE' ? t('alliance.percent') : t('alliance.amountPerPerson')}
          error={e.commissionValue?.message}
        >
          <input type="number" step="0.01" min="0" inputMode="decimal" {...register('commissionValue')} />
        </Field>
        {currencyLocked && initial ? (
          // Bloqueado para quien no es Super Admin: se muestra como texto y se envían los valores actuales.
          <Field label={t('alliance.currencyMode')} hint={t('alliance.currencyLocked')} wide>
            <input
              readOnly
              value={
                initial.currencyMode === 'EXCHANGE_RATE'
                  ? `${t('alliance.currencyModes.EXCHANGE_RATE')}: ${initial.currencyCode} + ${initial.secondaryCurrencyCode} (1 ${initial.secondaryCurrencyCode} = ${initial.exchangeRate} ${initial.currencyCode})`
                  : `${t('alliance.currencyModes.FIXED')}: ${initial.currencyCode}`
              }
            />
          </Field>
        ) : (
          <>
            <Field label={t('alliance.currencyMode')} error={e.currencyMode?.message}>
              <select {...register('currencyMode')}>
                <option value="FIXED">{t('alliance.currencyModes.FIXED')}</option>
                <option value="EXCHANGE_RATE">{t('alliance.currencyModes.EXCHANGE_RATE')}</option>
              </select>
            </Field>
            <Field label={t('alliance.mainCurrency')} error={e.currencyCode?.message}>
              <CurrencyInput {...register('currencyCode')} />
            </Field>
            {currencyMode === 'EXCHANGE_RATE' ? (
              <>
                <Field label={t('alliance.secondaryCurrency')} error={e.secondaryCurrencyCode?.message}>
                  <CurrencyInput {...register('secondaryCurrencyCode')} />
                </Field>
                <Field
                  label={t('alliance.exchangeRate')}
                  error={e.exchangeRate?.message}
                  hint={t('alliance.exchangeRateHint', { secondary: (secondaryCurrency || '?').toUpperCase(), main: (mainCurrency || '?').toUpperCase() })}
                >
                  <input type="number" step="0.000001" min="0" inputMode="decimal" {...register('exchangeRate')} />
                </Field>
              </>
            ) : null}
          </>
        )}
        <Field label={t('alliance.startDate')} error={e.startDate?.message}>
          <input type="date" {...register('startDate')} />
        </Field>
        <Field label={t('alliance.endDate')} error={e.endDate?.message}>
          <input type="date" {...register('endDate')} />
        </Field>
        <Field label={t('alliance.settlementPeriod')} error={e.settlementPeriod?.message}>
          <select {...register('settlementPeriod')}>
            {(['WEEKLY', 'BIWEEKLY', 'MONTHLY'] as const).map((p) => (
              <option key={p} value={p}>
                {t(`alliance.period.${p}`)}
              </option>
            ))}
          </select>
        </Field>
        <span />
        <label className="checkbox-row">
          <input type="checkbox" {...register('creditEnabled')} /> {t('alliance.allowCredit')}
        </label>
        {creditEnabled ? (
          <Field label={t('alliance.creditLimit')} hint={t('alliance.creditLimitHint')} error={e.creditLimit?.message}>
            <input type="number" step="0.01" min="0" inputMode="decimal" {...register('creditLimit')} />
          </Field>
        ) : (
          <span />
        )}
        <Field label={t('common.notes')} error={e.notes?.message} wide>
          <textarea rows={2} {...register('notes')} />
        </Field>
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
