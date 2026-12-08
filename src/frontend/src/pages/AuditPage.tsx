import { Fragment, useState } from 'react';
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api } from '../api/client';
import type { AuditEntry, Paged } from '../api/types';
import { Empty, ErrorBanner, Loading, PageHeader, Pager } from '../components/ui';
import { useFormat } from '../lib/format';

const ENTITIES = ['Reservation', 'Participant', 'ReservationStatusHistory', 'Tour', 'TourSchedule', 'OperationCalendarException', 'Company', 'Branch', 'Alliance', 'User', 'UserPermission', 'Notification'];

function pretty(json: string | null) {
  if (!json) return '—';
  try {
    return JSON.stringify(JSON.parse(json), null, 2);
  } catch {
    return json;
  }
}

export function AuditPage() {
  const { t } = useTranslation();
  const fmt = useFormat();
  const [entity, setEntity] = useState('');
  const [from, setFrom] = useState('');
  const [to, setTo] = useState('');
  const [page, setPage] = useState(1);
  const [open, setOpen] = useState<string | null>(null);

  const q = useQuery({
    queryKey: ['audit', { entity, from, to, page }],
    queryFn: () => api.get<Paged<AuditEntry>>('/api/audit', { entity, from, to, page, pageSize: 50 }),
    placeholderData: keepPreviousData,
  });

  return (
    <>
      <PageHeader title={t('nav.audit')} subtitle={t('audit.subtitle')} />
      <div className="filters">
        <select value={entity} onChange={(e) => { setEntity(e.target.value); setPage(1); }} aria-label={t('audit.entity')}>
          <option value="">{t('audit.allEntities')}</option>
          {ENTITIES.map((x) => (
            <option key={x} value={x}>{x}</option>
          ))}
        </select>
        <label className="filter-date">
          <span>{t('common.from')}</span>
          <input type="date" value={from} onChange={(e) => { setFrom(e.target.value); setPage(1); }} />
        </label>
        <label className="filter-date">
          <span>{t('common.to')}</span>
          <input type="date" value={to} onChange={(e) => { setTo(e.target.value); setPage(1); }} />
        </label>
      </div>
      <ErrorBanner error={q.error} />
      {q.isPending ? (
        <Loading />
      ) : !q.data || q.data.items.length === 0 ? (
        <Empty>{t('audit.empty')}</Empty>
      ) : (
        <>
          <div className="table-wrap">
            <table className="table">
              <thead>
                <tr>
                  <th>{t('audit.when')}</th>
                  <th>{t('audit.user')}</th>
                  <th>{t('audit.action')}</th>
                  <th>{t('audit.entity')}</th>
                </tr>
              </thead>
              <tbody>
                {q.data.items.map((a) => (
                  <Fragment key={a.auditLogId}>
                    <tr className="clickable" onClick={() => setOpen(open === a.auditLogId ? null : a.auditLogId)}>
                      <td data-label={t('audit.when')}>{fmt.dateTime(a.occurredAt)}</td>
                      <td data-label={t('audit.user')}>{a.userEmail ?? '—'}</td>
                      <td data-label={t('audit.action')}><code>{a.action}</code></td>
                      <td data-label={t('audit.entity')}>{a.entityName}</td>
                    </tr>
                    {open === a.auditLogId ? (
                      <tr className="audit-detail">
                        <td colSpan={4}>
                          <div className="audit-values">
                            <div>
                              <div className="field-label">{t('audit.before')}</div>
                              <pre>{pretty(a.previousValues)}</pre>
                            </div>
                            <div>
                              <div className="field-label">{t('audit.after')}</div>
                              <pre>{pretty(a.newValues)}</pre>
                            </div>
                          </div>
                          <div className="muted small">ID {a.recordId}{a.ipAddress ? ` · IP ${a.ipAddress}` : ''}</div>
                        </td>
                      </tr>
                    ) : null}
                  </Fragment>
                ))}
              </tbody>
            </table>
          </div>
          <Pager page={q.data.page} pageSize={q.data.pageSize} total={q.data.total} onPage={setPage} />
        </>
      )}
    </>
  );
}
