import { useState } from 'react';
import { Link, useParams } from 'react-router';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api } from '../api/client';
import type { Branch, BranchInput, Company, CompanyInput } from '../api/types';
import { useAuth } from '../auth/AuthContext';
import { P } from '../auth/permissions';
import { Button, Card, DataTable, ErrorBanner, Loading, Modal, PageHeader, StatusChanger } from '../components/ui';
import { BranchForm, CompanyForm } from '../components/forms/OrganizationForms';
import { InclusionListEditor } from '../components/forms/Inclusions';

export function CompanyDetailPage() {
  const { id = '' } = useParams();
  const { t } = useTranslation();
  const { can, isSuperAdmin } = useAuth();
  const qc = useQueryClient();
  const [editing, setEditing] = useState(false);
  const [branchForm, setBranchForm] = useState<Branch | 'new' | null>(null);
  const [actionError, setActionError] = useState<unknown>(null);

  const company = useQuery({ queryKey: ['company', id], queryFn: () => api.get<Company>(`/api/companies/${id}`) });
  const branches = useQuery({ queryKey: ['branches', id], queryFn: () => api.get<Branch[]>(`/api/companies/${id}/branches`) });

  const refresh = () => {
    qc.invalidateQueries({ queryKey: ['company', id] });
    qc.invalidateQueries({ queryKey: ['companies'] });
    qc.invalidateQueries({ queryKey: ['branches', id] });
  };

  const update = useMutation({
    mutationFn: (v: CompanyInput) => api.put<Company>(`/api/companies/${id}`, v),
    onSuccess: () => {
      refresh();
      setEditing(false);
    },
  });
  const saveBranch = useMutation({
    mutationFn: (v: BranchInput) =>
      branchForm && branchForm !== 'new'
        ? api.put<Branch>(`/api/branches/${branchForm.branchId}`, v)
        : api.post<Branch>(`/api/companies/${id}/branches`, v),
    onSuccess: () => {
      refresh();
      setBranchForm(null);
    },
  });

  if (company.isPending) return <Loading />;
  if (company.error || !company.data) return <ErrorBanner error={company.error} />;
  const c = company.data;
  const canEdit = can(P.companyUpdate);

  return (
    <>
      <PageHeader
        title={c.commercialName}
        subtitle={`${t(`companyType.${c.type}`)} · ${c.code}`}
        actions={
          <>
            {can(P.userView) ? (
              <Link className="btn btn-secondary" to={`/users?companyId=${c.companyId}`}>
                {t('nav.users')}
              </Link>
            ) : null}
            {isSuperAdmin ? (
              <Link className="btn btn-secondary" to={`/websites?companyId=${c.companyId}`}>
                {t('nav.websites')}
              </Link>
            ) : null}
            {canEdit ? (
              <Button variant="primary" onClick={() => setEditing(true)}>
                {t('common.edit')}
              </Button>
            ) : null}
          </>
        }
      />
      <ErrorBanner error={actionError} />
      <div className="grid-2">
        <Card title={t('company.details')}>
          <dl className="details">
            <dt>{t('common.status')}</dt>
            <dd>
              <StatusChanger
                current={c.status}
                options={['ACTIVE', 'SUSPENDED', 'INACTIVE']}
                disabled={!isSuperAdmin || !can(P.companyDisable)}
                onChange={async (status) => {
                  await api.post(`/api/companies/${id}/status`, { status });
                  refresh();
                }}
              />
            </dd>
            <dt>{t('company.legalName')}</dt>
            <dd>{c.legalName}</dd>
            <dt>{t('company.taxId')}</dt>
            <dd>{c.taxIdentification ?? '—'}</dd>
            <dt>{t('common.email')}</dt>
            <dd>{c.email ?? '—'}</dd>
            <dt>{t('common.phone')}</dt>
            <dd>{c.phone ?? '—'}</dd>
            <dt>{t('common.address')}</dt>
            <dd>{c.address ?? '—'}</dd>
            <dt>{t('common.country')}</dt>
            <dd>{c.countryCode}</dd>
            <dt>{t('common.currency')}</dt>
            <dd>{c.currencyCode}</dd>
            <dt>{t('common.timeZone')}</dt>
            <dd>{c.timeZoneId}</dd>
          </dl>
        </Card>

        <Card
          title={t('branch.title')}
          actions={
            canEdit ? (
              <Button onClick={() => setBranchForm('new')}>+ {t('branch.new')}</Button>
            ) : null
          }
        >
          {branches.isPending ? (
            <Loading />
          ) : (
            <DataTable
              rows={branches.data ?? []}
              rowKey={(b) => b.branchId}
              empty={t('branch.empty')}
              columns={[
                {
                  header: t('common.name'),
                  cell: (b) => (
                    <>
                      <strong>{b.name}</strong>
                      <div className="muted small">{b.code}</div>
                    </>
                  ),
                },
                {
                  header: t('common.status'),
                  cell: (b) => (
                    <StatusChanger
                      current={b.status}
                      options={['ACTIVE', 'INACTIVE']}
                      disabled={!canEdit}
                      onChange={async (status) => {
                        await api.post(`/api/branches/${b.branchId}/status`, { status });
                        refresh();
                      }}
                    />
                  ),
                },
                {
                  header: '',
                  className: 'actions-cell',
                  cell: (b) =>
                    canEdit ? (
                      <div className="row-actions">
                        <Button variant="ghost" onClick={() => setBranchForm(b)}>
                          {t('common.edit')}
                        </Button>
                        <Button
                          variant="ghost"
                          onClick={async () => {
                            if (!window.confirm(t('branch.confirmDelete', { name: b.name }))) return;
                            setActionError(null);
                            try {
                              await api.del(`/api/branches/${b.branchId}`);
                              refresh();
                            } catch (e) {
                              setActionError(e);
                            }
                          }}
                        >
                          {t('common.delete')}
                        </Button>
                      </div>
                    ) : null,
                },
              ]}
            />
          )}
        </Card>
      </div>

      {c.type === 'OPERATOR' && can(P.tourView) ? (
        <Card title={t('inclusion.listTitle')}>
          <InclusionListEditor companyId={c.companyId} canEdit={can(P.tourIncludes)} />
        </Card>
      ) : null}

      <Modal title={t('company.edit')} open={editing} onClose={() => setEditing(false)}>
        <CompanyForm initial={c} onSubmit={(v) => update.mutateAsync(v)} onCancel={() => setEditing(false)} />
      </Modal>
      <Modal
        title={branchForm === 'new' ? t('branch.new') : t('branch.edit')}
        open={branchForm !== null}
        onClose={() => setBranchForm(null)}
      >
        <BranchForm
          key={branchForm === 'new' ? 'new' : branchForm?.branchId}
          initial={branchForm && branchForm !== 'new' ? branchForm : undefined}
          defaults={{ countryCode: c.countryCode, timeZoneId: c.timeZoneId }}
          onSubmit={(v) => saveBranch.mutateAsync(v)}
          onCancel={() => setBranchForm(null)}
        />
      </Modal>
    </>
  );
}
