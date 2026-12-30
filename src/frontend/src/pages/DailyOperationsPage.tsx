import { useState } from 'react';
import { Link, useSearchParams } from 'react-router';
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api } from '../api/client';
import type { CompanyOption, DailyOperations, OperationsCurrencyTotal, OperationsGroup, OperationsLine } from '../api/types';
import { useAuth } from '../auth/AuthContext';
import { Button, Card, DataTable, Empty, ErrorBanner, Loading, PageHeader, StatusBadge } from '../components/ui';
import { downloadCsv, type CsvCell } from '../lib/csv';
import { addDays, today, useFormat } from '../lib/format';

/** "07:15 · Hotel Arenal", o por qué no hay hora o lugar. */
function useGroupTitle() {
  const { t } = useTranslation();
  return (g: OperationsGroup) => {
    if (g.pickupType === 'OWN_WAY') return t('pickup.type.OWN_WAY');
    if (g.pickupType === null) return t('operations.noPickup');
    return `${g.time ?? t('pickup.timePending')} · ${g.place ?? t('operations.noPlace')}`;
  };
}

/**
 * Reporte de operaciones de un día para la operadora: las reservas por hora y lugar de pick up, y al final cuánto
 * recibe de los clientes y cuánto queda a crédito. Se puede imprimir o descargar.
 */
