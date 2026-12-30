import { useState } from 'react';
import { Link, useSearchParams } from 'react-router';
import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api } from '../api/client';
import type { Branch, Company, Paged, Tour, TourSummary, WebBooking, Website, WebsiteInput, WebsiteKey, WebsitePaymentMode } from '../api/types';
import { useAuth } from '../auth/AuthContext';
import { P } from '../auth/permissions';
import { Button, Card, DataTable, Empty, ErrorBanner, Field, Loading, Modal, Notice, PageHeader, Pager } from '../components/ui';
import { CompleteWebBooking, useIssueText } from '../components/forms/CompleteWebBooking';
import { useFormat } from '../lib/format';

const FIELDS = ['product', 'date', 'time', 'people', 'name', 'firstName', 'lastName', 'email', 'phone', 'pickup', 'notes', 'reference', 'totalPrice', 'unitPrice', 'currency'];

/** Webs de la empresa que envían sus reservas al sistema: las que hay que revisar, y (el administrador) cómo está conectada cada una. */
export function WebsitesPage() {
  const { t } = useTranslation();
  const { can, user } = useAuth();
  const [params] = useSearchParams();
  // El Super Admin llega desde la ficha de una empresa; los demás siempre ven la suya.
  const companyId = user?.companyId ?? params.get('companyId');
  if (!companyId) return <Empty>{t('websites.pickCompany')}</Empty>;
  return (
    <>
      <PageHeader title={t('websites.title')} subtitle={t('websites.subtitle')} />
      {can(P.reservationCreate) ? <Bookings companyId={companyId} /> : null}
      {can(P.settingsIntegrations) ? <Sites companyId={companyId} /> : null}
    </>
  );
}

