import { useEffect, useMemo, useState } from 'react';
import { Link, useNavigate, useParams } from 'react-router';
import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api } from '../api/client';
import type {
  Availability,
  BookingParties,
  BookingTerms,
  Branch,
  CancellationPolicy,
  Paged,
  Participant,
  PaymentMode,
  PickupInput,
  Reservation,
  Tour,
  TourSummary,
} from '../api/types';
import { PickupFields } from '../components/forms/PickupFields';
import { PickupTimeSelect } from '../components/forms/PickupTimeSelect';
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

/**
 * La operadora elige para quién es la reserva: directa (walk-in, sin comisión) o a nombre de una empresa aliada, con las
 * condiciones de su alianza. Lo que se envía es la sucursal: la propia o la de la empresa aliada.
 */
function PartyPicker({
  parties,
  partnerId,
  onPartner,
  branchId,
  onBranch,
}: {
  parties: BookingParties;
  /** '' = reserva directa. */
  partnerId: string | null;
  onPartner: (companyId: string | null) => void;
  branchId: string;
  onBranch: (branchId: string) => void;
}) {
  const { t } = useTranslation();
  const { user } = useAuth();
  const direct = partnerId === '';
  const branches = direct ? parties.ownBranches : (parties.partners.find((p) => p.companyId === partnerId)?.branches ?? []);
  const preferred =
    branches.length === 1 ? branches[0].branchId : direct ? (branches.find((b) => b.branchId === user?.branchId)?.branchId ?? '') : '';

  useEffect(() => {
    if (!branchId && preferred) onBranch(preferred);
  }, [branchId, preferred, onBranch]);

  return (
    <fieldset className="payment-modes">
      <legend>{t('booking.forWhom')}</legend>
      <label className="radio-row">
        <input type="radio" name="party" checked={direct} onChange={() => onPartner('')} />
        <span>
          <strong>{t('booking.direct')}</strong>
          <span className="small muted"> · {t('booking.directHelp')}</span>
        </span>
      </label>
      <label className={`radio-row ${parties.partners.length ? '' : 'muted'}`}>
        <input
          type="radio"
          name="party"
          checked={!direct}
          disabled={!parties.partners.length}
          onChange={() => onPartner(parties.partners.length === 1 ? parties.partners[0].companyId : null)}
        />
        <span>
          <strong>{t('booking.forPartner')}</strong>
          <span className="small muted"> · {t(parties.partners.length ? 'booking.forPartnerHelp' : 'booking.noPartners')}</span>
        </span>
      </label>
      {!direct || branches.length !== 1 ? (
        <div className="form-grid">
          {!direct ? (
            <Field label={t('booking.company')}>
              <select value={partnerId ?? ''} onChange={(e) => onPartner(e.target.value || null)}>
                <option value="">{t('common.choose')}</option>
                {parties.partners.map((p) => (
                  <option key={p.companyId} value={p.companyId}>
                    {p.companyName}
                  </option>
                ))}
              </select>
            </Field>
          ) : null}
          <Field label={t('booking.branch')} hint={partnerId !== null && branches.length === 0 ? t('booking.noBranches') : undefined}>
            <select value={branchId} onChange={(e) => onBranch(e.target.value)} disabled={!branches.length}>
              <option value="">{t('common.choose')}</option>
              {branches.map((b) => (
                <option key={b.branchId} value={b.branchId}>
                  {b.name}
                </option>
              ))}
            </select>
          </Field>
        </div>
      ) : null}
    </fieldset>
  );
}

/** Comisión de la reservante para n personas, con el mismo redondeo que la API. */
export function commissionFor(terms: Pick<BookingTerms, 'commissionType' | 'commissionValue' | 'unitPrice'>, people: number) {
  const raw = terms.commissionType === 'PERCENTAGE' ? (terms.unitPrice * people * terms.commissionValue) / 100 : terms.commissionValue * people;
  return Math.round(raw * 100) / 100;
}

/** Lo que la operadora cobra el día del tour según la modalidad. */
export function dueAtTour(mode: PaymentMode, total: number, commission: number) {
  return mode === 'CREDIT' ? 0 : mode === 'COMMISSION_PREPAID' ? total - commission : total;
}

/** Texto corto de la política de cancelación: "48 h o más: 0 % · 24 h o más: 50 % · No-show: 100 %". */
export function PolicySummary({ policy }: { policy: CancellationPolicy }) {
  const { t } = useTranslation();
  const parts = [...policy.rules]
    .sort((a, b) => b.minHoursBefore - a.minHoursBefore)
    .map((r) => t('policy.ruleShort', { hours: r.minHoursBefore, percent: r.penaltyPercent }));
  parts.push(t('policy.noShowShort', { percent: policy.noShowPenaltyPercent }));
  return (
    <span>
      {policy.rules.length === 0 ? `${t('policy.freeCancellation')} · ` : null}
      {parts.join(' · ')}
    </span>
  );
}