export function DailyOperationsPage() {
  const { t } = useTranslation();
  const { isSuperAdmin } = useAuth();
  const fmt = useFormat();
  const groupTitle = useGroupTitle();
  const [params, setParams] = useSearchParams();
  const date = params.get('date') || today();
  const setDate = (value: string) => value && setParams({ date: value }, { replace: true });
  const [operatorId, setOperatorId] = useState('');

  const operators = useQuery({
    queryKey: ['directory', 'OPERATOR'],
    queryFn: () => api.get<CompanyOption[]>('/api/companies/directory', { type: 'OPERATOR' }),
    enabled: isSuperAdmin,
  });
  const q = useQuery({
    queryKey: ['daily-operations', date, operatorId],
    queryFn: () => api.get<DailyOperations>('/api/reports/daily-operations', { date, operatorCompanyId: operatorId }),
    enabled: !isSuperAdmin || operatorId !== '',
    placeholderData: keepPreviousData,
  });
  const report = q.data;
  const hasRows = !!report && (report.groups.length > 0 || report.cancelledWithCharge.length > 0);

  const exportCsv = (r: DailyOperations) => {
    const line = (l: OperationsLine, time: string | null, place: string): CsvCell[] => [
      time, place, l.startTime, l.tourName, l.contactName, l.contactPhone, l.reservantName ?? t('operations.direct'), l.branchName,
      l.people, t(`operations.modeShort.${l.paymentMode}`), t(`status.${l.status}`), l.currencyCode,
      l.money.total, l.money.commissionCollected, l.money.balance, l.money.onCredit, l.money.paidOnline, l.pickupNotes,
    ];
    const place = (g: OperationsGroup) => (g.pickupType === 'PICKUP' ? (g.place ?? '') : groupTitle(g));
    downloadCsv(
      [
        [
          t('operations.pickupTime'), t('operations.place'), t('operations.startTime'), t('operations.tour'), t('operations.client'), t('operations.phone'),
          t('operations.reservant'), t('booking.branch'), t('operations.people'), t('operations.mode'), t('common.status'), t('common.currency'),
          t('operations.total'), t('operations.commissionCollected'), t('operations.balance'), t('operations.credit'), t('operations.paidOnline'), t('pickup.notes'),
        ],
        ...r.groups.flatMap((g) => g.lines.map((l) => line(l, g.time, place(g)))),
        ...r.cancelledWithCharge.map((l) => line(l, null, t('operations.cancelled'))),
        ...r.totals.flatMap((c): CsvCell[][] => [
          [],
          [t('operations.summaryIn', { currency: c.currencyCode })],
          [t('operations.total'), c.money.total],
          [t('operations.commissionCollected'), c.money.commissionCollected],
          [t('operations.receive'), c.money.balance],
          [t('operations.paidOnline'), c.money.paidOnline],
          [t('operations.onCredit'), c.money.onCredit],
          [t('operations.owed'), c.money.commissionOwed],
          [t('operations.net'), c.money.net],
        ]),
      ],
      `operaciones-${r.date}.csv`,
    );
  };

  return (
    <>
      <PageHeader
        title={t('operations.title')}
        subtitle={report ? t('operations.subtitle', { company: report.operatorName, date: fmt.date(report.date) }) : fmt.date(date)}
        actions={
          <>
            <Button disabled={!hasRows} onClick={() => report && exportCsv(report)}>
              {t('accounts.exportCsv')}
            </Button>
            <Button variant="primary" disabled={!hasRows} onClick={() => window.print()}>
              {t('operations.print')}
            </Button>
          </>
        }
      />
      <div className="filters no-print">
        {isSuperAdmin ? (
          <select value={operatorId} onChange={(e) => setOperatorId(e.target.value)} aria-label={t('operations.operator')}>
            <option value="">{t('operations.operator')}…</option>
            {(operators.data ?? []).map((c) => (
              <option key={c.companyId} value={c.companyId}>
                {c.commercialName}
              </option>
            ))}
          </select>
        ) : null}
        <div className="date-nav ops-date">
          <Button aria-label={t('operations.previousDay')} onClick={() => setDate(addDays(date, -1))}>
            ‹
          </Button>
          <input type="date" value={date} onChange={(e) => setDate(e.target.value)} aria-label={t('common.date')} />
          <Button aria-label={t('operations.nextDay')} onClick={() => setDate(addDays(date, 1))}>
            ›
          </Button>
        </div>
      </div>
      <ErrorBanner error={q.error} />
      {isSuperAdmin && !operatorId ? (
        <Empty>{t('operations.pickOperator')}</Empty>
      ) : q.isPending ? (
        <Loading />
      ) : report ? (
        <>
          {report.pendingReservations > 0 ? (
            <div className="alert alert-info">
              {t('operations.pending', { count: report.pendingReservations, people: t('operations.peopleCount', { count: report.pendingPeople }) })}{' '}
              <Link className="no-print" to={`/reservations?status=REQUESTED&from=${report.date}&to=${report.date}`}>
                {t('operations.seePending')}
              </Link>
            </div>
          ) : null}
          {hasRows ? null : <Empty>{t('operations.empty')}</Empty>}
          {report.groups.map((g) => (
            <Card
              key={`${g.pickupType}-${g.time}-${g.place}`}
              title={groupTitle(g)}
              actions={
                <span className="muted small ops-count">
                  {t('operations.reservationCount', { count: g.lines.length })} · {t('operations.peopleCount', { count: g.people })}
                </span>
              }
            >
              <Lines lines={g.lines} />
            </Card>
          ))}
          {report.cancelledWithCharge.length > 0 ? (
            <Card title={t('operations.cancelled')} actions={<span className="muted small">{t('operations.cancelledHelp')}</span>}>
              <Lines lines={report.cancelledWithCharge} />
            </Card>
          ) : null}
          {report.totals.map((c) => (
            <Totals key={c.currencyCode} total={c} single={report.totals.length === 1} />
          ))}
        </>
      ) : null}
    </>
  );
}