function Bookings({ companyId }: { companyId: string }) {
  const { t } = useTranslation();
  const { can } = useAuth();
  const fmt = useFormat();
  const qc = useQueryClient();
  const issueText = useIssueText();
  const [status, setStatus] = useState('REVIEW');
  const [page, setPage] = useState(1);
  const [open, setOpen] = useState<WebBooking | null>(null);
  const [mapping, setMapping] = useState<WebBooking | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [error, setError] = useState<unknown>(null);
  const list = useQuery({
    queryKey: ['web-bookings', companyId, status, page],
    queryFn: () => api.get<Paged<WebBooking>>(`/api/companies/${companyId}/web-bookings`, { status, page, pageSize: 25 }),
    placeholderData: keepPreviousData,
    refetchInterval: 30_000,
  });
  const refresh = () => {
    qc.invalidateQueries({ queryKey: ['web-bookings'] });
    qc.invalidateQueries({ queryKey: ['websites'] });
    qc.invalidateQueries({ queryKey: ['reservations'] });
  };
  const resolve = async (b: WebBooking) => {
    if (!b.reservationId && !window.confirm(t('websites.confirmDiscard'))) return;
    setError(null);
    try {
      await api.post(`/api/web-bookings/${b.websiteBookingId}/resolve`);
      refresh();
    } catch (e) {
      setError(e);
    }
  };

  return (
    <Card
      title={t('websites.received')}
      actions={
        <select
          className="auto-width"
          value={status}
          aria-label={t('common.status')}
          onChange={(e) => {
            setStatus(e.target.value);
            setPage(1);
          }}
        >
          {['REVIEW', 'CREATED', 'DISCARDED'].map((s) => (
            <option key={s} value={s}>
              {t(`websites.status.${s}`)}
            </option>
          ))}
        </select>
      }
    >
      {notice ? <Notice>{notice}</Notice> : null}
      <ErrorBanner error={error ?? list.error} />
      {list.isPending ? (
        <Loading />
      ) : (
        <DataTable
          rows={list.data?.items ?? []}
          rowKey={(b) => b.websiteBookingId}
          empty={t(status === 'REVIEW' ? 'websites.nothingToReview' : 'websites.noBookings')}
          columns={[
            {
              header: t('websites.site'),
              cell: (b) => (
                <div>
                  <strong>{b.websiteName}</strong>
                  <div className="muted small">{fmt.dateTime(b.receivedAt)}</div>
                </div>
              ),
            },
            {
              header: t('websites.customer'),
              cell: (b) => (
                <div>
                  {[b.firstName, b.lastName].filter(Boolean).join(' ') || '—'}
                  <div className="muted small">{b.phone ?? b.email}</div>
                </div>
              ),
            },
            {
              header: t('websites.booking'),
              cell: (b) => (
                <div>
                  {b.product ?? '—'}
                  <div className="muted small">
                    {[b.tourDate ? fmt.date(b.tourDate) : null, b.startTime, b.people ? t('booking.people', { count: b.people }) : null].filter(Boolean).join(' · ')}
                  </div>
                </div>
              ),
            },
            ...(status === 'REVIEW' ? [{ header: t('websites.reason'), cell: (b: WebBooking) => <span className="small">{issueText(b)}</span> }] : []),
            {
              header: '',
              className: 'actions-cell',
              cell: (b) => (
                <div className="row-actions">
                  {b.reservationId ? (
                    <Link className="btn btn-ghost" to={`/reservations/${b.reservationId}`}>
                      {t('websites.seeReservation')}
                    </Link>
                  ) : null}
                  {b.status === 'REVIEW' && !b.reservationId ? (
                    b.issue === 'product_not_mapped' && can(P.settingsIntegrations) ? (
                      <Button onClick={() => setMapping(b)}>{t('websites.pickTour')}</Button>
                    ) : (
                      <Button onClick={() => setOpen(b)}>{t('websites.complete')}</Button>
                    )
                  ) : null}
                  {b.status === 'REVIEW' ? (
                    <Button variant="ghost" onClick={() => resolve(b)}>
                      {t(b.reservationId ? 'websites.markReviewed' : 'websites.discard')}
                    </Button>
                  ) : null}
                </div>
              ),
            },
          ]}
        />
      )}
      {list.data ? <Pager page={list.data.page} pageSize={list.data.pageSize} total={list.data.total} onPage={setPage} /> : null}
      <Modal title={t('websites.complete')} open={open !== null} onClose={() => setOpen(null)}>
        {open ? (
          <CompleteWebBooking
            booking={open}
            onCancel={() => setOpen(null)}
            onDone={() => {
              setOpen(null);
              setNotice(t('websites.created'));
              refresh();
            }}
          />
        ) : null}
      </Modal>
      <Modal title={t('websites.pickTour')} open={mapping !== null} onClose={() => setMapping(null)}>
        {mapping ? (
          <ProductForm
            siteId={mapping.websiteConnectionId}
            product={mapping.product ?? ''}
            onCancel={() => setMapping(null)}
            onDone={() => {
              setMapping(null);
              setNotice(t('websites.mapped'));
              refresh();
            }}
          />
        ) : null}
      </Modal>
    </Card>
  );
}

