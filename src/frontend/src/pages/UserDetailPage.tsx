import { useState } from 'react';
import { useParams } from 'react-router';
import { useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { z } from 'zod';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api } from '../api/client';
import type { Branch, Catalogs, User, UserPermissions } from '../api/types';
import { useAuth } from '../auth/AuthContext';
import { P } from '../auth/permissions';
import { Button, Card, ErrorBanner, Field, Loading, Modal, Notice, PageHeader, StatusChanger } from '../components/ui';
import { applyServerErrors } from '../lib/forms';
import { useFormat } from '../lib/format';
import { optional, passwordSchema, required } from '../lib/validation';
import { needsBranch, rolesFor, useCompanies } from './UsersPage';

export function UserDetailPage() {
  const { id = '' } = useParams();
  const { t } = useTranslation();
  const { can, user: me } = useAuth();
  const fmt = useFormat();
  const qc = useQueryClient();
  const [editing, setEditing] = useState(false);
  const [resetting, setResetting] = useState(false);
  const [notice, setNotice] = useState<string | null>(null);
  const [error, setError] = useState<unknown>(null);

  const user = useQuery({ queryKey: ['user', id], queryFn: () => api.get<User>(`/api/users/${id}`) });
  const companies = useCompanies(can(P.companyView));
  const company = companies.data?.find((c) => c.companyId === user.data?.companyId);
  const branches = useQuery({
    queryKey: ['branches', user.data?.companyId],
    queryFn: () => api.get<Branch[]>(`/api/companies/${user.data!.companyId}/branches`),
    enabled: !!user.data?.companyId,
  });

  const refresh = () => {
    qc.invalidateQueries({ queryKey: ['user', id] });
    qc.invalidateQueries({ queryKey: ['users'] });
    qc.invalidateQueries({ queryKey: ['user-permissions', id] });
  };

  if (user.isPending) return <Loading />;
  if (!user.data) return <ErrorBanner error={user.error} />;
  const u = user.data;
  const isMe = u.userId === me?.userId;
  const branchName = branches.data?.find((b) => b.branchId === u.branchId)?.name;

  return (
    <>
      <PageHeader
        title={`${u.firstName} ${u.lastName}`}
        subtitle={u.email}
        actions={
          <>
            {can(P.userResetPassword) && !isMe ? <Button onClick={() => setResetting(true)}>{t('user.resetPassword')}</Button> : null}
            {can(P.userUpdate) ? (
              <Button variant="primary" onClick={() => setEditing(true)}>
                {t('common.edit')}
              </Button>
            ) : null}
          </>
        }
      />
      {notice ? <Notice>{notice}</Notice> : null}
      <ErrorBanner error={error} />
      <div className="grid-2">
        <Card title={t('user.details')}>
          <dl className="details">
            <dt>{t('common.status')}</dt>
            <dd>
              <StatusChanger
                current={u.status}
                options={['ACTIVE', 'INACTIVE', 'SUSPENDED']}
                disabled={!can(P.userDisable) || isMe}
                onChange={async (status) => {
                  await api.post(`/api/users/${id}/status`, { status });
                  refresh();
                }}
              />
            </dd>
            <dt>{t('user.role')}</dt>
            <dd>
              {can(P.userAssignRole) && !isMe && u.role !== 'SUPER_ADMIN' ? (
                <select
                  value={u.role}
                  onChange={async (e) => {
                    setError(null);
                    try {
                      await api.put(`/api/users/${id}/role`, { role: e.target.value });
                      refresh();
                    } catch (err) {
                      setError(err);
                    }
                  }}
                >
                  {rolesFor(company).map((r) => (
                    <option key={r} value={r}>
                      {t(`role.${r}`)}
                    </option>
                  ))}
                </select>
              ) : (
                t(`role.${u.role}`, u.role)
              )}
            </dd>
            <dt>{t('user.company')}</dt>
            <dd>{company?.commercialName ?? (u.companyId ? '—' : t('user.platform'))}</dd>
            <dt>{t('user.branch')}</dt>
            <dd>{branchName ?? '—'}</dd>
            <dt>{t('common.phone')}</dt>
            <dd>{u.phone ?? '—'}</dd>
            <dt>{t('user.lastLogin')}</dt>
            <dd>{u.lastLoginAt ? fmt.dateTime(u.lastLoginAt) : t('user.never')}</dd>
            {u.lockedUntil ? (
              <>
                <dt>{t('user.lockedUntil')}</dt>
                <dd>{fmt.dateTime(u.lockedUntil)}</dd>
              </>
            ) : null}
          </dl>
        </Card>
        {can(P.permissionView) ? <PermissionsCard userId={id} editable={can(P.permissionAssign) && !isMe} onError={setError} /> : null}
      </div>

      <Modal title={t('user.edit')} open={editing} onClose={() => setEditing(false)}>
        {editing ? (
          <EditUserForm
            user={u}
            branches={branches.data ?? []}
            onDone={() => {
              refresh();
              setEditing(false);
            }}
            onCancel={() => setEditing(false)}
          />
        ) : null}
      </Modal>
      <Modal title={t('user.resetPassword')} open={resetting} onClose={() => setResetting(false)}>
        {resetting ? (
          <ResetPasswordForm
            userId={id}
            onDone={() => {
              setResetting(false);
              setNotice(t('user.passwordReset'));
            }}
            onCancel={() => setResetting(false)}
          />
        ) : null}
      </Modal>
    </>
  );
}

