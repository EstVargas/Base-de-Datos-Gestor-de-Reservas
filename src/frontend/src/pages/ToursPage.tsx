import { useState } from 'react';
import { useNavigate } from 'react-router';
import { useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { z } from 'zod';
import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import type { TFunction } from 'i18next';
import { api } from '../api/client';
import type { CompanyOption, Paged, Tour, TourInclusionInput, TourInput, TourSummary } from '../api/types';
import { TourInclusionList, TourInclusionsPicker } from '../components/forms/Inclusions';
import { useAuth } from '../auth/AuthContext';
import { P } from '../auth/permissions';
import { Button, DataTable, ErrorBanner, Field, Loading, Modal, PageHeader, Pager, StatusBadge } from '../components/ui';
import { applyServerErrors } from '../lib/forms';
import { code, required } from '../lib/validation';

export function formatDuration(minutes: number, t: TFunction) {
  const h = Math.floor(minutes / 60);
  const m = minutes % 60;
  if (h && m) return t('tour.hoursMinutes', { h, m });
  if (h) return t('tour.hours', { count: h });
  return t('tour.minutes', { count: m });
}

export function ToursPage() {
  const { t } = useTranslation();
  const { can, isSuperAdmin, user } = useAuth();
  const navigate = useNavigate();
  const qc = useQueryClient();
  const [search, setSearch] = useState('');
  const [page, setPage] = useState(1);
  const [creating, setCreating] = useState(false);

  // La operadora ve sus tours (en cualquier estado). El Super Admin ve todos.
  const operatorCompanyId = isSuperAdmin ? undefined : (user?.companyId ?? undefined);
  const list = useQuery({
    queryKey: ['tours', { search, page, operatorCompanyId }],
    queryFn: () => api.get<Paged<TourSummary>>('/api/tours', { search, page, pageSize: 25, operatorCompanyId }),
    placeholderData: keepPreviousData,
  });

  return (
    <>
      <PageHeader
        title={t('nav.tours')}
        subtitle={t('tour.listSubtitle')}
        actions={
          can(P.tourCreate) ? (
            <Button variant="primary" onClick={() => setCreating(true)}>
              + {t('tour.new')}
            </Button>
          ) : null
        }
      />
      <div className="filters">
        <input
          type="search"
          placeholder={t('common.search')}
          value={search}
          onChange={(e) => {
            setSearch(e.target.value);
            setPage(1);
          }}
        />
      </div>
      <ErrorBanner error={list.error} />
      {list.isPending ? (
        <Loading />
      ) : list.data ? (
        <>
          <DataTable
            rows={list.data.items}
            rowKey={(x) => x.tourId}
            onRowClick={(x) => navigate(`/tours/${x.tourId}`)}
            empty={t('tour.empty')}
            columns={[
              {
                header: t('common.name'),
                cell: (x) => (
                  <>
                    <strong>{x.name}</strong>
                    <div className="muted small">{x.code}</div>
                  </>
                ),
              },
              ...(isSuperAdmin ? [{ header: t('companyType.OPERATOR'), cell: (x: TourSummary) => x.operatorName }] : []),
              { header: t('tour.duration'), cell: (x) => formatDuration(x.durationMinutes, t) },
              { header: t('common.status'), cell: (x) => <StatusBadge status={x.status} /> },
            ]}
          />
          <Pager page={list.data.page} pageSize={list.data.pageSize} total={list.data.total} onPage={setPage} />
        </>
      ) : null}
      <Modal title={t('tour.new')} open={creating} onClose={() => setCreating(false)}>
        {creating ? (
          <TourForm
            onSaved={(tour) => {
              qc.invalidateQueries({ queryKey: ['tours'] });
              setCreating(false);
              navigate(`/tours/${tour.tourId}`);
            }}
            onCancel={() => setCreating(false)}
          />
        ) : null}
      </Modal>
    </>
  );
}

export function TourForm({ initial, onSaved, onCancel }: { initial?: Tour; onSaved: (t: Tour) => void; onCancel: () => void }) {
  const { t } = useTranslation();
  const { isSuperAdmin, can, user } = useAuth();
  const [error, setError] = useState<unknown>(null);
  // Solo el administrador marca lo que incluye el tour (permiso tour.includes).
  const canIncludes = can(P.tourIncludes);
  const [inclusions, setInclusions] = useState<TourInclusionInput[]>(
    (initial?.inclusions ?? []).map((i) => ({ inclusionItemId: i.inclusionItemId, details: i.details })),
  );
  const operators = useQuery({
    queryKey: ['directory', 'OPERATOR'],
    queryFn: () => api.get<CompanyOption[]>('/api/companies/directory', { type: 'OPERATOR' }),
    enabled: isSuperAdmin && !initial,
  });
  const schema = z.object({
    operatorCompanyId: isSuperAdmin && !initial ? z.string().min(1, t('validation.required')) : z.string().optional(),
    code: code(t),
    name: required(t),
    description: z.string().optional(),
    durationMinutes: z.coerce.number<string>().int().min(1, t('validation.positive')),
    restrictions: z.string().optional(),
    recommendations: z.string().optional(),
    offersPickup: z.boolean(),
  });
  type In = z.input<typeof schema>;
  type Out = z.output<typeof schema>;
  const { register, handleSubmit, formState, setError: setFieldError, watch } = useForm<In, unknown, Out>({
    resolver: zodResolver(schema),
    defaultValues: {
      operatorCompanyId: initial?.operatorCompanyId ?? '',
      code: initial?.code ?? '',
      name: initial?.name ?? '',
      description: initial?.description ?? '',
      durationMinutes: String(initial?.durationMinutes ?? 120),
      restrictions: initial?.restrictions ?? '',
      recommendations: initial?.recommendations ?? '',
      offersPickup: initial?.offersPickup ?? false,
    },
  });
  const e = formState.errors;
  const submit = handleSubmit(async (v) => {
    setError(null);
    const body: TourInput = {
      operatorCompanyId: v.operatorCompanyId || null,
      code: v.code,
      name: v.name,
      description: v.description || null,
      durationMinutes: v.durationMinutes,
      restrictions: v.restrictions || null,
      recommendations: v.recommendations || null,
      offersPickup: v.offersPickup,
      ...(canIncludes ? { inclusions } : {}),
    };
    try {
      onSaved(initial ? await api.put<Tour>(`/api/tours/${initial.tourId}`, body) : await api.post<Tour>('/api/tours', body));
    } catch (err) {
      if (!applyServerErrors(err, setFieldError, Object.keys(schema.shape))) setError(err);
    }
  });
  return (
    <form onSubmit={submit} noValidate className="form">
      <ErrorBanner error={error} />
      <div className="form-grid">
        {isSuperAdmin && !initial ? (
          <Field label={t('companyType.OPERATOR')} error={e.operatorCompanyId?.message} wide>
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
        <Field label={t('common.name')} error={e.name?.message}>
          <input {...register('name')} />
        </Field>
        <Field label={t('common.code')} error={e.code?.message}>
          <input {...register('code')} />
        </Field>
        <Field label={t('tour.durationMinutes')} error={e.durationMinutes?.message}>
          <input type="number" min={1} step={5} inputMode="numeric" {...register('durationMinutes')} />
        </Field>
        <span />
        <Field label={t('tour.description')} error={e.description?.message} wide>
          <textarea rows={3} {...register('description')} />
        </Field>
        <Field label={t('tour.restrictions')} error={e.restrictions?.message} wide>
          <textarea rows={2} {...register('restrictions')} />
        </Field>
        <Field label={t('tour.recommendations')} error={e.recommendations?.message} wide>
          <textarea rows={2} {...register('recommendations')} />
        </Field>
        <div className="field field-wide">
          <label className="choice">
            <input type="checkbox" {...register('offersPickup')} />
            <span>{t('tour.offersPickup')}</span>
          </label>
          <span className="field-hint">{t('tour.offersPickupHint')}</span>
        </div>
        <div className="field field-wide">
          <span className="field-label">{t('inclusion.title')}</span>
          {canIncludes ? (
            <TourInclusionsPicker
              companyId={initial?.operatorCompanyId ?? (isSuperAdmin ? watch('operatorCompanyId') : user?.companyId)}
              value={inclusions}
              onChange={setInclusions}
            />
          ) : (
            <>
              <TourInclusionList inclusions={initial?.inclusions ?? []} />
              <span className="field-hint">{t('inclusion.adminOnly')}</span>
            </>
          )}
        </div>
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
