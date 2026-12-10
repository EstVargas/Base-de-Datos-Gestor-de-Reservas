import { useState } from 'react';
import { Link } from 'react-router';
import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api } from '../api/client';
import type { Alliance, BalanceRow, LedgerLine, Settlement, SettlementPeriod } from '../api/types';
import { useAuth } from '../auth/AuthContext';
import { P } from '../auth/permissions';
import { Button, Card, DataTable, Empty, ErrorBanner, Field, Loading, Modal, Notice, PageHeader, StatusBadge } from '../components/ui';
import { addDays, today, useFormat } from '../lib/format';

/** Primer día del mes de una fecha yyyy-mm-dd. */
const monthStart = (iso: string) => `${iso.slice(0, 7)}-01`;

/** Último período completo de liquidación antes de hoy (semana lunes-domingo, quincena o mes). */
export function lastClosedPeriod(period: SettlementPeriod, todayIso: string): { from: string; to: string } {
  const [y, m, d] = todayIso.split('-').map(Number);
  const iso = (date: Date) =>
    `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, '0')}-${String(date.getDate()).padStart(2, '0')}`;
  if (period === 'WEEKLY') {
    const now = new Date(y, m - 1, d);
    const mondayThisWeek = addDays(todayIso, -((now.getDay() + 6) % 7));
    return { from: addDays(mondayThisWeek, -7), to: addDays(mondayThisWeek, -1) };
  }
  if (period === 'BIWEEKLY') {
    if (d > 15) return { from: iso(new Date(y, m - 1, 1)), to: iso(new Date(y, m - 1, 15)) };
    return { from: iso(new Date(y, m - 2, 16)), to: iso(new Date(y, m - 1, 0)) };
  }
  return { from: iso(new Date(y, m - 2, 1)), to: iso(new Date(y, m - 1, 0)) };
}

/** "Hotel X le debe a Operadora Y" según el signo del neto (positivo = la reservante debe). */
function useNetText() {
  const { t } = useTranslation();
  const fmt = useFormat();
  return (net: number, currency: string, operatorName: string, reservantName: string) =>
    net === 0
      ? t('accounts.even')
      : net > 0
        ? t('accounts.owes', { debtor: reservantName, creditor: operatorName, amount: fmt.money(net, currency) })
        : t('accounts.owes', { debtor: operatorName, creditor: reservantName, amount: fmt.money(-net, currency) });
}

/** Descarga el detalle como CSV (se abre en Excel). */
function downloadCsv(lines: LedgerLine[], t: (k: string) => string, name: string) {
  const header = [
    t('common.date'), t('reservation.tour'), t('booking.branch'), t('common.status'), t('payment.modeLabel'), t('reservation.people'),
    t('reservation.total'), t('payment.charged'), t('alliance.commission'), t('accounts.collectedByReservant'),
    t('accounts.collectedByOperator'), t('accounts.operatorOwes'), t('accounts.reservantOwes'), t('accounts.net'),
    t('common.currency'), t('accounts.settlement'),
  ];
  const rows = lines.map((l) => [
    l.tourDate, l.tourName, l.branchName, t(`status.${l.status}`), t(`payment.mode.${l.paymentMode}`), l.participants,
    l.total, l.charged, l.commission, l.collectedByReservant, l.collectedByOperator, l.operatorOwes, l.reservantOwes, l.net,
    l.currencyCode, l.settlementStatus ? t(`status.${l.settlementStatus}`) : t('accounts.notSettled'),
  ]);
  const csv = [header, ...rows]
    .map((r) => r.map((v) => `"${String(v).replace(/"/g, '""')}"`).join(','))
    .join('\r\n');
  const url = URL.createObjectURL(new Blob(['﻿' + csv], { type: 'text/csv;charset=utf-8' }));
  const a = document.createElement('a');
  a.href = url;
  a.download = name;
  a.click();
  URL.revokeObjectURL(url);
}

/**
 * Cuentas entre aliados: cuánto se deben la operadora y la reservante por comisiones y ventas a crédito,
 * con filtro de fechas del tour, y las liquidaciones que las dos empresas concilian.
 */