function Sites({ companyId }: { companyId: string }) {
  const { t } = useTranslation();
  const fmt = useFormat();
  const qc = useQueryClient();
  const [editing, setEditing] = useState<Website | 'new' | null>(null);
  const [key, setKey] = useState<WebsiteKey | null>(null);
  const [adding, setAdding] = useState<Website | null>(null);
  const [error, setError] = useState<unknown>(null);
  const company = useQuery({ queryKey: ['company', companyId], queryFn: () => api.get<Company>(`/api/companies/${companyId}`) });
  const sites = useQuery({ queryKey: ['websites', companyId], queryFn: () => api.get<Website[]>(`/api/companies/${companyId}/websites`) });
  const refresh = () => {
    qc.invalidateQueries({ queryKey: ['websites'] });
    qc.invalidateQueries({ queryKey: ['web-bookings'] });
  };
  const run = async (question: string, work: () => Promise<unknown>) => {
    if (!window.confirm(question)) return;
    setError(null);
    try {
      await work();
      refresh();
    } catch (e) {
      setError(e);
    }
  };

  return (
    <>
      <Card title={t('websites.sites')} actions={<Button variant="primary" onClick={() => setEditing('new')}>+ {t('websites.connect')}</Button>}>
        <ErrorBanner error={error ?? sites.error} />
        {sites.isPending ? <Loading /> : sites.data?.length === 0 ? <Empty>{t('websites.noSites')}</Empty> : null}
        <div className="site-list">
          {(sites.data ?? []).map((s) => (
            <section key={s.websiteConnectionId} className="site">
              <div className="site-head">
                <div>
                  <strong>{s.name}</strong>{' '}
                  <span className={`badge badge-${s.isActive ? 'green' : 'gray'}`}>{t(s.isActive ? 'websites.active' : 'websites.paused')}</span>
                  <div className="muted small">
                    {[s.url, s.branchName, t(`websites.payment.${s.paymentMode}`)].filter(Boolean).join(' · ')}
                  </div>
                  <div className="muted small">
                    {s.lastReceivedAt ? t('websites.lastReceived', { date: fmt.dateTime(s.lastReceivedAt), count: s.received }) : t('websites.neverReceived')}
                  </div>
                </div>
                <div className="row-actions">
                  <Button variant="ghost" onClick={() => setEditing(s)}>
                    {t('common.edit')}
                  </Button>
                  <Button
                    variant="ghost"
                    onClick={() =>
                      run(t('websites.confirmNewKey', { name: s.name }), async () => setKey(await api.post<WebsiteKey>(`/api/websites/${s.websiteConnectionId}/key`)))
                    }
                  >
                    {t('websites.newKey')}
                  </Button>
                  <Button variant="ghost" onClick={() => run(t('websites.confirmDelete', { name: s.name }), () => api.del(`/api/websites/${s.websiteConnectionId}`))}>
                    {t('common.delete')}
                  </Button>
                </div>
              </div>
              <h3>{t('websites.products')}</h3>
              <ul className="inclusion-items">
                {s.products.map((p) => (
                  <li key={p.websiteProductId}>
                    <span>
                      {p.externalProduct} <span className="muted">→ {p.tourName} · {p.startTime ?? t('websites.byTime')}</span>
                    </span>
                    <Button
                      variant="ghost"
                      onClick={() =>
                        run(t('websites.confirmRemoveProduct', { name: p.externalProduct }), () =>
                          api.del(`/api/websites/${s.websiteConnectionId}/products/${p.websiteProductId}`),
                        )
                      }
                    >
                      {t('common.remove')}
                    </Button>
                  </li>
                ))}
              </ul>
              {s.products.length === 0 ? <p className="muted small">{t('websites.noProducts')}</p> : null}
              <Button onClick={() => setAdding(s)}>+ {t('websites.addProduct')}</Button>
            </section>
          ))}
        </div>
      </Card>

      <Modal title={t(editing === 'new' ? 'websites.connect' : 'websites.edit')} open={editing !== null} onClose={() => setEditing(null)}>
        {editing && company.data ? (
          <SiteForm
            companyId={companyId}
            operator={company.data.type === 'OPERATOR'}
            site={editing === 'new' ? null : editing}
            onCancel={() => setEditing(null)}
            onDone={(created) => {
              setEditing(null);
              setKey(created);
              refresh();
            }}
          />
        ) : null}
      </Modal>
      <Modal title={t('websites.address')} open={key !== null} onClose={() => setKey(null)}>
        {key ? <Address siteKey={key} /> : null}
      </Modal>
      <Modal title={t('websites.addProduct')} open={adding !== null} onClose={() => setAdding(null)}>
        {adding ? (
          <ProductForm
            siteId={adding.websiteConnectionId}
            product=""
            onCancel={() => setAdding(null)}
            onDone={() => {
              setAdding(null);
              refresh();
            }}
          />
        ) : null}
      </Modal>
    </>
  );
}