function EditUserForm({ user, branches, onDone, onCancel }: { user: User; branches: Branch[]; onDone: () => void; onCancel: () => void }) {
  const { t } = useTranslation();
  const [error, setError] = useState<unknown>(null);
  const schema = z
    .object({ firstName: required(t), lastName: required(t), phone: optional(), branchId: z.string() })
    .refine((v) => !needsBranch(user.role) || v.branchId, { path: ['branchId'], message: t('validation.required') });
  type Values = z.infer<typeof schema>;
  const { register, handleSubmit, formState, setError: setFieldError } = useForm<Values>({
    resolver: zodResolver(schema),
    defaultValues: { firstName: user.firstName, lastName: user.lastName, phone: user.phone ?? '', branchId: user.branchId ?? '' },
  });
  const e = formState.errors;
  const submit = handleSubmit(async (v) => {
    setError(null);
    try {
      await api.put(`/api/users/${user.userId}`, {
        firstName: v.firstName,
        lastName: v.lastName,
        phone: v.phone || null,
        branchId: v.branchId || null,
      });
      onDone();
    } catch (err) {
      if (!applyServerErrors(err, setFieldError, Object.keys(schema.shape))) setError(err);
    }
  });
  return (
    <form onSubmit={submit} noValidate className="form">
      <ErrorBanner error={error} />
      <div className="form-grid">
        <Field label={t('user.firstName')} error={e.firstName?.message}>
          <input {...register('firstName')} />
        </Field>
        <Field label={t('user.lastName')} error={e.lastName?.message}>
          <input {...register('lastName')} />
        </Field>
        <Field label={t('common.phone')} error={e.phone?.message}>
          <input type="tel" {...register('phone')} />
        </Field>
        {user.companyId ? (
          <Field label={t('user.branch')} error={e.branchId?.message}>
            <select {...register('branchId')}>
              <option value="">{t('common.none')}</option>
              {branches.map((b) => (
                <option key={b.branchId} value={b.branchId}>
                  {b.name}
                </option>
              ))}
            </select>
          </Field>
        ) : null}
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

function ResetPasswordForm({ userId, onDone, onCancel }: { userId: string; onDone: () => void; onCancel: () => void }) {
  const { t } = useTranslation();
  const [error, setError] = useState<unknown>(null);
  const schema = z.object({ newPassword: passwordSchema(t) });
  const { register, handleSubmit, formState } = useForm<z.infer<typeof schema>>({ resolver: zodResolver(schema) });
  const submit = handleSubmit(async (v) => {
    setError(null);
    try {
      await api.post(`/api/users/${userId}/reset-password`, v);
      onDone();
    } catch (err) {
      setError(err);
    }
  });
  return (
    <form onSubmit={submit} noValidate className="form">
      <p className="muted">{t('user.resetHelp')}</p>
      <ErrorBanner error={error} />
      <Field label={t('account.newPassword')} error={formState.errors.newPassword?.message} hint={t('validation.passwordRule')}>
        <input type="text" autoComplete="new-password" {...register('newPassword')} />
      </Field>
      <div className="form-actions">
        <Button onClick={onCancel}>{t('common.cancel')}</Button>
        <Button type="submit" variant="primary" busy={formState.isSubmitting}>
          {t('user.resetPassword')}
        </Button>
      </div>
    </form>
  );
}

/** Permisos efectivos = los del rol + los concedidos − los denegados. Un permiso denegado siempre gana. */
function PermissionsCard({ userId, editable, onError }: { userId: string; editable: boolean; onError: (e: unknown) => void }) {
  const { t } = useTranslation();
  const qc = useQueryClient();
  const [busy, setBusy] = useState<string | null>(null);
  const perms = useQuery({
    queryKey: ['user-permissions', userId],
    queryFn: () => api.get<UserPermissions>(`/api/users/${userId}/permissions`),
  });
  const catalogs = useQuery({ queryKey: ['catalogs'], queryFn: () => api.get<Catalogs>('/api/catalogs'), staleTime: 5 * 60_000 });

  if (perms.isPending || catalogs.isPending) return <Card title={t('user.permissions')}><Loading /></Card>;
  if (!perms.data || !catalogs.data) return <Card title={t('user.permissions')}><ErrorBanner error={perms.error ?? catalogs.error} /></Card>;

  const effective = new Set(perms.data.effective);
  const roleSet = new Set(catalogs.data.roles.find((r) => r.code === perms.data.role)?.permissions ?? []);
  const active = new Map(perms.data.exceptions.filter((x) => !x.revokedAt).map((x) => [x.code, x]));
  const modules = [...new Set(catalogs.data.permissions.map((p) => p.module))];

  const act = async (code: string, action: 'grant' | 'deny' | 'reset') => {
    setBusy(code);
    onError(null);
    try {
      if (action === 'reset') await api.del(`/api/users/${userId}/permissions/${code}`);
      else await api.put(`/api/users/${userId}/permissions/${code}`, { isGranted: action === 'grant', expiresAt: null, reason: null });
      await qc.invalidateQueries({ queryKey: ['user-permissions', userId] });
    } catch (e) {
      onError(e);
    } finally {
      setBusy(null);
    }
  };

  return (
    <Card title={t('user.permissions')}>
      <p className="muted small">{t('user.permissionsHelp')}</p>
      <div className="perm-list">
        {modules.map((m) => (
          <div key={m} className="perm-module">
            <h3>{t(`permModule.${m}`, m)}</h3>
            {catalogs.data.permissions
              .filter((p) => p.module === m)
              .map((p) => {
                const ex = active.get(p.code);
                const source = ex ? (ex.isGranted ? 'granted' : 'denied') : roleSet.has(p.code) ? 'role' : 'none';
                return (
                  <div key={p.code} className={`perm-row ${effective.has(p.code) ? 'on' : 'off'}`}>
                    <span className="perm-mark" aria-hidden>
                      {effective.has(p.code) ? '✓' : '–'}
                    </span>
                    <code>{p.code}</code>
                    {source !== 'none' ? <span className={`perm-source src-${source}`}>{t(`user.source.${source}`)}</span> : <span />}
                    {editable ? (
                      <span className="perm-actions">
                        {ex ? (
                          <Button variant="ghost" busy={busy === p.code} onClick={() => act(p.code, 'reset')}>
                            {t('user.useRole')}
                          </Button>
                        ) : effective.has(p.code) ? (
                          <Button variant="ghost" busy={busy === p.code} onClick={() => act(p.code, 'deny')}>
                            {t('user.deny')}
                          </Button>
                        ) : (
                          <Button variant="ghost" busy={busy === p.code} onClick={() => act(p.code, 'grant')}>
                            {t('user.grant')}
                          </Button>
                        )}
                      </span>
                    ) : null}
                  </div>
                );
              })}
          </div>
        ))}
      </div>
    </Card>
  );
}
