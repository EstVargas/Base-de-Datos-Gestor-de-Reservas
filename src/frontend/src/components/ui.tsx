import { cloneElement, isValidElement, useEffect, useId, useRef, useState, type ButtonHTMLAttributes, type ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../api/client';

export function Button({
  variant = 'secondary',
  busy,
  children,
  ...rest
}: ButtonHTMLAttributes<HTMLButtonElement> & { variant?: 'primary' | 'secondary' | 'danger' | 'ghost'; busy?: boolean }) {
  return (
    <button type="button" {...rest} className={`btn btn-${variant} ${rest.className ?? ''}`} disabled={rest.disabled || busy}>
      {busy ? <span className="spinner" aria-hidden /> : null}
      {children}
    </button>
  );
}

export function PageHeader({ title, subtitle, actions }: { title: string; subtitle?: ReactNode; actions?: ReactNode }) {
  return (
    <div className="page-header">
      <div>
        <h1>{title}</h1>
        {subtitle ? <p className="muted">{subtitle}</p> : null}
      </div>
      {actions ? <div className="page-actions">{actions}</div> : null}
    </div>
  );
}

export function Card({ title, actions, children }: { title?: ReactNode; actions?: ReactNode; children: ReactNode }) {
  return (
    <section className="card">
      {title || actions ? (
        <div className="card-header">
          {title ? <h2>{title}</h2> : <span />}
          {actions}
        </div>
      ) : null}
      {children}
    </section>
  );
}

export function Field({
  label,
  error,
  hint,
  children,
  wide,
}: {
  label: string;
  error?: string;
  hint?: string;
  children: ReactNode;
  wide?: boolean;
}) {
  // La etiqueta se asocia al control con id/htmlFor y la ayuda con aria-describedby (mejor para lectores de pantalla).
  const id = useId();
  const noteId = `${id}-note`;
  const control = isValidElement<{ id?: string; 'aria-describedby'?: string; 'aria-invalid'?: boolean }>(children)
    ? cloneElement(children, {
        id: children.props.id ?? id,
        'aria-describedby': error || hint ? noteId : undefined,
        'aria-invalid': error ? true : undefined,
      })
    : children;
  return (
    <div className={`field ${wide ? 'field-wide' : ''} ${error ? 'has-error' : ''}`}>
      <label className="field-label" htmlFor={id}>
        {label}
      </label>
      {control}
      {error ? (
        <span className="field-error" id={noteId} role="alert">
          {error}
        </span>
      ) : hint ? (
        <span className="field-hint" id={noteId}>
          {hint}
        </span>
      ) : null}
    </div>
  );
}

export function Loading() {
  const { t } = useTranslation();
  return (
    <div className="loading" role="status">
      <span className="spinner" aria-hidden /> {t('common.loading')}
    </div>
  );
}

export function Empty({ children }: { children: ReactNode }) {
  return <div className="empty">{children}</div>;
}

/** Traduce un error de la API. Usa el código estable de ProblemDetails; si no hay traducción, muestra el detalle del servidor. */
export function useErrorText() {
  const { t, i18n } = useTranslation();
  return (error: unknown): string | null => {
    if (!error) return null;
    if (error instanceof ApiError) {
      const key = `errors.${error.code}`;
      if (i18n.exists(key)) return t(key);
      if (error.status >= 500) return t('errors.unexpected');
      return error.message || t('errors.unexpected');
    }
    return t('errors.unexpected');
  };
}

export function ErrorBanner({ error }: { error: unknown }) {
  const text = useErrorText()(error);
  if (!text) return null;
  const fields = error instanceof ApiError ? Object.entries(error.fieldErrors) : [];
  return (
    <div className="alert alert-error" role="alert">
      <strong>{text}</strong>
      {fields.length > 0 ? (
        <ul>
          {fields.map(([field, messages]) => (
            <li key={field}>
              <code>{field}</code>: {messages.join(' ')}
            </li>
          ))}
        </ul>
      ) : null}
    </div>
  );
}

export function Notice({ children }: { children: ReactNode }) {
  return <div className="alert alert-success" role="status">{children}</div>;
}

const STATUS_TONE: Record<string, string> = {
  ACTIVE: 'green',
  CONFIRMED: 'green',
  COMPLETED: 'blue',
  REQUESTED: 'amber',
  PENDING: 'amber',
  INACTIVE: 'gray',
  FINISHED: 'gray',
  SUSPENDED: 'amber',
  BLOCKED: 'red',
  REJECTED: 'red',
  CANCELLED: 'gray',
  NO_SHOW: 'red',
};

export function StatusBadge({ status }: { status: string }) {
  const { t } = useTranslation();
  return <span className={`badge badge-${STATUS_TONE[status] ?? 'gray'}`}>{t(`status.${status}`, status)}</span>;
}

export function Modal({
  title,
  open,
  onClose,
  children,
  footer,
}: {
  title: string;
  open: boolean;
  onClose: () => void;
  children: ReactNode;
  footer?: ReactNode;
}) {
  const ref = useRef<HTMLDialogElement>(null);
  useEffect(() => {
    const d = ref.current;
    if (!d) return;
    if (open && !d.open) d.showModal();
    if (!open && d.open) d.close();
  }, [open]);
  const { t } = useTranslation();
  return (
    <dialog ref={ref} className="modal" onClose={onClose} onCancel={onClose}>
      {open ? (
        <div className="modal-body">
          <div className="modal-header">
            <h2>{title}</h2>
            <button type="button" className="icon-btn" aria-label={t('common.close')} onClick={onClose}>
              ×
            </button>
          </div>
          <div className="modal-content">{children}</div>
          {footer ? <div className="modal-footer">{footer}</div> : null}
        </div>
      ) : null}
    </dialog>
  );
}

export function Pager({ page, pageSize, total, onPage }: { page: number; pageSize: number; total: number; onPage: (p: number) => void }) {
  const { t } = useTranslation();
  const pages = Math.max(1, Math.ceil(total / pageSize));
  if (pages <= 1) return null;
  return (
    <div className="pager">
      <Button variant="ghost" disabled={page <= 1} onClick={() => onPage(page - 1)}>
        ‹ {t('common.previous')}
      </Button>
      <span className="muted">{t('common.pageOf', { page, pages })}</span>
      <Button variant="ghost" disabled={page >= pages} onClick={() => onPage(page + 1)}>
        {t('common.next')} ›
      </Button>
    </div>
  );
}

/** Tabla que en pantallas angostas se muestra como tarjetas (cada celda lleva su etiqueta). */
export function DataTable<T>({
  rows,
  columns,
  rowKey,
  onRowClick,
  empty,
}: {
  rows: T[];
  columns: { header: string; cell: (row: T) => ReactNode; className?: string }[];
  rowKey: (row: T) => string;
  onRowClick?: (row: T) => void;
  empty: ReactNode;
}) {
  if (rows.length === 0) return <Empty>{empty}</Empty>;
  return (
    <div className="table-wrap">
      <table className="table">
        <thead>
          <tr>
            {columns.map((c) => (
              <th key={c.header} className={c.className}>
                {c.header}
              </th>
            ))}
          </tr>
        </thead>
        <tbody>
          {rows.map((row) => (
            <tr
              key={rowKey(row)}
              className={onRowClick ? 'clickable' : undefined}
              onClick={onRowClick ? () => onRowClick(row) : undefined}
              tabIndex={onRowClick ? 0 : undefined}
              onKeyDown={onRowClick ? (e) => e.key === 'Enter' && onRowClick(row) : undefined}
            >
              {columns.map((c) => (
                <td key={c.header} data-label={c.header} className={c.className}>
                  {c.cell(row)}
                </td>
              ))}
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

/** Cambia el estado de un registro: elige el nuevo estado y confirma. */
export function StatusChanger({
  current,
  options,
  onChange,
  disabled,
}: {
  current: string;
  options: string[];
  onChange: (status: string) => Promise<unknown>;
  disabled?: boolean;
}) {
  const { t } = useTranslation();
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);
  const others = options.filter((o) => o !== current);
  if (disabled || others.length === 0) return <StatusBadge status={current} />;
  return (
    <div className="status-changer">
      <StatusBadge status={current} />
      <select
        aria-label={t('common.changeStatus')}
        value=""
        disabled={busy}
        onChange={async (e) => {
          const next = e.target.value;
          if (!next) return;
          setBusy(true);
          setError(null);
          try {
            await onChange(next);
          } catch (err) {
            setError(err);
          } finally {
            setBusy(false);
          }
        }}
      >
        <option value="">{t('common.changeStatus')}…</option>
        {others.map((o) => (
          <option key={o} value={o}>
            {t(`status.${o}`, o)}
          </option>
        ))}
      </select>
      <ErrorBanner error={error} />
    </div>
  );
}