/** La dirección privada: se muestra una sola vez, con lo que hay que hacer en la web. */
function Address({ siteKey }: { siteKey: WebsiteKey }) {
  const { t } = useTranslation();
  const [copied, setCopied] = useState(false);
  const url = `${window.location.origin}/api/web/${siteKey.key}`;
  return (
    <div className="form">
      <div className="alert alert-info">{t('websites.addressOnce')}</div>
      <div className="inline-add">
        <input readOnly value={url} aria-label={t('websites.address')} onFocus={(e) => e.target.select()} />
        <Button
          variant="primary"
          onClick={async () => {
            try {
              await navigator.clipboard.writeText(url);
              setCopied(true);
            } catch {
              // Sin permiso para copiar: el texto se puede seleccionar a mano.
            }
          }}
        >
          {t(copied ? 'websites.copied' : 'websites.copy')}
        </Button>
      </div>
      <h3>{t('websites.howTo')}</h3>
      <ul className="how-to">
        {['woo', 'form', 'custom'].map((k) => (
          <li key={k}>
            <strong>{t(`websites.how.${k}.title`)}</strong> {t(`websites.how.${k}.text`)}
          </li>
        ))}
      </ul>
    </div>
  );
}

function SiteForm({
  companyId,
  operator,
  site,
  onDone,
  onCancel,
}: {
  companyId: string;
  operator: boolean;
  site: Website | null;
  onDone: (created: WebsiteKey | null) => void;
  onCancel: () => void;
}) {
  const { t } = useTranslation();
  const modes: WebsitePaymentMode[] = operator ? ['FULL_AT_TOUR', 'PAID_ONLINE'] : ['FULL_AT_TOUR', 'COMMISSION_PREPAID', 'CREDIT'];
  const branches = useQuery({ queryKey: ['branches', companyId], queryFn: () => api.get<Branch[]>(`/api/companies/${companyId}/branches`) });
  const active = (branches.data ?? []).filter((b) => b.status === 'ACTIVE' || b.branchId === site?.branchId);
  const [v, setV] = useState<WebsiteInput>({
    name: site?.name ?? '',
    url: site?.url ?? null,
    branchId: site?.branchId ?? '',
    paymentMode: site?.paymentMode ?? modes[0],
    dateOrder: site?.dateOrder ?? 'DMY',
    isActive: site?.isActive ?? true,
    fieldMap: site?.fieldMap ?? {},
  });
  const set = (patch: Partial<WebsiteInput>) => setV((x) => ({ ...x, ...patch }));
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);
  const branchId = v.branchId || (active.length === 1 ? active[0].branchId : '');
  const received = Object.entries(site?.lastFields ?? {});

  const save = async () => {
    setBusy(true);
    setError(null);
    try {
      const body = { ...v, url: v.url || null, branchId };
      if (site) {
        await api.put(`/api/websites/${site.websiteConnectionId}`, body);
        onDone(null);
      } else onDone(await api.post<WebsiteKey>(`/api/companies/${companyId}/websites`, body));
    } catch (e) {
      setError(e);
    } finally {
      setBusy(false);
    }
  };

  return (
    <div className="form">
      <ErrorBanner error={error ?? branches.error} />
      <div className="form-grid">
        <Field label={t('common.name')} hint={t('websites.nameHint')}>
          <input value={v.name} maxLength={100} onChange={(e) => set({ name: e.target.value })} />
        </Field>
        <Field label={t('websites.url')}>
          <input type="url" value={v.url ?? ''} maxLength={500} placeholder="https://" onChange={(e) => set({ url: e.target.value })} />
        </Field>
        <Field label={t('websites.branch')}>
          <select value={branchId} onChange={(e) => set({ branchId: e.target.value })}>
            <option value="">{t('common.choose')}</option>
            {active.map((b) => (
              <option key={b.branchId} value={b.branchId}>
                {b.name}
              </option>
            ))}
          </select>
        </Field>
        <Field label={t('payment.question')} hint={t(`websites.paymentHelp.${v.paymentMode}`)}>
          <select value={v.paymentMode} onChange={(e) => set({ paymentMode: e.target.value as WebsitePaymentMode })}>
            {modes.map((m) => (
              <option key={m} value={m}>
                {t(`websites.payment.${m}`)}
              </option>
            ))}
          </select>
        </Field>
        <Field label={t('websites.dateOrder')}>
          <select value={v.dateOrder} onChange={(e) => set({ dateOrder: e.target.value as 'DMY' | 'MDY' })}>
            <option value="DMY">{t('websites.dmy')}</option>
            <option value="MDY">{t('websites.mdy')}</option>
          </select>
        </Field>
      </div>
      {site ? (
        <label className="choice">
          <input type="checkbox" checked={v.isActive} onChange={(e) => set({ isActive: e.target.checked })} />
          <span>{t('websites.receive')}</span>
        </label>
      ) : null}
      {received.length > 0 ? (
        <details className="tour-info">
          <summary>{t('websites.fields')}</summary>
          <p className="muted small">{t('websites.fieldsHelp')}</p>
          <div className="form-grid">
            {FIELDS.map((f) => {
              const current = v.fieldMap[f] ?? '';
              return (
                <Field key={f} label={t(`websites.field.${f}`)}>
                  <select value={current} onChange={(e) => set({ fieldMap: { ...v.fieldMap, [f]: e.target.value } })}>
                    <option value="">{t('websites.automatic')}</option>
                    {current && !received.some(([k]) => k === current) ? <option value={current}>{current}</option> : null}
                    {received.map(([k, value]) => (
                      <option key={k} value={k}>
                        {k}: {value.slice(0, 40)}
                      </option>
                    ))}
                  </select>
                </Field>
              );
            })}
          </div>
        </details>
      ) : null}
      <div className="form-actions">
        <Button onClick={onCancel}>{t('common.cancel')}</Button>
        <Button variant="primary" busy={busy} disabled={!v.name.trim() || !branchId} onClick={save}>
          {t(site ? 'common.save' : 'websites.connect')}
        </Button>
      </div>
    </div>
  );
}