export function SettlementsPage() {
  const { t } = useTranslation();
  const { can } = useAuth();
  const fmt = useFormat();
  const netText = useNetText();
  const qc = useQueryClient();
  const [from, setFrom] = useState(monthStart(today()));
  const [to, setTo] = useState(today());
  const [allianceId, setAllianceId] = useState('');
  const [selected, setSelected] = useState<BalanceRow | null>(null);
  const [lineState, setLineState] = useState('');
  const [proposing, setProposing] = useState<BalanceRow | null>(null);
  const [viewing, setViewing] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);

  const alliances = useQuery({ queryKey: ['alliances', ''], queryFn: () => api.get<Alliance[]>('/api/alliances') });
  const balances = useQuery({
    queryKey: ['balances', from, to, allianceId],
    queryFn: () => api.get<BalanceRow[]>('/api/settlements/balances', { from, to, allianceId }),
    placeholderData: keepPreviousData,
  });
  const lines = useQuery({
    queryKey: ['ledger', from, to, selected?.allianceId, selected?.currencyCode, lineState],
    queryFn: () =>
      api.get<LedgerLine[]>('/api/settlements/lines', {
        from,
        to,
        allianceId: selected!.allianceId,
        currency: selected!.currencyCode,
        state: lineState,
      }),
    enabled: selected !== null,
    placeholderData: keepPreviousData,
  });
  const settlements = useQuery({
    queryKey: ['settlements', allianceId],
    queryFn: () => api.get<Settlement[]>('/api/settlements', { allianceId }),
  });
  const refresh = () => {
    qc.invalidateQueries({ queryKey: ['balances'] });
    qc.invalidateQueries({ queryKey: ['ledger'] });
    qc.invalidateQueries({ queryKey: ['settlements'] });
    qc.invalidateQueries({ queryKey: ['settlement'] });
  };
  const canAct = can(P.commissionUpdate);
  const money = (n: number, c: string) => fmt.money(n, c);

  return (
    <>
      <PageHeader title={t('nav.accounts')} subtitle={t('accounts.subtitle')} />
      <div className="filters">
        <label className="filter-date">
          {t('common.from')} <input type="date" value={from} max={to} onChange={(e) => e.target.value && setFrom(e.target.value)} />
        </label>
        <label className="filter-date">
          {t('common.to')} <input type="date" value={to} min={from} onChange={(e) => e.target.value && setTo(e.target.value)} />
        </label>
        <select value={allianceId} onChange={(e) => setAllianceId(e.target.value)} aria-label={t('nav.alliances')}>
          <option value="">{t('accounts.allAlliances')}</option>
          {(alliances.data ?? []).map((a) => (
            <option key={a.allianceId} value={a.allianceId}>
              {a.operatorName} ↔ {a.reservantName}
            </option>
          ))}
        </select>
      </div>
      {notice ? <Notice>{notice}</Notice> : null}
      <ErrorBanner error={balances.error} />

      <Card title={t('accounts.balances')}>
        <p className="muted small">{t('accounts.balancesHelp')}</p>
        {balances.isPending ? (
          <Loading />
        ) : (
          <DataTable
            rows={balances.data ?? []}
            rowKey={(b) => `${b.allianceId}-${b.currencyCode}`}
            empty={t('accounts.empty')}
            columns={[
              {
                header: t('nav.alliances'),
                cell: (b) => (
                  <>
                    <strong>{b.operatorName}</strong> ↔ {b.reservantName}
                    <div className="muted small">{t(`alliance.period.${b.settlementPeriod}`)}</div>
                  </>
                ),
              },
              { header: t('accounts.reservations'), cell: (b) => b.reservationCount, className: 'num' },
              { header: t('payment.charged'), cell: (b) => money(b.totalCharged, b.currencyCode), className: 'num' },
              { header: t('alliance.commission'), cell: (b) => money(b.totalCommission, b.currencyCode), className: 'num' },
              { header: t('accounts.operatorOwes'), cell: (b) => money(b.operatorOwes, b.currencyCode), className: 'num' },
              { header: t('accounts.reservantOwes'), cell: (b) => money(b.reservantOwes, b.currencyCode), className: 'num' },
              {
                header: t('accounts.pending'),
                cell: (b) => (
                  <>
                    <strong>{netText(b.pendingNet, b.currencyCode, b.operatorName, b.reservantName)}</strong>
                    {b.inProcessNet !== 0 ? (
                      <div className="muted small">{t('accounts.inProcess', { amount: money(Math.abs(b.inProcessNet), b.currencyCode) })}</div>
                    ) : null}
                    {b.paidNet !== 0 ? <div className="muted small">{t('accounts.paid', { amount: money(Math.abs(b.paidNet), b.currencyCode) })}</div> : null}
                  </>
                ),
              },
              {
                header: t('alliance.credit'),
                cell: (b) =>
                  b.creditEnabled && b.creditUsed !== null
                    ? b.creditLimit !== null
                      ? `${money(b.creditUsed, b.currencyCode)} / ${money(b.creditLimit, b.currencyCode)}`
                      : money(b.creditUsed, b.currencyCode)
                    : '—',
              },
              {
                header: '',
                className: 'actions-cell',
                cell: (b) => (
                  <>
                    <Button variant="ghost" onClick={() => setSelected(b)}>
                      {t('accounts.detail')}
                    </Button>
                    {canAct ? (
                      <Button variant="ghost" onClick={() => setProposing(b)}>
                        {t('accounts.propose')}
                      </Button>
                    ) : null}
                  </>
                ),
              },
            ]}
          />
        )}
      </Card>

      {selected ? (
        <Card
          title={t('accounts.detailOf', { operator: selected.operatorName, reservant: selected.reservantName, currency: selected.currencyCode })}
          actions={
            <>
              <select value={lineState} onChange={(e) => setLineState(e.target.value)} aria-label={t('common.status')}>
                <option value="">{t('accounts.allLines')}</option>
                <option value="pending">{t('accounts.state.pending')}</option>
                <option value="in_process">{t('accounts.state.in_process')}</option>
                <option value="paid">{t('accounts.state.paid')}</option>
              </select>
              <Button
                variant="ghost"
                disabled={!lines.data?.length}
                onClick={() => downloadCsv(lines.data ?? [], t, `cuentas-${selected.reservantName}-${from}-${to}.csv`)}
              >
                {t('accounts.exportCsv')}
              </Button>
              <Button variant="ghost" onClick={() => setSelected(null)}>
                {t('common.close')}
              </Button>
            </>
          }
        >
          <ErrorBanner error={lines.error} />
          {lines.isPending ? <Loading /> : <LedgerTable lines={lines.data ?? []} />}
        </Card>
      ) : null}

      <Card title={t('accounts.settlements')}>
        <ErrorBanner error={settlements.error} />
        {settlements.isPending ? (
          <Loading />
        ) : (
          <DataTable
            rows={settlements.data ?? []}
            rowKey={(s) => s.settlementId}
            empty={t('accounts.noSettlements')}
            onRowClick={(s) => setViewing(s.settlementId)}
            columns={[
              { header: t('accounts.period'), cell: (s) => `${fmt.date(s.periodFrom)} – ${fmt.date(s.periodTo)}` },
              { header: t('nav.alliances'), cell: (s) => `${s.operatorName} ↔ ${s.reservantName}` },
              { header: t('accounts.reservations'), cell: (s) => s.reservationCount, className: 'num' },
              { header: t('accounts.net'), cell: (s) => netText(s.netAmount, s.currencyCode, s.operatorName, s.reservantName) },
              { header: t('common.status'), cell: (s) => <StatusBadge status={s.status} /> },
            ]}
          />
        )}
      </Card>

      <Modal title={t('accounts.propose')} open={proposing !== null} onClose={() => setProposing(null)}>
        {proposing ? (
          <ProposeForm
            balance={proposing}
            onDone={(s) => {
              setProposing(null);
              setNotice(t('accounts.proposed'));
              refresh();
              setViewing(s.settlementId);
            }}
            onCancel={() => setProposing(null)}
          />
        ) : null}
      </Modal>

      <Modal title={t('accounts.settlement')} open={viewing !== null} onClose={() => setViewing(null)}>
        {viewing ? <SettlementDetail id={viewing} onChanged={refresh} /> : null}
      </Modal>
    </>
  );
}

