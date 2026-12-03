import type { FieldValues, Path, UseFormSetError } from 'react-hook-form';
import { ApiError } from '../api/client';

/** Pasa los errores de validación del servidor (por campo) al formulario. Devuelve true si se asignó alguno. */
export function applyServerErrors<T extends FieldValues>(error: unknown, setError: UseFormSetError<T>, fields: string[]): boolean {
  if (!(error instanceof ApiError) || error.code !== 'validation') return false;
  let applied = false;
  for (const [key, messages] of Object.entries(error.fieldErrors)) {
    const name = fields.find((f) => f.toLowerCase() === key.toLowerCase());
    if (name) {
      setError(name as Path<T>, { type: 'server', message: messages.join(' ') });
      applied = true;
    }
  }
  return applied;
}
