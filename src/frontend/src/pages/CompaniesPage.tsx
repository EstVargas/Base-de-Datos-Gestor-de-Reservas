import { useState } from 'react';
import { useNavigate } from 'react-router';
import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api } from '../api/client';
import type { Company, CompanyInput, Paged } from '../api/types';
import { useAuth } from '../auth/AuthContext';
import { P } from '../auth/permissions';
import { Button, DataTable, ErrorBanner, Loading, Modal, PageHeader, Pager, StatusBadge } from '../components/ui';
import { CompanyForm } from '../components/forms/OrganizationForms';

export function CompaniesPage() {
  const { t } = useTranslation();
  const { can } = useAuth();
  const navigate = useNavigate();
  const qc = useQueryClient();
  const [search, setSearch] = useState('');
  const [type, setType] = useState('');
  const [page, setPage] = useState(1);
  const [creating, setCreating] = useState(false);

  const query = useQuery({
    queryKey: ['companies', { search, type, page }],
    queryFn: () => api.get<Paged<Company>>('/api/companies', { search, type, page, pageSize: 25 }),
    placeholderData: keepPreviousData,
  });

  const create = useMutation({
    mutationFn: (v: CompanyInput) => api.post<Company>('/api/companies', v),
    onSuccess: (c) => {
      qc.invalidateQueries({ queryKey: ['companies'] });
      setCreating(false);
      navigate(`/companies/${c.companyId}`);
    },
  });

  return (
    <>
      <PageHeader
        title={t('nav.companies')}
        subtitle={t('company.listSubtitle')}
        actions={
          can(P.companyCreate) ? (
            <Button variant="primary" onClick={() => setCreating(true)}>
              + {t('company.new')}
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
        <select
          value={type}
          onChange={(e) => {
            setType(e.target.value);
            setPage(1);
          }}
        >
          <option value="">{t('company.allTypes')}</option>
          <option value="OPERATOR">{t('companyType.OPERATOR')}</option>
          <option value="RESERVANT">{t('companyType.RESERVANT')}</option>
        </select>
      </div>
      <ErrorBanner error={query.error} />
      {query.isPending ? (
        <Loading />
      ) : query.data ? (
        <>
          <DataTable
            rows={query.data.items}
            rowKey={(c) => c.companyId}
            onRowClick={(c) => navigate(`/companies/${c.companyId}`)}
            empty={t('company.empty')}
            columns={[
              { header: t('common.name'), cell: (c) => <strong>{c.commercialName}</strong> },
              { header: t('common.code'), cell: (c) => c.code },
              { header: t('company.type'), cell: (c) => t(`companyType.${c.type}`) },
              { header: t('common.country'), cell: (c) => c.countryCode },
              { header: t('common.status'), cell: (c) => <StatusBadge status={c.status} /> },
            ]}
          />
          <Pager page={query.data.page} pageSize={query.data.pageSize} total={query.data.total} onPage={setPage} />
        </>
      ) : null}

      <Modal title={t('company.new')} open={creating} onClose={() => setCreating(false)}>
        <CompanyForm onSubmit={(v) => create.mutateAsync(v)} onCancel={() => setCreating(false)} />
      </Modal>
    </>
  );
}
