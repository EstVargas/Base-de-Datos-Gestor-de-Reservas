import { useState } from 'react';
import { useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { z } from 'zod';
import { useTranslation } from 'react-i18next';
import { useAuth } from '../auth/AuthContext';
import { Button, ErrorBanner, Field } from '../components/ui';
import { LanguageSwitch } from '../components/Layout';

export function LoginPage() {
  const { t } = useTranslation();
  const { login } = useAuth();
  const [error, setError] = useState<unknown>(null);
  const schema = z.object({
    email: z.string().trim().email(t('validation.email')),
    password: z.string().min(1, t('validation.required')),
  });
  const { register, handleSubmit, formState } = useForm<z.infer<typeof schema>>({ resolver: zodResolver(schema) });

  const onSubmit = handleSubmit(async (values) => {
    setError(null);
    try {
      await login(values.email, values.password);
    } catch (e) {
      setError(e);
    }
  });

  return (
    <div className="login-screen">
      <div className="login-lang">
        <LanguageSwitch />
      </div>
      <form className="login-card" onSubmit={onSubmit} noValidate>
        <div className="login-brand">
          <img src="/favicon.svg" alt="" width="40" height="40" />
          <h1>{t('app.name')}</h1>
          <p className="muted">{t('login.subtitle')}</p>
        </div>
        <ErrorBanner error={error} />
        <Field label={t('login.email')} error={formState.errors.email?.message}>
          <input type="email" autoComplete="username" autoFocus {...register('email')} />
        </Field>
        <Field label={t('login.password')} error={formState.errors.password?.message}>
          <input type="password" autoComplete="current-password" {...register('password')} />
        </Field>
        <Button type="submit" variant="primary" busy={formState.isSubmitting} className="btn-block">
          {t('login.submit')}
        </Button>
      </form>
    </div>
  );
}
