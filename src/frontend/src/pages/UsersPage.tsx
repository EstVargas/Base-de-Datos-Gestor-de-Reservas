import { useState } from 'react';
import { useNavigate, useSearchParams } from 'react-router';
import { useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { z } from 'zod';
import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api } from '../api/client';
import type { Branch, Company, Paged, User } from '../api/types';
import { useAuth } from '../auth/AuthContext';
import { P } from '../auth/permissions';
import { Button, DataTable, ErrorBanner, Field, Loading, Modal, PageHeader, Pager, StatusBadge } from '../components/ui';
import { applyServerErrors } from '../lib/forms';
import { email, optional, passwordSchema, required } from '../lib/validation';

/** Empresas que el usuario actual puede ver (todas para el Super Admin, la propia y sus aliadas para los demás). */
export function useCompanies(enabled = true) {
  return useQuery({
    queryKey: ['companies', 'all'],
    queryFn: () => api.get<Paged<Company>>('/api/companies', { pageSize: 200 }),
    enabled,
    select: (d) => d.items,
  });
}

export function rolesFor(company: Company | undefined): string[] {
  if (!company) return ['SUPER_ADMIN'];
  return company.type === 'OPERATOR' ? ['COMPANY_ADMIN', 'OPERATOR'] : ['COMPANY_ADMIN', 'RESERVANT_AGENT'];
}

export const needsBranch = (role: string) => role === 'OPERATOR' || role === 'RESERVANT_AGENT';

export function UsersPage() {
  const { t } = useTranslation();
  const { can, isSuperAdmin, user } = useAuth();
  const navigate = useNavigate();
  const qc = useQueryClient();
  const [params, setParams] = useSearchParams();
  const companyId = params.get('companyId') ?? (isSuperAdmin ? '' : (user?.companyId ?? ''));
  const [search, setSearch] = useState('');
  const [page, setPage] = useState(1);
  const [creating, setCreating] = useState(false);

  const companies = useCompanies(can(P.companyView));
  const companyName = (id: string | null) =>
    id ? (companies.data?.find((c) => c.companyId === id)?.commercialName ?? '—') : t('user.platform');

  const list = useQuery({
    queryKey: ['users', { companyId, search, page }],
    queryFn: () => api.get<Paged<User>>('/api/users', { companyId, search, page, pageSize: 25 }),
    placeholderData: keepPreviousData,
  });

  return (
    <>
      <PageHeader
        title={t('nav.users')}
        actions={
          can(P.userCreate) ? (
            <Button variant="primary" onClick={() => setCreating(true)}>
              + {t('user.new')}
            </Button>
          ) : null
        }
      />
      <div className="filters">
        <input
          type="search"
          placeholder={t('user.searchPlaceholder')}
          value={search}
          onChange={(e) => {
            setSearch(e.target.value);
            setPage(1);
          }}
        />
        {isSuperAdmin ? (
          <select
            value={companyId}
            onChange={(e) => {
              setParams(e.target.value ? { companyId: e.target.value } : {});
              setPage(1);
            }}
          >
            <option value="">{t('user.allCompanies')}</option>
            {(companies.data ?? []).map((c) => (
              <option key={c.companyId} value={c.companyId}>
                {c.commercialName}
              </option>
            ))}
          </select>
        ) : null}
      </div>
      <ErrorBanner error={list.error} />
      {list.isPending ? (
        <Loading />
      ) : list.data ? (
        <>
          <DataTable
            rows={list.data.items}
            rowKey={(u) => u.userId}
            onRowClick={(u) => navigate(`/users/${u.userId}`)}
            empty={t('user.empty')}
            columns={[
              {
                header: t('common.name'),
                cell: (u) => (
                  <>
                    <strong>
                      {u.firstName} {u.lastName}
                    </strong>
                    <div className="muted small">{u.email}</div>
                  </>
                ),
              },
              { header: t('user.role'), cell: (u) => t(`role.${u.role}`, u.role) },
              ...(isSuperAdmin ? [{ header: t('user.company'), cell: (u: User) => companyName(u.companyId) }] : []),
              { header: t('common.status'), cell: (u) => <StatusBadge status={u.status} /> },
            ]}
          />
          <Pager page={list.data.page} pageSize={list.data.pageSize} total={list.data.total} onPage={setPage} />
        </>
      ) : null}

      <Modal title={t('user.new')} open={creating} onClose={() => setCreating(false)}>
        {creating ? (
          <CreateUserForm
            companies={companies.data ?? []}
            defaultCompanyId={companyId}
            onDone={(u) => {
              qc.invalidateQueries({ queryKey: ['users'] });
              setCreating(false);
              navigate(`/users/${u.userId}`);
            }}
            onCancel={() => setCreating(false)}
          />
        ) : null}
      </Modal>
    </>
  );
}