function LedgerTable({ lines }: { lines: LedgerLine[] }) {
  const { t } = useTranslation();
  const fmt = useFormat();
  const m = (l: LedgerLine, n: number) => fmt.money(n, l.currencyCode);
  return (
    <DataTable
      rows={lines}
      rowKey={(l) => l.reservationId}
      empty={t('accounts.noLines')}
      columns={[
        {
          header: t('common.date'),
          cell: (l) => (
            <Link to={`/reservations/${l.reservationId}`}>
              {fmt.date(l.tourDate)}
            </Link>
          ),
        },
        {
          header: t('reservation.tour'),
          cell: (l) => (
            <>
              {l.tourName}
              <div className="muted small">{l.branchName}</div>
            </>
          ),
        },
        {
          header: t('common.status'),
          cell: (l) => (
            <>
              <StatusBadge status={l.status} />
              <div className="muted small">{t(`payment.mode.${l.paymentMode}`)}</div>
            </>
          ),
        },
        {
          header: t('payment.charged'),
          className: 'num',
          cell: (l) => (
            <>
              {m(l, l.charged)}
              {l.exchangeRate !== 1 ? (
                <div className="muted small">
                  {t('accounts.converted', { amount: fmt.money(l.originalTotal, l.originalCurrencyCode), rate: l.exchangeRate })}
                </div>
              ) : null}
              {l.charged !== l.total ? <div className="muted small">{t('accounts.ofTotal', { total: m(l, l.total) })}</div> : null}
              {l.chargeAdjustmentReason ? <div className="muted small">{l.chargeAdjustmentReason}</div> : null}
            </>
          ),
        },
        { header: t('alliance.commission'), cell: (l) => m(l, l.commission), className: 'num' },
        { header: t('accounts.collectedByReservant'), cell: (l) => m(l, l.collectedByReservant), className: 'num' },
        { header: t('accounts.collectedByOperator'), cell: (l) => m(l, l.collectedByOperator), className: 'num' },
        { header: t('accounts.operatorOwes'), cell: (l) => m(l, l.operatorOwes), className: 'num' },
        { header: t('accounts.reservantOwes'), cell: (l) => m(l, l.reservantOwes), className: 'num' },
        {
          header: t('accounts.settlement'),
          cell: (l) => (l.settlementStatus ? <StatusBadge status={l.settlementStatus} /> : <span className="muted">{t('accounts.notSettled')}</span>),
        },
      ]}
    />
  );
}