/** El agente indica quién cobra al cliente: todo el día del tour, solo el balance (comisión ya cobrada) o crédito. */
function PaymentModePicker({ terms, value, onChange }: { terms: BookingTerms; value: PaymentMode; onChange: (m: PaymentMode) => void }) {
  const { t } = useTranslation();
  const fmt = useFormat();
  return (
    <fieldset className="payment-modes">
      <legend>{t('payment.question')}</legend>
      {(['FULL_AT_TOUR', 'COMMISSION_PREPAID', 'CREDIT'] as PaymentMode[]).map((m) => {
        const allowed = terms.allowedPaymentModes.includes(m);
        return (
          <label key={m} className={`radio-row ${allowed ? '' : 'muted'}`}>
            <input type="radio" name="paymentMode" value={m} checked={value === m} disabled={!allowed} onChange={() => onChange(m)} />
            <span>
              <strong>{t(`payment.mode.${m}`)}</strong>
              <span className="small muted"> · {t(`payment.help.${m}`)}</span>
              {m === 'CREDIT' && !terms.creditEnabled ? <span className="small muted"> ({t('payment.creditNotEnabled')})</span> : null}
              {m === 'CREDIT' && terms.creditEnabled && terms.creditAvailable !== null ? (
                <span className="small muted">
                  {' '}
                  ({t('payment.creditAvailable', { amount: fmt.money(terms.creditAvailable, terms.allianceCurrencyCode) })})
                </span>
              ) : null}
            </span>
          </label>
        );
      })}
    </fieldset>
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
  // La operadora reserva directo o para una empresa aliada; la reserva queda confirmada, así que aquí pone la hora de pick up.
  const isOperator = user?.companyType === 'OPERATOR';
  const needsBranch = isOperator || !user?.branchId;
  const [partnerId, setPartnerId] = useState<string | null>('');
  const direct = isOperator && partnerId === '';
  const [pickupTime, setPickupTime] = useState('');
  const [pickupTimeMissing, setPickupTimeMissing] = useState(false);
  const [branchId, setBranchId] = useState('');
  const [branchMissing, setBranchMissing] = useState(false);
  const [pickup, setPickup] = useState<PickupInput>({ type: 'BRANCH', address: null, notes: null });
  const [pickupError, setPickupError] = useState<string | null>(null);
  const [paymentMode, setPaymentMode] = useState<PaymentMode>('FULL_AT_TOUR');
  const days = 14;

  const tour = useQuery({ queryKey: ['tour', tourId], queryFn: () => api.get<Tour>(`/api/tours/${tourId}`) });
  // La dirección de la sucursal es el pick up "de siempre".
  const pickupBranchId = needsBranch ? branchId : user?.branchId;
  const branch = useQuery({
    queryKey: ['branch', pickupBranchId],
    queryFn: () => api.get<Branch>(`/api/branches/${pickupBranchId}`),
    enabled: !!pickupBranchId && !!tour.data?.offersPickup,
  });
  const parties = useQuery({
    queryKey: ['booking-parties', slot?.date],
    queryFn: () => api.get<BookingParties>('/api/reservations/booking-parties', { tourDate: slot!.date }),
    enabled: isOperator && !!slot,
  });
  const branchAddress = branch.isSuccess ? branch.data.address : undefined;
  useEffect(() => {
    if ((direct || branchAddress === null) && pickup.type === 'BRANCH') setPickup((p) => ({ ...p, type: 'CUSTOM' }));
  }, [branchAddress, direct, pickup.type]);
  const availability = useQuery({
    queryKey: ['availability', tourId, from],
    queryFn: () => api.get<Availability[]>(`/api/tours/${tourId}/availability`, { from, to: addDays(from, days - 1) }),
    placeholderData: keepPreviousData,
  });

  const terms = useQuery({
    queryKey: ['booking-terms', slot?.tourScheduleId, slot?.date, needsBranch ? branchId : 'own'],
    queryFn: () =>
      api.get<BookingTerms>('/api/reservations/terms', {
        tourScheduleId: slot!.tourScheduleId,
        tourDate: slot!.date,
        branchId: needsBranch ? branchId : undefined,
      }),
    enabled: !!slot && (!needsBranch || !!branchId),
  });
  // Si la modalidad elegida no está permitida para este horario, se vuelve a la normal.
  useEffect(() => {
    if (terms.data && !terms.data.allowedPaymentModes.includes(paymentMode)) setPaymentMode('FULL_AT_TOUR');
  }, [terms.data, paymentMode]);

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
    const needsTime = isOperator && offersPickup && pickup.type !== 'OWN_WAY';
    if (needsTime && !pickupTime) {
      setPickupTimeMissing(true);
      return;
    }
    try {
      const r = await api.post<Reservation>('/api/reservations', {
        tourScheduleId: slot.tourScheduleId,
        tourDate: slot.date,
        branchId: needsBranch ? branchId : null,
        participants,
        pickup: offersPickup ? pickup : { type: 'OWN_WAY', address: null, notes: null },
        paymentMode,
        pickupTime: needsTime ? pickupTime : null,
      });
      qc.invalidateQueries({ queryKey: ['availability', tourId] });
      qc.invalidateQueries({ queryKey: ['reservations'] });
      navigate(`/reservations/${r.reservationId}`, { state: { created: true, confirmed: r.status === 'CONFIRMED' } });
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
            <Button
              variant="ghost"
              disabled={from <= today()}
              onClick={() => setFrom(addDays(from, -days) < today() ? today() : addDays(from, -days))}
            >
              ‹ {t('common.previous')}
            </Button>
            <input
              type="date"
              value={from}
              min={today()}
              onChange={(e) => e.target.value && setFrom(e.target.value)}
              aria-label={t('booking.fromDate')}
            />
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
            <Button
              variant="ghost"
              onClick={() => {
                setSlot(null);
                // Las empresas con alianza vigente dependen de la fecha.
                setPartnerId('');
                setBranchId('');
              }}
            >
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
              {!isOperator ? (
                <BranchPicker
                  value={branchId}
                  onChange={(id) => {
                    setBranchId(id);
                    if (id) setBranchMissing(false);
                  }}
                />
              ) : parties.data ? (
                <PartyPicker
                  parties={parties.data}
                  partnerId={partnerId}
                  onPartner={(id) => {
                    setPartnerId(id);
                    setBranchId('');
                    setBranchMissing(false);
                  }}
                  branchId={branchId}
                  onBranch={(id) => {
                    setBranchId(id);
                    if (id) setBranchMissing(false);
                  }}
                />
              ) : (
                <ErrorBanner error={parties.error} />
              )}
              {branchMissing ? (
                <p className="field-error" role="alert">
                  {t('booking.pickBranch')}
                </p>
              ) : null}
            </>
          ) : null}
          {x.offersPickup ? (
            <>
              <PickupFields
                value={pickup}
                onChange={setPickup}
                branchAddress={branchAddress}
                operatorAddress={x.operatorAddress}
                error={pickupError}
                direct={direct}
                confirming={isOperator}
              />
              {isOperator && pickup.type !== 'OWN_WAY' ? (
                <Field
                  label={t('pickup.time')}
                  hint={t('pickup.timeBefore', { start: slot.startTime })}
                  error={pickupTimeMissing ? t('validation.required') : undefined}
                >
                  <PickupTimeSelect
                    value={pickupTime}
                    before={slot.startTime}
                    onChange={(time) => {
                      setPickupTime(time);
                      setPickupTimeMissing(false);
                    }}
                  />
                </Field>
              ) : null}
            </>
          ) : (
            <div className="alert alert-info">{t('pickup.notOffered', { address: x.operatorAddress || x.operatorName })}</div>
          )}
          {terms.data ? (
            <>
              {direct ? (
                <p className="small muted">{t('payment.help.DIRECT')}</p>
              ) : (
                <PaymentModePicker terms={terms.data} value={paymentMode} onChange={setPaymentMode} />
              )}
              <p className="small muted">
                {t('policy.title')}: <PolicySummary policy={terms.data.cancellationPolicy} />
              </p>
            </>
          ) : (
            <ErrorBanner error={terms.error} />
          )}
          <ErrorBanner error={error} />
          <ParticipantsForm
            maxSeats={slot.available}
            submitLabel={t(isOperator ? 'booking.submitOperator' : 'booking.submit')}
            summary={(n) => {
              const total = n * slot.price;
              const commission = terms.data ? commissionFor(terms.data, n) : 0;
              return (
                <>
                  {t('booking.people', { count: n })} · <strong>{fmt.money(total, slot.currencyCode)}</strong>
                  {terms.data && paymentMode !== 'FULL_AT_TOUR' ? (
                    <>
                      {' '}
                      {paymentMode === 'COMMISSION_PREPAID' ? `− ${t('payment.commissionCollected')} ${fmt.money(commission, slot.currencyCode)} ` : null}
                      · {t('payment.balanceAtTour')}: <strong>{fmt.money(dueAtTour(paymentMode, total, commission), slot.currencyCode)}</strong>
                    </>
                  ) : null}
                </>
              );
            }}
            onSubmit={book}
          />
        </Card>
      )}
    </>
  );
}
