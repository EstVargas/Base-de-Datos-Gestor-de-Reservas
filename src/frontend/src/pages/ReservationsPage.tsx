import { useState } from 'react';
import { useNavigate, useSearchParams } from 'react-router';
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api } from '../api/client';
import type { Paged, ReservationSummary } from '../api/types';
import { useAuth } from '../auth/AuthContext';
import { P } from '../auth/permissions';
import { Button, DataTable, ErrorBanner, Loading, PageHeader, Pager, StatusBadge } from '../components/ui';
import { useFormat } from '../lib/format';
import { usePickupText } from '../components/forms/PickupFields';

export const RESERVATION_STATUSES = ['REQUESTED', 'CONFIRMED', 'REJECTED', 'CANCELLED', 'COMPLETED', 'NO_SHOW'];

export function ReservationTable({ rows, empty }: { rows: ReservationSummary[]; empty: string }) {
  const { t } = useTranslation();
  const { user } = useAuth();
  const fmt = useFormat();
  const navigate = useNavigate();
  const isReservant = user?.role === 'RESERVANT_AGENT';
  const pickupText = usePickupText();
  return (
    <DataTable
      rows={rows}
      rowKey={(r) => r.reservationId}
      onRowClick={(r) => navigate(`/reservations/${r.reservationId}`)}
      empty={empty}
      columns={[
        {
          header: t('reservation.when'),
          cell: (r) => (
            <>
              <strong>{fmt.date(r.tourDate)}</strong>
              <div className="muted small">{r.startTime}</div>
            </>
          ),
        },
        { header: t('reservation.tour'), cell: (r) => r.tourName },
        {
          header: isReservant ? t('companyType.OPERATOR') : t('companyType.RESERVANT'),
          cell: (r) => (
            <>
              {isReservant ? r.operatorName : (r.reservantName ?? t('booking.direct'))}
              {!isReservant ? <div className="muted small">{r.branchName}</div> : null}
              {r.websiteName ? <div className="muted small">{t('websites.from', { name: r.websiteName })}</div> : null}
            </>
          ),
        },
        { header: t('reservation.people'), cell: (r) => r.numberOfParticipants, className: 'num' },
        { header: t('pickup.title'), cell: (r) => <span className="small">{pickupText(r.pickup)}</span> },
        { header: t('reservation.total'), cell: (r) => fmt.money(r.totalPrice, r.currencyCode), className: 'num' },
        {
          header: t('payment.balance'),
          className: 'num',
          cell: (r) => (
            <>
              <strong>{fmt.money(r.balance, r.currencyCode)}</strong>
              <div className="muted small">{t(`payment.short.${r.paidOnline ? 'PAID_ONLINE' : r.paymentMode}`)}</div>
            </>
          ),
        },
        { header: t('common.status'), cell: (r) => <StatusBadge status={r.status} /> },
      ]}
    />
  );
}

export function ReservationsPage() {
  const { t } = useTranslation();
  const { can } = useAuth();
  const navigate = useNavigate();
  const [params, setParams] = useSearchParams();
  const [page, setPage] = useState(1);
  const status = params.get('status') ?? '';
  const from = params.get('from') ?? '';
  const to = params.get('to') ?? '';

  const set = (key: string, value: string) => {
    const next = new URLSearchParams(params);
    if (value) next.set(key, value);
    else next.delete(key);
    setParams(next, { replace: true });
    setPage(1);
  };

  const list = useQuery({
    queryKey: ['reservations', { status, from, to, page }],
    queryFn: () => api.get<Paged<ReservationSummary>>('/api/reservations', { status, from, to, page, pageSize: 25 }),
    placeholderData: keepPreviousData,
  });

  return (
    <>
      <PageHeader
        title={t('nav.reservations')}
        actions={
          can(P.reservationCreate) ? (
            <Button variant="primary" onClick={() => navigate('/book')}>
              + {t('nav.book')}
            </Button>
          ) : null
        }
      />
      <div className="filters">
        <select value={status} onChange={(e) => set('status', e.target.value)} aria-label={t('common.status')}>
          <option value="">{t('common.allStatuses')}</option>
          {RESERVATION_STATUSES.map((s) => (
            <option key={s} value={s}>
              {t(`status.${s}`)}
            </option>
          ))}
        </select>
        <label className="filter-date">
          <span>{t('common.from')}</span>
          <input type="date" value={from} onChange={(e) => set('from', e.target.value)} />
        </label>
        <label className="filter-date">
          <span>{t('common.to')}</span>
          <input type="date" value={to} onChange={(e) => set('to', e.target.value)} />
        </label>
        {status || from || to ? (
          <Button variant="ghost" onClick={() => setParams({}, { replace: true })}>
            {t('common.clearFilters')}
          </Button>
        ) : null}
      </div>
      <ErrorBanner error={list.error} />
      {list.isPending ? (
        <Loading />
      ) : list.data ? (
        <>
          <ReservationTable rows={list.data.items} empty={t('reservation.empty')} />
          <Pager page={list.data.page} pageSize={list.data.pageSize} total={list.data.total} onPage={setPage} />
        </>
      ) : null}
    </>
  );
}