/** Propone una liquidación con todo lo pendiente de la alianza en el período. Sugiere el último período cerrado. */
function ProposeForm({ balance, onDone, onCancel }: { balance: BalanceRow; onDone: (s: Settlement) => void; onCancel: () => void }) {
  const { t } = useTranslation();
  const suggested = lastClosedPeriod(balance.settlementPeriod, today());
  const [from, setFrom] = useState(suggested.from);
  const [to, setTo] = useState(suggested.to);
  const [notes, setNotes] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);
  const save = async () => {
    setBusy(true);
    setError(null);
    try {
      const s = await api.post<Settlement>('/api/settlements', {
        allianceId: balance.allianceId,
        currencyCode: balance.currencyCode,
        periodFrom: from,
        periodTo: to,
        notes: notes || null,
      });
      onDone(s);
    } catch (e) {
      setError(e);
    } finally {
      setBusy(false);
    }
  };
  return (
    <div className="form">
      <p className="muted">
        {t('accounts.proposeHelp', { operator: balance.operatorName, reservant: balance.reservantName, currency: balance.currencyCode })}
      </p>
      <ErrorBanner error={error} />
      <div className="form-grid">
        <Field label={t('common.from')}>
          <input type="date" value={from} max={to} onChange={(e) => setFrom(e.target.value)} />
        </Field>
        <Field label={t('common.to')} hint={t('accounts.suggestedPeriod', { period: t(`alliance.period.${balance.settlementPeriod}`) })}>
          <input type="date" value={to} min={from} max={today()} onChange={(e) => setTo(e.target.value)} />
        </Field>
        <Field label={t('common.notes')} wide>
          <textarea rows={2} value={notes} onChange={(e) => setNotes(e.target.value)} />
        </Field>
      </div>
      <div className="form-actions">
        <Button onClick={onCancel}>{t('common.cancel')}</Button>
        <Button variant="primary" busy={busy} onClick={save}>
          {t('accounts.propose')}
        </Button>
      </div>
    </div>
  );
}

