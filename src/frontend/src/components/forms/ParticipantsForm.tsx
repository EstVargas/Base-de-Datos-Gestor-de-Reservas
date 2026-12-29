import { useFieldArray, useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { z } from 'zod';
import { useTranslation } from 'react-i18next';
import type { Participant } from '../../api/types';
import { Button, Field } from '../ui';
import { optional, optionalEmail, required } from '../../lib/validation';
import { applyServerErrors } from '../../lib/forms';

export const MAX_PARTICIPANTS = 100;

/** Lista de participantes. El primero se muestra como contacto principal. */
export function ParticipantsForm({
  initial,
  maxSeats,
  submitLabel,
  summary,
  onSubmit,
  onCancel,
}: {
  initial?: Participant[];
  maxSeats?: number;
  submitLabel: string;
  summary?: (count: number) => React.ReactNode;
  onSubmit: (participants: Participant[]) => Promise<void>;
  onCancel?: () => void;
}) {
  const { t } = useTranslation();
  const limit = Math.min(MAX_PARTICIPANTS, maxSeats ?? MAX_PARTICIPANTS);
  const person = z.object({
    firstName: required(t),
    lastName: required(t),
    email: optionalEmail(t),
    phone: optional(),
    notes: optional(),
  });
  const schema = z.object({
    participants: z
      .array(person)
      .min(1, t('booking.atLeastOne'))
      .max(limit, t('booking.tooMany', { count: limit })),
  });
  type Values = z.infer<typeof schema>;
  const blank = { firstName: '', lastName: '', email: '', phone: '', notes: '' };
  const { register, control, handleSubmit, formState, setError } = useForm<Values>({
    resolver: zodResolver(schema),
    defaultValues: {
      participants: initial?.length
        ? initial.map((p) => ({ firstName: p.firstName, lastName: p.lastName, email: p.email ?? '', phone: p.phone ?? '', notes: p.notes ?? '' }))
        : [blank],
    },
  });
  const { fields, append, remove } = useFieldArray({ control, name: 'participants' });
  const e = formState.errors.participants;
  const listError = e?.message ?? e?.root?.message;

  const submit = handleSubmit(async (v) => {
    try {
      await onSubmit(
        v.participants.map((p) => ({
          firstName: p.firstName,
          lastName: p.lastName,
          email: p.email || null,
          phone: p.phone || null,
          notes: p.notes || null,
        })),
      );
    } catch (err) {
      if (!applyServerErrors(err, setError, ['participants'])) throw err;
    }
  });

  return (
    <form onSubmit={submit} noValidate className="form">
      {fields.map((f, i) => (
        <fieldset key={f.id} className="participant">
          <legend>
            {i === 0 ? t('booking.mainContact') : t('booking.participantN', { n: i + 1 })}
            {fields.length > 1 ? (
              <button type="button" className="link-btn" onClick={() => remove(i)}>
                {t('common.remove')}
              </button>
            ) : null}
          </legend>
          <div className="form-grid">
            <Field label={t('user.firstName')} error={e?.[i]?.firstName?.message}>
              <input autoComplete="off" {...register(`participants.${i}.firstName`)} />
            </Field>
            <Field label={t('user.lastName')} error={e?.[i]?.lastName?.message}>
              <input autoComplete="off" {...register(`participants.${i}.lastName`)} />
            </Field>
            <Field label={t('common.email')} error={e?.[i]?.email?.message} hint={i === 0 ? t('booking.emailHint') : undefined}>
              <input type="email" autoComplete="off" {...register(`participants.${i}.email`)} />
            </Field>
            <Field label={t('common.phone')} error={e?.[i]?.phone?.message}>
              <input type="tel" autoComplete="off" {...register(`participants.${i}.phone`)} />
            </Field>
            <Field label={t('booking.participantNotes')} error={e?.[i]?.notes?.message} wide>
              <input {...register(`participants.${i}.notes`)} placeholder={t('booking.notesPlaceholder')} />
            </Field>
          </div>
        </fieldset>
      ))}
      {listError ? <div className="alert alert-error">{listError}</div> : null}
      <div className="participants-footer">
        <Button onClick={() => append(blank)} disabled={fields.length >= limit}>
          + {t('booking.addParticipant')}
        </Button>
        {summary ? <div className="booking-summary">{summary(fields.length)}</div> : null}
      </div>
      <div className="form-actions">
        {onCancel ? <Button onClick={onCancel}>{t('common.cancel')}</Button> : null}
        <Button type="submit" variant="primary" busy={formState.isSubmitting}>
          {submitLabel}
        </Button>
      </div>
    </form>
  );
}