/** Qué tour es un producto de la web. */
function ProductForm({ siteId, product, onDone, onCancel }: { siteId: string; product: string; onDone: () => void; onCancel: () => void }) {
  const { t } = useTranslation();
  const [name, setName] = useState(product);
  const [tourId, setTourId] = useState('');
  const [scheduleId, setScheduleId] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);
  const tours = useQuery({ queryKey: ['tours', 'all'], queryFn: () => api.get<Paged<TourSummary>>('/api/tours', { pageSize: 200 }) });
  const tour = useQuery({ queryKey: ['tour', tourId], queryFn: () => api.get<Tour>(`/api/tours/${tourId}`), enabled: tourId !== '' });
  const save = async () => {
    setBusy(true);
    setError(null);
    try {
      await api.put(`/api/websites/${siteId}/products`, { externalProduct: name, tourId, tourScheduleId: scheduleId || null });
      onDone();
    } catch (e) {
      setError(e);
    } finally {
      setBusy(false);
    }
  };
  return (
    <div className="form">
      <ErrorBanner error={error ?? tours.error} />
      <Field label={t('websites.productName')} hint={product ? undefined : t('websites.productHint')}>
        <input value={name} maxLength={200} readOnly={product !== ''} className={product ? 'readonly' : undefined} onChange={(e) => setName(e.target.value)} />
      </Field>
      <div className="form-grid">
        <Field label={t('reservation.tour')}>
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
        <Field label={t('schedule.time')} hint={t('websites.byTimeHint')}>
          <select value={scheduleId} disabled={!tour.data} onChange={(e) => setScheduleId(e.target.value)}>
            <option value="">{t('websites.byTime')}</option>
            {(tour.data?.schedules ?? []).map((s) => (
              <option key={s.tourScheduleId} value={s.tourScheduleId}>
                {s.startTime}
              </option>
            ))}
          </select>
        </Field>
      </div>
      <div className="form-actions">
        <Button onClick={onCancel}>{t('common.cancel')}</Button>
        <Button variant="primary" busy={busy} disabled={!name.trim() || !tourId} onClick={save}>
          {t('common.save')}
        </Button>
      </div>
    </div>
  );
}