/** Detalle de una liquidación con sus reservas, y las acciones de conciliación que le tocan a esta empresa. */
function SettlementDetail({ id, onChanged }: { id: string; onChanged: () => void }) {
  const { t } = useTranslation();
  const { can } = useAuth();
  const fmt = useFormat();
  const netText = useNetText();
  const qc = useQueryClient();
  const [reason, setReason] = useState('');
  const [reference, setReference] = useState('');
  const [busy, setBusy] = useState<string | null>(null);
  const [error, setError] = useState<unknown>(null);
  const q = useQuery({ queryKey: ['settlement', id], queryFn: () => api.get<Settlement>(`/api/settlements/${id}`) });

  const act = async (action: 'accept' | 'reject' | 'paid', body: unknown) => {
    setBusy(action);
    setError(null);
    try {
      await api.post(`/api/settlements/${id}/${action}`, body);
      qc.invalidateQueries({ queryKey: ['settlement', id] });
      onChanged();
    } catch (e) {
      setError(e);
    } finally {
      setBusy(null);
    }
  };

  if (q.isPending) return <Loading />;
  if (!q.data) return <ErrorBanner error={q.error} />;
  const s = q.data;
  const m = (n: number) => fmt.money(n, s.currencyCode);
  const canAct = can(P.commissionUpdate);

  return (
    <div className="form">
      <ErrorBanner error={error} />
      <dl className="details">
        <dt>{t('nav.alliances')}</dt>
        <dd>
          {s.operatorName} ↔ {s.reservantName}
        </dd>
        <dt>{t('accounts.period')}</dt>
        <dd>
          {fmt.date(s.periodFrom)} – {fmt.date(s.periodTo)}
        </dd>
        <dt>{t('common.status')}</dt>
        <dd>
          <StatusBadge status={s.status} />
          {s.rejectionReason ? <div className="muted small">{s.rejectionReason}</div> : null}
        </dd>
        <dt>{t('payment.charged')}</dt>
        <dd>{m(s.totalCharged)}</dd>
        <dt>{t('alliance.commission')}</dt>
        <dd>{m(s.totalCommission)}</dd>
        <dt>{t('accounts.operatorOwes')}</dt>
        <dd>{m(s.operatorOwes)}</dd>
        <dt>{t('accounts.reservantOwes')}</dt>
        <dd>{m(s.reservantOwes)}</dd>
        <dt>{t('accounts.net')}</dt>
        <dd>
          <strong>{netText(s.netAmount, s.currencyCode, s.operatorName, s.reservantName)}</strong>
        </dd>
        {s.paymentReference ? (
          <>
            <dt>{t('accounts.reference')}</dt>
            <dd>{s.paymentReference}</dd>
          </>
        ) : null}
        {s.notes ? (
          <>
            <dt>{t('common.notes')}</dt>
            <dd className="pre">{s.notes}</dd>
          </>
        ) : null}
      </dl>
      {s.lines && s.lines.length > 0 ? <LedgerTable lines={s.lines} /> : s.status === 'REJECTED' ? <Empty>{t('accounts.rejectedReleased')}</Empty> : null}

      {canAct && s.canAccept ? (
        <div className="form-actions">
          <span className="muted small">{t('accounts.acceptHelp')}</span>
          <Button variant="primary" busy={busy === 'accept'} onClick={() => act('accept', {})}>
            {t('accounts.accept')}
          </Button>
        </div>
      ) : null}
      {canAct && s.canMarkPaid ? (
        <div className="form-grid">
          <Field label={t('accounts.reference')} hint={t('accounts.paidHelp')}>
            <input value={reference} onChange={(e) => setReference(e.target.value)} />
          </Field>
          <div className="field">
            <span className="field-label">&nbsp;</span>
            <Button variant="primary" busy={busy === 'paid'} onClick={() => act('paid', { paymentReference: reference || null })}>
              {t('accounts.markPaid')}
            </Button>
          </div>
        </div>
      ) : null}
      {canAct && s.canReject ? (
        <div className="form-grid">
          <Field label={t('reservation.reason')}>
            <input value={reason} onChange={(e) => setReason(e.target.value)} />
          </Field>
          <div className="field">
            <span className="field-label">&nbsp;</span>
            <Button variant="danger" busy={busy === 'reject'} onClick={() => act('reject', { reason: reason || null })}>
              {t('accounts.reject')}
            </Button>
          </div>
        </div>
      ) : null}
    </div>
  );
}
