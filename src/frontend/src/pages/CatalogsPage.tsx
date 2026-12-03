import { Fragment } from 'react';
import { useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api } from '../api/client';
import type { Catalogs } from '../api/types';
import { Card, ErrorBanner, Loading, PageHeader } from '../components/ui';

/** Roles y permisos de la base de datos. Son de solo lectura: cambian con los scripts de seed, no desde la app. */
export function CatalogsPage() {
  const { t } = useTranslation();
  const q = useQuery({ queryKey: ['catalogs'], queryFn: () => api.get<Catalogs>('/api/catalogs') });
  if (q.isPending) return <Loading />;
  if (!q.data) return <ErrorBanner error={q.error} />;
  const { roles, permissions } = q.data;
  const modules = [...new Set(permissions.map((p) => p.module))];

  return (
    <>
      <PageHeader title={t('nav.catalogs')} subtitle={t('catalogs.subtitle')} />
      <Card title={t('catalogs.matrix')}>
        <div className="table-wrap matrix-wrap">
          <table className="table matrix">
            <thead>
              <tr>
                <th>{t('catalogs.permission')}</th>
                {roles.map((r) => (
                  <th key={r.code} className="center">
                    {t(`role.${r.code}`, r.name)}
                  </th>
                ))}
              </tr>
            </thead>
            <tbody>
              {modules.map((m) => (
                <Fragment key={m}>
                  <tr className="matrix-module">
                    <td colSpan={roles.length + 1}>{t(`permModule.${m}`, m)}</td>
                  </tr>
                  {permissions
                    .filter((p) => p.module === m)
                    .map((p) => (
                      <tr key={p.code}>
                        <td>
                          <code>{p.code}</code>
                        </td>
                        {roles.map((r) => (
                          <td key={r.code} className="center">
                            {r.permissions.includes(p.code) ? '✓' : ''}
                          </td>
                        ))}
                      </tr>
                    ))}
                </Fragment>
              ))}
            </tbody>
          </table>
        </div>
      </Card>
    </>
  );
}