function CreateUserForm({
  companies,
  defaultCompanyId,
  onDone,
  onCancel,
}: {
  companies: Company[];
  defaultCompanyId: string;
  onDone: (u: User) => void;
  onCancel: () => void;
}) {
  const { t } = useTranslation();
  const { isSuperAdmin, user } = useAuth();
  const [error, setError] = useState<unknown>(null);

  const schema = z
    .object({
      companyId: z.string(),
      branchId: z.string(),
      role: z.string().min(1, t('validation.required')),
      firstName: required(t),
      lastName: required(t),
      email: email(t),
      phone: optional(),
      password: passwordSchema(t),
    })
    .refine((v) => !needsBranch(v.role) || v.branchId, { path: ['branchId'], message: t('validation.required') });
  type Values = z.infer<typeof schema>;

  const ownCompany = isSuperAdmin ? '' : (user?.companyId ?? '');
  const { register, handleSubmit, formState, watch, setValue, setError: setFieldError } = useForm<Values>({
    resolver: zodResolver(schema),
    defaultValues: {
      companyId: defaultCompanyId || ownCompany,
      branchId: '',
      role: '',
      firstName: '',
      lastName: '',
      email: '',
      phone: '',
      password: '',
    },
  });
  const e = formState.errors;
  const companyId = watch('companyId');
  const role = watch('role');
  const company = companies.find((c) => c.companyId === companyId);
  const roles = rolesFor(company);

  const branches = useQuery({
    queryKey: ['branches', companyId],
    queryFn: () => api.get<Branch[]>(`/api/companies/${companyId}/branches`),
    enabled: !!companyId,
  });

  const submit = handleSubmit(async (v) => {
    setError(null);
    try {
      const created = await api.post<User>('/api/users', {
        companyId: v.companyId || null,
        branchId: v.branchId || null,
        role: v.role,
        firstName: v.firstName,
        lastName: v.lastName,
        email: v.email,
        phone: v.phone || null,
        password: v.password,
      });
      onDone(created);
    } catch (err) {
      if (!applyServerErrors(err, setFieldError, Object.keys(schema.shape))) setError(err);
    }
  });

  return (
    <form onSubmit={submit} noValidate className="form">
      <ErrorBanner error={error} />
      <div className="form-grid">
        {isSuperAdmin ? (
          <Field label={t('user.company')} error={e.companyId?.message}>
            <select
              {...register('companyId', {
                onChange: () => {
                  setValue('role', '');
                  setValue('branchId', '');
                },
              })}
            >
              <option value="">{t('user.platform')}</option>
              {companies.map((c) => (
                <option key={c.companyId} value={c.companyId}>
                  {c.commercialName}
                </option>
              ))}
            </select>
          </Field>
        ) : null}
        <Field label={t('user.role')} error={e.role?.message}>
          <select {...register('role')}>
            <option value="">{t('common.choose')}</option>
            {roles.map((r) => (
              <option key={r} value={r}>
                {t(`role.${r}`)}
              </option>
            ))}
          </select>
        </Field>
        {companyId ? (
          <Field
            label={t('user.branch')}
            error={e.branchId?.message}
            hint={needsBranch(role) ? undefined : t('user.branchOptional')}
          >
            <select {...register('branchId')}>
              <option value="">{t('common.none')}</option>
              {(branches.data ?? [])
                .filter((b) => b.status === 'ACTIVE')
                .map((b) => (
                  <option key={b.branchId} value={b.branchId}>
                    {b.name}
                  </option>
                ))}
            </select>
          </Field>
        ) : null}
        <Field label={t('user.firstName')} error={e.firstName?.message}>
          <input {...register('firstName')} />
        </Field>
        <Field label={t('user.lastName')} error={e.lastName?.message}>
          <input {...register('lastName')} />
        </Field>
        <Field label={t('common.email')} error={e.email?.message}>
          <input type="email" autoComplete="off" {...register('email')} />
        </Field>
        <Field label={t('common.phone')} error={e.phone?.message}>
          <input type="tel" {...register('phone')} />
        </Field>
        <Field label={t('user.initialPassword')} error={e.password?.message} hint={t('validation.passwordRule')}>
          <input type="text" autoComplete="new-password" {...register('password')} />
        </Field>
      </div>
      <div className="form-actions">
        <Button onClick={onCancel}>{t('common.cancel')}</Button>
        <Button type="submit" variant="primary" busy={formState.isSubmitting}>
          {t('common.save')}
        </Button>
      </div>
    </form>
  );
}
