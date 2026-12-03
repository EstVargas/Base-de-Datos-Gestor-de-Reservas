import { useState } from 'react';
import { useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { z } from 'zod';
import { useTranslation } from 'react-i18next';
import { api } from '../api/client';
import { useAuth } from '../auth/AuthContext';
import { Button, Card, ErrorBanner, Field, Notice, PageHeader } from '../components/ui';
import { LANGUAGES } from '../i18n';
import { applyServerErrors } from '../lib/forms';
import { passwordSchema } from '../lib/validation';

export function AccountPage() {
  const { t, i18n } = useTranslation();
  const { user, login } = useAuth();
  const [error, setError] = useState<unknown>(null);
  const [done, setDone] = useState(false);

  const schema = z
    .object({
      currentPassword: z.string().min(1, t('validation.required')),
      newPassword: passwordSchema(t),
      confirm: z.string(),
    })
    .refine((v) => v.newPassword === v.confirm, { path: ['confirm'], message: t('validation.passwordsDontMatch') });
  type Values = z.infer<typeof schema>;
  const { register, handleSubmit, formState, reset, setError: setFieldError } = useForm<Values>({ resolver: zodResolver(schema) });

  const onSubmit = handleSubmit(async (v) => {
    setError(null);
    setDone(false);
    try {
      await api.post('/api/me/password', { currentPassword: v.currentPassword, newPassword: v.newPassword });
      // Cambiar la contraseña invalida las sesiones abiertas; se vuelve a entrar con la nueva.
      await login(user!.email, v.newPassword);
      reset();
      setDone(true);
    } catch (e) {
      if (!applyServerErrors(e, setFieldError, ['currentPassword', 'newPassword'])) setError(e);
    }
  });

  return (
    <>
      <PageHeader title={t('account.title')} subtitle={user?.email} />
      <div className="grid-2">
        <Card title={t('account.changePassword')}>
          <form onSubmit={onSubmit} noValidate className="form">
            {done ? <Notice>{t('account.passwordChanged')}</Notice> : null}
            <ErrorBanner error={error} />
            <Field label={t('account.currentPassword')} error={formState.errors.currentPassword?.message}>
              <input type="password" autoComplete="current-password" {...register('currentPassword')} />
            </Field>
            <Field label={t('account.newPassword')} error={formState.errors.newPassword?.message} hint={t('validation.passwordRule')}>
              <input type="password" autoComplete="new-password" {...register('newPassword')} />
            </Field>
            <Field label={t('account.confirmPassword')} error={formState.errors.confirm?.message}>
              <input type="password" autoComplete="new-password" {...register('confirm')} />
            </Field>
            <div className="form-actions">
              <Button type="submit" variant="primary" busy={formState.isSubmitting}>
                {t('account.changePassword')}
              </Button>
            </div>
          </form>
        </Card>
        <Card title={t('common.language')}>
          <div className="choice-list">
            {LANGUAGES.map((l) => (
              <label key={l.code} className="choice">
                <input type="radio" name="lang" checked={i18n.language === l.code} onChange={() => i18n.changeLanguage(l.code)} />
                {l.label}
              </label>
            ))}
          </div>
        </Card>
      </div>
    </>
  );
}
