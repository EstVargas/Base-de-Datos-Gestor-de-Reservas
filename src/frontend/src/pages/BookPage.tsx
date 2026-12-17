import { useEffect, useMemo, useState } from 'react';
import { Link, useNavigate, useParams } from 'react-router';
import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api } from '../api/client';
import type { Availability, Branch, Paged, Participant, PickupInput, Reservation, Tour, TourSummary } from '../api/types';
import { PickupFields } from '../components/forms/PickupFields';
import { TourInclusionList } from '../components/forms/Inclusions';
import { useAuth } from '../auth/AuthContext';
import { Button, Card, Empty, ErrorBanner, Field, Loading, PageHeader } from '../components/ui';
import { ParticipantsForm } from '../components/forms/ParticipantsForm';
import { addDays, today, useFormat } from '../lib/format';
import { formatDuration } from './ToursPage';
import { useCompanies } from './UsersPage';

/**
 * Cada reserva sale de una sucursal reservante (spec 2.6). El agente ya tiene la suya; el administrador
 * de la empresa elige una sucursal, y el Super Admin elige también la empresa.
 */
function BranchPicker({ value, onChange }: { value: string; onChange: (branchId: string) => void }) {
  const { t } = useTranslation();
  const { user, isSuperAdmin } = useAuth();
  const [companyId, setCompanyId] = useState(user?.companyId ?? '');
  const companies = useCompanies(isSuperAdmin);
  const reservants = (companies.data ?? []).filter((c) => c.type === 'RESERVANT' && c.status === 'ACTIVE');
  const branches = useQuery({
    queryKey: ['branches', companyId],
    queryFn: () => api.get<Branch[]>(`/api/companies/${companyId}/branches`),
    enabled: !!companyId,
    select: (d) => d.filter((b) => b.status === 'ACTIVE'),
  });
  const list = branches.data ?? [];
  const only = list.length === 1 ? list[0].branchId : '';

  // Con una sola sucursal activa se elige sola.
  useEffect(() => {
    if (only && value !== only) onChange(only);
  }, [only, value, onChange]);

  return (
    <div className="form-grid">
      {isSuperAdmin ? (
        <Field label={t('booking.company')}>
          <select
            value={companyId}
            onChange={(e) => {
              setCompanyId(e.target.value);
              onChange('');
            }}
          >
            <option value="">{t('common.choose')}</option>
            {reservants.map((c) => (
              <option key={c.companyId} value={c.companyId}>
                {c.commercialName}
              </option>
            ))}
          </select>
        </Field>
      ) : null}
      <Field label={t('booking.branch')} hint={companyId && branches.isSuccess && list.length === 0 ? t('booking.noBranches') : undefined}>
        <select value={value} onChange={(e) => onChange(e.target.value)} disabled={!companyId}>
          <option value="">{t('common.choose')}</option>
          {list.map((b) => (
            <option key={b.branchId} value={b.branchId}>
              {b.name}
            </option>
          ))}
        </select>
      </Field>
    </div>
  );
}

/** Paso 1: el agente busca un tour publicado. */
export function BookPage() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const [search, setSearch] = useState('');
  const tours = useQuery({
    queryKey: ['tours', 'bookable', search],
    queryFn: () => api.get<Paged<TourSummary>>('/api/tours', { search, pageSize: 100 }),
    placeholderData: keepPreviousData,
    select: (d) => d.items.filter((x) => x.status === 'ACTIVE'),
  });

  return (
    <>
      <PageHeader title={t('booking.title')} subtitle={t('booking.step1')} />
      <div className="filters">
        <input type="search" placeholder={t('booking.searchTours')} value={search} onChange={(e) => setSearch(e.target.value)} autoFocus />
      </div>
      <ErrorBanner error={tours.error} />
      {tours.isPending ? (
        <Loading />
      ) : (tours.data ?? []).length === 0 ? (
        <Empty>{t('booking.noTours')}</Empty>
      ) : (
        <div className="tour-grid">
          {tours.data!.map((x) => (
            <button key={x.tourId} type="button" className="tour-card" onClick={() => navigate(`/book/${x.tourId}`)}>
              <span className="tour-card-name">{x.name}</span>
              <span className="muted small">{x.operatorName}</span>
              <span className="tour-card-meta">{formatDuration(x.durationMinutes, t)}</span>
            </button>
          ))}
        </div>
      )}
    </>
  );
}

