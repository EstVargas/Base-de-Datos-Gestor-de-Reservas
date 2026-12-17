import { useState } from 'react';
import { useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { z } from 'zod';
import { useTranslation } from 'react-i18next';
import type { Branch, BranchInput, Company, CompanyInput } from '../../api/types';
import { Button, ErrorBanner, Field } from '../ui';
import { CurrencyInput, TimeZoneInput } from '../inputs';
import { applyServerErrors } from '../../lib/forms';
import { nullIfEmpty } from '../../lib/format';
import { code, country, currency, optional, optionalEmail, required } from '../../lib/validation';

export function CompanyForm({
  initial,
  onSubmit,
  onCancel,
}: {
  initial?: Company;
  onSubmit: (values: CompanyInput) => Promise<unknown>;
  onCancel: () => void;
}) {
  const { t } = useTranslation();
  const [error, setError] = useState<unknown>(null);
  const schema = z.object({
    code: code(t),
    legalName: required(t),
    commercialName: required(t),
    type: z.enum(['OPERATOR', 'RESERVANT']),
    taxIdentification: optional(),
    email: optionalEmail(t),
    phone: optional(),
    address: required(t),
    countryCode: country(t),
    currencyCode: currency(t),
    timeZoneId: required(t),
  });
  type Values = z.infer<typeof schema>;
  const { register, handleSubmit, formState, setError: setFieldError } = useForm<Values>({
    resolver: zodResolver(schema),
    defaultValues: {
      code: initial?.code ?? '',
      legalName: initial?.legalName ?? '',
      commercialName: initial?.commercialName ?? '',
      type: initial?.type ?? 'OPERATOR',
      taxIdentification: initial?.taxIdentification ?? '',
      email: initial?.email ?? '',
      phone: initial?.phone ?? '',
      address: initial?.address ?? '',
      countryCode: initial?.countryCode ?? 'CR',
      currencyCode: initial?.currencyCode ?? 'USD',
      timeZoneId: initial?.timeZoneId ?? 'America/Costa_Rica',
    },
  });
  const e = formState.errors;

  const submit = handleSubmit(async (v) => {
    setError(null);
    try {
      await onSubmit(nullIfEmpty({ ...v, countryCode: v.countryCode.toUpperCase(), currencyCode: v.currencyCode.toUpperCase() }) as CompanyInput);
    } catch (err) {
      if (!applyServerErrors(err, setFieldError, Object.keys(schema.shape))) setError(err);
    }
  });

  return (
    <form onSubmit={submit} noValidate className="form">
      <ErrorBanner error={error} />
      <div className="form-grid">
        <Field label={t('company.commercialName')} error={e.commercialName?.message}>
          <input {...register('commercialName')} autoFocus />
        </Field>
        <Field label={t('company.legalName')} error={e.legalName?.message}>
          <input {...register('legalName')} />
        </Field>
        <Field label={t('common.code')} error={e.code?.message} hint={t('company.codeHint')}>
          <input {...register('code')} />
        </Field>
        <Field label={t('company.type')} error={e.type?.message}>
          {initial ? (
            // El tipo no cambia después de crear la empresa.
            <input value={t(`companyType.${initial.type}`)} readOnly className="readonly" />
          ) : (
            <select {...register('type')}>
              <option value="OPERATOR">{t('companyType.OPERATOR')}</option>
              <option value="RESERVANT">{t('companyType.RESERVANT')}</option>
            </select>
          )}
        </Field>
        <Field label={t('company.taxId')} error={e.taxIdentification?.message}>
          <input {...register('taxIdentification')} />
        </Field>
        <Field label={t('common.email')} error={e.email?.message}>
          <input type="email" {...register('email')} />
        </Field>
        <Field label={t('common.phone')} error={e.phone?.message}>
          <input type="tel" {...register('phone')} />
        </Field>
        <Field label={t('common.country')} error={e.countryCode?.message} hint={t('company.countryHint')}>
          <input maxLength={2} {...register('countryCode')} />
        </Field>
        <Field label={t('common.currency')} error={e.currencyCode?.message}>
          <CurrencyInput {...register('currencyCode')} />
        </Field>
        <Field label={t('common.timeZone')} error={e.timeZoneId?.message}>
          <TimeZoneInput {...register('timeZoneId')} />
        </Field>
        <Field label={t('common.address')} error={e.address?.message} wide>
          <input {...register('address')} />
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

export function BranchForm({
  initial,
  defaults,
  onSubmit,
  onCancel,
}: {
  initial?: Branch;
  defaults: { countryCode: string; timeZoneId: string };
  onSubmit: (values: BranchInput) => Promise<unknown>;
  onCancel: () => void;
}) {
  const { t } = useTranslation();
  const [error, setError] = useState<unknown>(null);
  const schema = z.object({
    code: code(t),
    name: required(t),
    email: optionalEmail(t),
    phone: optional(),
    address: required(t),
    countryCode: country(t),
    timeZoneId: required(t),
  });
  type Values = z.infer<typeof schema>;
  const { register, handleSubmit, formState, setError: setFieldError } = useForm<Values>({
    resolver: zodResolver(schema),
    defaultValues: {
      code: initial?.code ?? '',
      name: initial?.name ?? '',
      email: initial?.email ?? '',
      phone: initial?.phone ?? '',
      address: initial?.address ?? '',
      countryCode: initial?.countryCode ?? defaults.countryCode,
      timeZoneId: initial?.timeZoneId ?? defaults.timeZoneId,
    },
  });
  const e = formState.errors;

  const submit = handleSubmit(async (v) => {
    setError(null);
    try {
      await onSubmit(nullIfEmpty({ ...v, countryCode: v.countryCode.toUpperCase() }) as BranchInput);
    } catch (err) {
      if (!applyServerErrors(err, setFieldError, Object.keys(schema.shape))) setError(err);
    }
  });

  return (
    <form onSubmit={submit} noValidate className="form">
      <ErrorBanner error={error} />
      <div className="form-grid">
        <Field label={t('common.name')} error={e.name?.message}>
          <input {...register('name')} autoFocus />
        </Field>
        <Field label={t('common.code')} error={e.code?.message}>
          <input {...register('code')} />
        </Field>
        <Field label={t('common.email')} error={e.email?.message}>
          <input type="email" {...register('email')} />
        </Field>
        <Field label={t('common.phone')} error={e.phone?.message}>
          <input type="tel" {...register('phone')} />
        </Field>
        <Field label={t('common.country')} error={e.countryCode?.message}>
          <input maxLength={2} {...register('countryCode')} />
        </Field>
        <Field label={t('common.timeZone')} error={e.timeZoneId?.message}>
          <TimeZoneInput {...register('timeZoneId')} />
        </Field>
        <Field label={t('common.address')} error={e.address?.message} wide>
          <input {...register('address')} />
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
