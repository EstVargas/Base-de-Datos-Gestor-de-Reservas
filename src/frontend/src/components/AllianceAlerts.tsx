import { useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';
import { api } from '../api/client';
import type { Alliance, AllianceChange } from '../api/types';
import { useAuth } from '../auth/AuthContext';
import { P } from '../auth/permissions';
import { useFormat } from '../lib/format';

/** Avisos para el administrador de la reservante: alianzas por aceptar y condiciones que la operadora cambió hace poco. */
export function AllianceAlerts({ linkToPage = false }: { linkToPage?: boolean }) {
  const { t } = useTranslation();
  const { can, user } = useAuth();
  const enabled = can(P.companyView) && can(P.companyUpdate) && user?.companyId != null;
  const pending = useQuery({
    queryKey: ['alliances', 'PENDING'],
    queryFn: () => api.get<Alliance[]>('/api/alliances', { status: 'PENDING' }),
    enabled,
    select: (rows) => rows.filter((a) => a.reservantCompanyId === user?.companyId),
  });
  const changes = useQuery({
    queryKey: ['alliances', 'changes'],
    queryFn: () => api.get<AllianceChange[]>('/api/alliances/changes', { days: 30 }),
    enabled,
    select: (rows) => rows.filter((c) => c.reservantCompanyId === user?.companyId),
  });

  return (
    <>
      {pending.data?.length ? (
        <div className="alert alert-info" role="status">
          <strong>{t('alliance.pendingNotice', { count: pending.data.length })}</strong>{' '}
          {pending.data.map((a) => a.operatorName).join(', ')}.{' '}
          {linkToPage ? <Link to="/alliances">{t('alliance.review')}</Link> : null}
        </div>
      ) : null}
      {changes.data?.length ? (
        <div className="alert alert-info" role="status">
          <strong>{t('alliance.changesNotice')}</strong>
          <ul>
            {changes.data.slice(0, 10).map((c, i) => (
              <ChangeLine key={i} change={c} />
            ))}
          </ul>
        </div>
      ) : null}
    </>
  );
}

function ChangeLine({ change: c }: { change: AllianceChange }) {
  const { t } = useTranslation();
  const fmt = useFormat();
  const show = (value: string | null) => {
    if (value === null) return t(c.field === 'CreditLimit' ? 'alliance.creditNoLimit' : 'alliance.changeNone');
    switch (c.field) {
      case 'CommissionType':
        return t(`alliance.${value}`, value);
      case 'CreditEnabled':
        return t(value === 'True' ? 'alliance.changeYes' : 'alliance.noCredit');
      case 'StartDate':
      case 'EndDate':
        return fmt.date(value);
      case 'SettlementPeriod':
        return t(`alliance.period.${value}`, value);
      case 'CurrencyMode':
        return t(`alliance.currencyModes.${value}`, value);
      case 'CommissionValue':
      case 'CreditLimit':
      case 'ExchangeRate':
        return String(Number(value));
      default:
        return value;
    }
  };
  return (
    <li>
      {fmt.dateTime(c.occurredAt)} · {c.operatorName}
      {c.tourName ? ` · ${c.tourName}` : ''}: {t(`alliance.changeField.${c.field}`, c.field)}, {show(c.previous)} → {show(c.current)}
    </li>
  );
}