function Lines({ lines }: { lines: OperationsLine[] }) {
  const { t } = useTranslation();
  const fmt = useFormat();
  return (
    <div className="ops-lines">
      <DataTable
        rows={lines}
        rowKey={(l) => l.reservationId}
        empty=""
        columns={[
          {
            header: t('operations.tour'),
            cell: (l) => (
              <div>
                <Link to={`/reservations/${l.reservationId}`}>
                  {l.startTime} {l.tourName}
                </Link>
                {l.status !== 'CONFIRMED' ? <div><StatusBadge status={l.status} /></div> : null}
              </div>
            ),
          },
          {
            header: t('operations.client'),
            cell: (l) => (
              <div>
                {l.contactName ?? '—'}
                {l.contactPhone ? <div className="muted small">{l.contactPhone}</div> : null}
                {l.pickupNotes ? <div className="muted small">{l.pickupNotes}</div> : null}
              </div>
            ),
          },
          {
            header: t('operations.reservant'),
            cell: (l) => (
              <div>
                {l.reservantName ?? t('operations.direct')}
                {l.reservantName && l.branchName ? <div className="muted small">{l.branchName}</div> : null}
              </div>
            ),
          },
          { header: t('operations.people'), cell: (l) => l.people, className: 'num' },
          { header: t('operations.mode'), cell: (l) => t(`operations.modeShort.${l.paymentMode}`) },
          { header: t('operations.total'), cell: (l) => fmt.money(l.money.total, l.currencyCode), className: 'num' },
          { header: t('operations.balance'), cell: (l) => <strong>{fmt.money(l.money.balance, l.currencyCode)}</strong>, className: 'num' },
          { header: t('operations.credit'), cell: (l) => (l.money.onCredit ? fmt.money(l.money.onCredit, l.currencyCode) : '—'), className: 'num' },
        ]}
      />
    </div>
  );
}

/** Totales de una moneda: desglose por modo de pago y, al final, cuánto se recibe y cuánto queda a crédito. */
function Totals({ total, single }: { total: OperationsCurrencyTotal; single: boolean }) {
  const { t } = useTranslation();
  const fmt = useFormat();
  const m = (n: number) => fmt.money(n, total.currencyCode);
  const rows = [
    ...total.byMode.map((x) => ({ ...x, label: t(`operations.modeShort.${x.paymentMode}`), bold: false })),
    { ...total, label: t('operations.dayTotal'), bold: true },
  ];
  const b = (bold: boolean, text: string | number) => (bold ? <strong>{text}</strong> : text);
  return (
    <Card title={single ? t('operations.summary') : t('operations.summaryIn', { currency: total.currencyCode })}>
      <DataTable
        rows={rows}
        rowKey={(r) => r.label}
        empty=""
        columns={[
          { header: t('operations.mode'), cell: (r) => b(r.bold, r.label) },
          { header: t('operations.reservations'), cell: (r) => b(r.bold, r.reservations), className: 'num' },
          { header: t('operations.people'), cell: (r) => b(r.bold, r.people), className: 'num' },
          { header: t('operations.total'), cell: (r) => b(r.bold, m(r.money.total)), className: 'num' },
          { header: t('operations.commissionCollected'), cell: (r) => b(r.bold, m(r.money.commissionCollected)), className: 'num' },
          { header: t('operations.balance'), cell: (r) => b(r.bold, m(r.money.balance)), className: 'num' },
          { header: t('operations.credit'), cell: (r) => b(r.bold, m(r.money.onCredit)), className: 'num' },
        ]}
      />
      <dl className="ops-totals">
        <dt>{t('operations.receive')}</dt>
        <dd>{m(total.money.balance)}</dd>
        {total.money.paidOnline ? (
          <>
            <dt>{t('operations.paidOnline')}</dt>
            <dd>+ {m(total.money.paidOnline)}</dd>
          </>
        ) : null}
        <dt>{t('operations.onCredit')}</dt>
        <dd>+ {m(total.money.onCredit)}</dd>
        <dt>{t('operations.owed')}</dt>
        <dd>− {m(total.money.commissionOwed)}</dd>
        <dt className="ops-net">{t('operations.net')}</dt>
        <dd className="ops-net">{m(total.money.net)}</dd>
      </dl>
    </Card>
  );
}
