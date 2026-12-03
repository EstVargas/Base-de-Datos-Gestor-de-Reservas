import { z } from 'zod';
import type { TFunction } from 'i18next';

// Las mismas reglas que valida el servidor; aquí solo sirven para avisar antes de enviar.
export const passwordSchema = (t: TFunction) =>
  z
    .string()
    .min(8, t('validation.passwordRule'))
    .regex(/[A-Za-z]/, t('validation.passwordRule'))
    .regex(/\d/, t('validation.passwordRule'));

export const required = (t: TFunction) => z.string().trim().min(1, t('validation.required'));
export const optional = () => z.string().trim().optional().or(z.literal(''));
export const code = (t: TFunction) => z.string().trim().min(1, t('validation.required')).max(100);
export const country = (t: TFunction) => z.string().trim().regex(/^[A-Za-z]{2}$/, t('validation.country'));
export const currency = (t: TFunction) => z.string().trim().regex(/^[A-Za-z]{3}$/, t('validation.currency'));
export const email = (t: TFunction) => z.string().trim().email(t('validation.email'));
export const optionalEmail = (t: TFunction) => z.string().trim().email(t('validation.email')).optional().or(z.literal(''));
