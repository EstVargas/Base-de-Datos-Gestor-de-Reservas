import { useState } from 'react';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api } from '../../api/client';
import type { InclusionItem, TourInclusion, TourInclusionInput } from '../../api/types';
import { Button, Empty, ErrorBanner, Loading } from '../ui';

/** La lista de lo que pueden incluir los tours de una operadora (Guía, Entradas, Binoculares...). */
export function useInclusionItems(companyId: string | null | undefined) {
  return useQuery({
    queryKey: ['inclusions', companyId],
    queryFn: () => api.get<InclusionItem[]>(`/api/companies/${companyId}/inclusions`),
    enabled: !!companyId,
  });
}

/** Campo para agregar algo nuevo a la lista de la empresa. */
function AddItem({ companyId, onAdded }: { companyId: string; onAdded?: (item: InclusionItem) => void }) {
  const { t } = useTranslation();
  const qc = useQueryClient();
  const [name, setName] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);
  const add = async () => {
    if (!name.trim()) return;
    setBusy(true);
    setError(null);
    try {
      const item = await api.post<InclusionItem>(`/api/companies/${companyId}/inclusions`, { name: name.trim() });
      setName('');
      await qc.invalidateQueries({ queryKey: ['inclusions', companyId] });
      onAdded?.(item);
    } catch (e) {
      setError(e);
    } finally {
      setBusy(false);
    }
  };
  return (
    <>
      <ErrorBanner error={error} />
      <div className="inline-add">
        <input
          value={name}
          maxLength={100}
          placeholder={t('inclusion.newPlaceholder')}
          aria-label={t('inclusion.new')}
          onChange={(e) => setName(e.target.value)}
          onKeyDown={(e) => {
            if (e.key === 'Enter') {
              e.preventDefault();
              add();
            }
          }}
        />
        <Button onClick={add} busy={busy} disabled={!name.trim()}>
          + {t('inclusion.add')}
        </Button>
      </div>
    </>
  );
}

/** Página de la empresa: el administrador agrega, renombra y quita. Los demás solo ven la lista. */
export function InclusionListEditor({ companyId, canEdit }: { companyId: string; canEdit: boolean }) {
  const { t } = useTranslation();
  const qc = useQueryClient();
  const items = useInclusionItems(companyId);
  const [editing, setEditing] = useState<{ id: string; name: string } | null>(null);
  const [error, setError] = useState<unknown>(null);
  const refresh = () => {
    qc.invalidateQueries({ queryKey: ['inclusions', companyId] });
    qc.invalidateQueries({ queryKey: ['tour'] });
  };

  const rename = async () => {
    if (!editing?.name.trim()) return;
    setError(null);
    try {
      await api.put(`/api/inclusions/${editing.id}`, { name: editing.name.trim() });
      setEditing(null);
      refresh();
    } catch (e) {
      setError(e);
    }
  };
  const remove = async (item: InclusionItem) => {
    const text = item.toursUsing > 0 ? t('inclusion.confirmDeleteUsed', { name: item.name, count: item.toursUsing }) : t('inclusion.confirmDelete', { name: item.name });
    if (!window.confirm(text)) return;
    setError(null);
    try {
      await api.del(`/api/inclusions/${item.inclusionItemId}`);
      refresh();
    } catch (e) {
      setError(e);
    }
  };

  if (items.isPending) return <Loading />;
  return (
    <div className="form">
      <p className="muted small">{t('inclusion.help')}</p>
      <ErrorBanner error={items.error ?? error} />
      {(items.data ?? []).length === 0 ? <Empty>{t('inclusion.empty')}</Empty> : null}
      <ul className="inclusion-items">
        {(items.data ?? []).map((item) => (
          <li key={item.inclusionItemId}>
            {editing?.id === item.inclusionItemId ? (
              <div className="inline-add">
                <input
                  value={editing.name}
                  maxLength={100}
                  autoFocus
                  aria-label={t('common.name')}
                  onChange={(e) => setEditing({ id: item.inclusionItemId, name: e.target.value })}
                  onKeyDown={(e) => e.key === 'Enter' && rename()}
                />
                <Button variant="primary" onClick={rename}>
                  {t('common.save')}
                </Button>
                <Button variant="ghost" onClick={() => setEditing(null)}>
                  {t('common.cancel')}
                </Button>
              </div>
            ) : (
              <>
                <span>
                  {item.name} <span className="muted small">{t('inclusion.toursUsing', { count: item.toursUsing })}</span>
                </span>
                {canEdit ? (
                  <span className="row-actions">
                    <Button variant="ghost" onClick={() => setEditing({ id: item.inclusionItemId, name: item.name })}>
                      {t('inclusion.rename')}
                    </Button>
                    <Button variant="ghost" onClick={() => remove(item)}>
                      {t('common.remove')}
                    </Button>
                  </span>
                ) : null}
              </>
            )}
          </li>
        ))}
      </ul>
      {canEdit ? <AddItem companyId={companyId} /> : null}
    </div>
  );
}

/** Formulario del tour: se marca lo que incluye, de la lista de la empresa, con un detalle opcional. */
export function TourInclusionsPicker({
  companyId,
  value,
  onChange,
}: {
  companyId: string | null | undefined;
  value: TourInclusionInput[];
  onChange: (value: TourInclusionInput[]) => void;
}) {
  const { t } = useTranslation();
  const items = useInclusionItems(companyId);
  const find = (id: string) => value.find((v) => v.inclusionItemId === id);
  const toggle = (id: string, on: boolean) =>
    onChange(on ? [...value, { inclusionItemId: id, details: null }] : value.filter((v) => v.inclusionItemId !== id));
  const setDetails = (id: string, details: string) => onChange(value.map((v) => (v.inclusionItemId === id ? { ...v, details: details || null } : v)));

  if (!companyId) return <p className="field-hint">{t('inclusion.pickOperatorFirst')}</p>;
  if (items.isPending) return <Loading />;
  return (
    <div className="feature-editor">
      <ErrorBanner error={items.error} />
      {(items.data ?? []).length === 0 ? <p className="field-hint">{t('inclusion.emptyForTour')}</p> : null}
      {(items.data ?? []).map((item) => {
        const current = find(item.inclusionItemId);
        return (
          <div key={item.inclusionItemId} className="feature-row">
            <label className="day-pick">
              <input type="checkbox" checked={!!current} onChange={(e) => toggle(item.inclusionItemId, e.target.checked)} />
              <span>{item.name}</span>
            </label>
            {current ? (
              <input
                aria-label={t('inclusion.detailsFor', { name: item.name })}
                placeholder={t('inclusion.detailsPlaceholder')}
                maxLength={200}
                value={current.details ?? ''}
                onChange={(e) => setDetails(item.inclusionItemId, e.target.value)}
              />
            ) : null}
          </div>
        );
      })}
      <AddItem companyId={companyId} onAdded={(item) => onChange([...value, { inclusionItemId: item.inclusionItemId, details: null }])} />
    </div>
  );
}

/** "Incluye: Guía, Entradas, Binoculares (8 unidades)", para el detalle del tour y al reservar. */
export function TourInclusionList({ inclusions }: { inclusions: TourInclusion[] }) {
  const { t } = useTranslation();
  if (inclusions.length === 0) return <span className="muted">{t('inclusion.none')}</span>;
  return (
    <ul className="feature-list">
      {inclusions.map((i) => (
        <li key={i.inclusionItemId}>
          <span className="badge badge-green">{i.name}</span>
          {i.details ? <span className="small"> {i.details}</span> : null}
        </li>
      ))}
    </ul>
  );
}
