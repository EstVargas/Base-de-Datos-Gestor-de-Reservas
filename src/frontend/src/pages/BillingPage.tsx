import { useMemo, useState } from 'react';
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api } from '../api/client';
import type { BillingRow } from '../api/types';
import { Card, Empty, ErrorBanner, Loading, PageHeader } from '../components/ui';

/** Solo Super Admin: reservas confirmadas por empresa y por mes, para cobrar la mensualidad. */
export function BillingPage() {
  const { t, i18n } = useTranslation();
  const thisYear = new Date().getFullYear();
  const [year, setYear] = useState(thisYear);
  const q = useQuery({
    queryKey: ['billing', year],
    queryFn: () => api.get<BillingRow[]>('/api/billing', { year }),
    placeholderData: keepPreviousData,
  });

  const months = useMemo(() => {
    const map = new Map<string, BillingRow[]>();
    for (const r of q.data ?? []) map.set(r.month, [...(map.get(r.month) ?? []), r]);
    return [...map.entries()];
  }, [q.data]);

  const monthName = (m: string) =>
    new Date(`${m}-01T12:00:00`).toLocaleDateString(i18n.language, { month: 'long', year: 'numeric' });

  return (
    <>
      <PageHeader title={t('nav.billing')} subtitle={t('billing.subtitle')} />
      <div className="filters">
        <select value={year} onChange={(e) => setYear(Number(e.target.value))} aria-label={t('billing.year')}>
          {[thisYear + 1, thisYear, thisYear - 1, thisYear - 2].map((y) => (
            <option key={y} value={y}>{y}</option>
          ))}
        </select>
      </div>
      <ErrorBanner error={q.error} />
      {q.isPending ? (
        <Loading />
      ) : months.length === 0 ? (
        <Empty>{t('billing.empty')}</Empty>
      ) : (
        months.map(([month, rows]) => (
          <Card key={month} title={monthName(month)}>
            <div className="table-wrap">
              <table className="table">
                <thead>
                  <tr>
                    <th>{t('billing.company')}</th>
                    <th>{t('billing.type')}</th>
                    <th className="num">{t('billing.reservations')}</th>
                    <th className="num">{t('billing.participants')}</th>
                  </tr>
                </thead>
                <tbody>
                  {rows.map((r) => (
                    <tr key={r.companyId}>
                      <td data-label={t('billing.company')}>{r.companyName}</td>
                      <td data-label={t('billing.type')}>{t(`companyType.${r.companyType}`, r.companyType)}</td>
                      <td data-label={t('billing.reservations')} className="num">{r.confirmedReservations}</td>
                      <td data-label={t('billing.participants')} className="num">{r.participants}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </Card>
        ))
      )}
    </>
  );
}