/** Pasos 2 y 3: elegir fecha y hora con cupo, y agregar los participantes. */
export function BookTourPage() {
  const { tourId = '' } = useParams();
  const { t } = useTranslation();
  const fmt = useFormat();
  const navigate = useNavigate();
  const qc = useQueryClient();
  const [from, setFrom] = useState(today());
  const [slot, setSlot] = useState<Availability | null>(null);
  const [error, setError] = useState<unknown>(null);
  const { user } = useAuth();
  const needsBranch = !user?.branchId;
  const [branchId, setBranchId] = useState('');
  const [branchMissing, setBranchMissing] = useState(false);
  const [pickup, setPickup] = useState<PickupInput>({ type: 'BRANCH', address: null, notes: null });
  const [pickupError, setPickupError] = useState<string | null>(null);
  const days = 14;

  const tour = useQuery({ queryKey: ['tour', tourId], queryFn: () => api.get<Tour>(`/api/tours/${tourId}`) });
  // La dirección de la sucursal es el pick up "de siempre".
  const pickupBranchId = needsBranch ? branchId : user?.branchId;
  const branch = useQuery({
    queryKey: ['branch', pickupBranchId],
    queryFn: () => api.get<Branch>(`/api/branches/${pickupBranchId}`),
    enabled: !!pickupBranchId && !!tour.data?.offersPickup,
  });
  const branchAddress = branch.isSuccess ? branch.data.address : undefined;
  useEffect(() => {
    if (branchAddress === null && pickup.type === 'BRANCH') setPickup((p) => ({ ...p, type: 'CUSTOM' }));
  }, [branchAddress, pickup.type]);
  const availability = useQuery({
    queryKey: ['availability', tourId, from],
    queryFn: () => api.get<Availability[]>(`/api/tours/${tourId}/availability`, { from, to: addDays(from, days - 1) }),
    placeholderData: keepPreviousData,
  });

  const byDate = useMemo(() => {
    const map = new Map<string, Availability[]>();
    for (const a of availability.data ?? []) map.set(a.date, [...(map.get(a.date) ?? []), a]);
    return [...map.entries()];
  }, [availability.data]);

  const book = async (participants: Participant[]) => {
    if (!slot) return;
    setError(null);
    if (needsBranch && !branchId) {
      setBranchMissing(true);
      return;
    }
    const offersPickup = !!tour.data?.offersPickup;
    if (offersPickup && pickup.type === 'CUSTOM' && !pickup.address?.trim()) {
      setPickupError(t('validation.required'));
      return;
    }
    setPickupError(null);
    try {
      const r = await api.post<Reservation>('/api/reservations', {
        tourScheduleId: slot.tourScheduleId,
        tourDate: slot.date,
        branchId: needsBranch ? branchId : null,
        participants,
        pickup: offersPickup ? pickup : { type: 'OWN_WAY', address: null, notes: null },
      });
      qc.invalidateQueries({ queryKey: ['availability', tourId] });
      qc.invalidateQueries({ queryKey: ['reservations'] });
      navigate(`/reservations/${r.reservationId}`, { state: { created: true } });
    } catch (e) {
      setError(e);
      qc.invalidateQueries({ queryKey: ['availability', tourId] });
    }
  };

  if (tour.isPending) return <Loading />;
  if (!tour.data) return <ErrorBanner error={tour.error} />;
  const x = tour.data;

  return (
    <>
      <PageHeader
        title={x.name}
        subtitle={`${x.operatorName} · ${formatDuration(x.durationMinutes, t)}`}
        actions={
          <Link to="/book" className="btn btn-ghost">
            ‹ {t('booking.otherTour')}
          </Link>
        }
      />
      {x.inclusions.length > 0 ? (
        <div className="tour-includes">
          <strong>{t('inclusion.title')}:</strong> <TourInclusionList inclusions={x.inclusions} />
        </div>
      ) : null}
      {x.description || x.restrictions || x.recommendations ? (
        <details className="tour-info">
          <summary>{t('booking.tourInfo')}</summary>
          {x.description ? <p className="pre">{x.description}</p> : null}
          {x.restrictions ? (
            <p className="pre">
              <strong>{t('tour.restrictions')}:</strong> {x.restrictions}
            </p>
          ) : null}
          {x.recommendations ? (
            <p className="pre">
              <strong>{t('tour.recommendations')}:</strong> {x.recommendations}
            </p>
          ) : null}
        </details>
      ) : null}

      {!slot ? (
        <Card title={t('booking.step2')}>
          <div className="date-nav">
            <Button variant="ghost" disabled={from <= today()} onClick={() => setFrom(addDays(from, -days) < today() ? today() : addDays(from, -days))}>
              ‹ {t('common.previous')}
            </Button>
            <input type="date" value={from} min={today()} onChange={(e) => e.target.value && setFrom(e.target.value)} aria-label={t('booking.fromDate')} />
            <Button variant="ghost" onClick={() => setFrom(addDays(from, days))}>
              {t('common.next')} ›
            </Button>
          </div>
          <ErrorBanner error={availability.error} />
          {availability.isPending ? (
            <Loading />
          ) : byDate.length === 0 ? (
            <Empty>{t('booking.noDates')}</Empty>
          ) : (
            <div className="availability">
              {byDate.map(([date, slots]) => (
                <div key={date} className="avail-day">
                  <div className="avail-date">{fmt.date(date)}</div>
                  <div className="avail-slots">
                    {slots.map((s) => (
                      <button
                        key={s.tourScheduleId}
                        type="button"
                        className={`slot ${s.bookable ? 'slot-open' : 'slot-closed'}`}
                        disabled={!s.bookable}
                        onClick={() => setSlot(s)}
                        title={s.reason ? t(`availability.${s.reason}`, s.reason) : undefined}
                      >
                        <span className="slot-time">{s.startTime}</span>
                        <span className="slot-seats">
                          {s.bookable ? t('booking.seatsLeft', { count: s.available }) : t(`availability.${s.reason}`, s.reason ?? '')}
                        </span>
                        <span className="slot-price">{fmt.money(s.price, s.currencyCode)}</span>
                      </button>
                    ))}
                  </div>
                </div>
              ))}
            </div>
          )}
        </Card>
      ) : (
        <Card
          title={t('booking.step3')}
          actions={
            <Button variant="ghost" onClick={() => setSlot(null)}>
              {t('booking.changeDate')}
            </Button>
          }
        >
          <div className="selected-slot">
            <strong>{fmt.date(slot.date)}</strong> · {slot.startTime} · {t('booking.seatsLeft', { count: slot.available })} ·{' '}
            {t('booking.pricePerPerson', { price: fmt.money(slot.price, slot.currencyCode) })}
          </div>
          {needsBranch ? (
            <>
              <BranchPicker
                value={branchId}
                onChange={(id) => {
                  setBranchId(id);
                  if (id) setBranchMissing(false);
                }}
              />
              {branchMissing ? (
                <p className="field-error" role="alert">
                  {t('booking.pickBranch')}
                </p>
              ) : null}
            </>
          ) : null}
          {x.offersPickup ? (
            <PickupFields value={pickup} onChange={setPickup} branchAddress={branchAddress} operatorAddress={x.operatorAddress} error={pickupError} />
          ) : (
            <div className="alert alert-info">{t('pickup.notOffered', { address: x.operatorAddress || x.operatorName })}</div>
          )}
          <ErrorBanner error={error} />
          <ParticipantsForm
            maxSeats={slot.available}
            submitLabel={t('booking.submit')}
            summary={(n) => (
              <>
                {t('booking.people', { count: n })} · <strong>{fmt.money(n * slot.price, slot.currencyCode)}</strong>
              </>
            )}
            onSubmit={book}
          />
        </Card>
      )}
    </>
  );
}
