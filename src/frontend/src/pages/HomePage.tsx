import { Link } from 'react-router';
import { useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api } from '../api/client';
import type { Paged, ReservationSummary } from '../api/types';
import { useAuth } from '../auth/AuthContext';
import { P } from '../auth/permissions';
import { Card, ErrorBanner, Loading, PageHeader } from '../components/ui';
import { AllianceAlerts } from '../components/AllianceAlerts';
import { useNavItems } from '../components/Layout';
import { addDays, today, useFormat } from '../lib/format';
import { usePendingReservations } from '../lib/pendingReservations';
import { ReservationTable } from './ReservationsPage';

function useReservations(key: string, query: Record<string, string>, enabled: boolean) {
  return useQuery({
    queryKey: ['reservations', 'home', key, query],
    queryFn: () => api.get<Paged<ReservationSummary>>('/api/reservations', { ...query, pageSize: 50 }),
    enabled,
  });
}

export function HomePage() {
  const { t } = useTranslation();
  const { user, can } = useAuth();
  const fmt = useFormat();
  const nav = useNavItems().filter((i) => i.to !== '/');
  const canView = can(P.reservationView);
  const d = today();

  const todays = useReservations('today', { from: d, to: d }, canView);
  const pending = usePendingReservations();
  const upcoming = useReservations('upcoming', { from: addDays(d, 1), to: addDays(d, 7) }, canView);

  const active = (rows?: ReservationSummary[]) => (rows ?? []).filter((r) => r.status !== 'CANCELLED' && r.status !== 'REJECTED');
  const people = active(todays.data?.items).reduce((n, r) => n + r.numberOfParticipants, 0);

  return (
    <>
      <PageHeader title={t('home.greeting', { name: user?.firstName })} subtitle={fmt.date(d)} />
      <AllianceAlerts linkToPage />

      {canView ? (
        <>
          <div className="stats">
            <div className="stat">
              <span className="stat-value">{todays.isPending ? '…' : active(todays.data?.items).length}</span>
              <span className="stat-label">{t('home.todayReservations')}</span>
            </div>
            <div className="stat">
              <span className="stat-value">{todays.isPending ? '…' : people}</span>
              <span className="stat-label">{t('home.todayPeople')}</span>
            </div>
            {can(P.reservationConfirm) ? (
              <Link className="stat stat-link" to={`/reservations?status=REQUESTED&from=${d}`}>
                <span className="stat-value">{pending.isPending ? '…' : (pending.data?.total ?? 0)}</span>
                <span className="stat-label">{t('home.pendingConfirmation')}</span>
              </Link>
            ) : null}
          </div>

          {can(P.reservationConfirm) && (pending.data?.total ?? 0) > 0 ? (
            <Card title={t('home.pendingConfirmation')}>
              <ReservationTable rows={pending.data!.items.slice(0, 10)} empty="" />
            </Card>
          ) : null}

          <Card title={t('home.today')}>
            <ErrorBanner error={todays.error} />
            {todays.isPending ? <Loading /> : <ReservationTable rows={todays.data?.items ?? []} empty={t('home.noneToday')} />}
          </Card>

          <Card title={t('home.next7')}>
            {upcoming.isPending ? <Loading /> : <ReservationTable rows={upcoming.data?.items ?? []} empty={t('home.noneUpcoming')} />}
          </Card>
        </>
      ) : null}

      {nav.length > 0 ? (
        <Card title={t('home.shortcuts')}>
          <div className="shortcuts">
            {nav.map((i) => (
              <Link key={i.to} to={i.to} className="shortcut">
                {i.label}
              </Link>
            ))}
          </div>
        </Card>
      ) : null}
    </>
  );
}
