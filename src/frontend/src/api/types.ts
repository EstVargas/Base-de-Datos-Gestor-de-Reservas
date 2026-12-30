// Tipos que reflejan los contratos de la API (src/backend/src/GestorReservas.Application).

export interface Paged<T> {
  items: T[];
  total: number;
  page: number;
  pageSize: number;
}

export interface UserProfile {
  userId: string;
  email: string;
  firstName: string;
  lastName: string;
  role: string;
  companyId: string | null;
  branchId: string | null;
  /** OPERATOR o RESERVANT; null para el Super Admin. */
  companyType: 'OPERATOR' | 'RESERVANT' | null;
  permissions: string[];
}

export interface TokenPair {
  accessToken: string;
  accessTokenExpiresAt: string;
  refreshToken: string;
  refreshTokenExpiresAt: string;
}

export interface AuthResult {
  tokens: TokenPair;
  user: UserProfile;
}

export interface Company {
  companyId: string;
  code: string;
  legalName: string;
  commercialName: string;
  type: 'OPERATOR' | 'RESERVANT';
  status: string;
  taxIdentification: string | null;
  email: string | null;
  phone: string | null;
  address: string | null;
  countryCode: string;
  currencyCode: string;
  timeZoneId: string;
}

export type CompanyInput = Omit<Company, 'companyId' | 'status'>;

export interface BillingRow {
  month: string;
  companyId: string;
  companyName: string;
  companyType: string;
  confirmedReservations: number;
  participants: number;
}

export interface CompanyOption {
  companyId: string;
  commercialName: string;
  type: string;
}

export interface Branch {
  branchId: string;
  companyId: string;
  code: string;
  name: string;
  status: string;
  email: string | null;
  phone: string | null;
  address: string | null;
  countryCode: string;
  timeZoneId: string;
}

export type BranchInput = Omit<Branch, 'branchId' | 'companyId' | 'status'>;

export interface Alliance {
  allianceId: string;
  operatorCompanyId: string;
  operatorName: string;
  reservantCompanyId: string;
  reservantName: string;
  status: string;
  commissionType: 'PERCENTAGE' | 'FIXED';
  commissionValue: number;
  currencyCode: string;
  startDate: string;
  endDate: string;
  notes: string | null;
  creditEnabled: boolean;
  creditLimit: number | null;
  settlementPeriod: SettlementPeriod;
  tourCommissions: TourCommission[];
  currencyMode: CurrencyMode;
  secondaryCurrencyCode: string | null;
  /** Unidades de currencyCode por 1 unidad de secondaryCurrencyCode. */
  exchangeRate: number | null;
  /** Huella de las condiciones; se devuelve al aceptar para confirmar que son las que se revisaron. */
  termsToken: string;
}

/** Un cambio de condiciones en una alianza ya aceptada. */
export interface AllianceChange {
  allianceId: string;
  operatorName: string;
  reservantCompanyId: string;
  occurredAt: string;
  field: string;
  tourName: string | null;
  previous: string | null;
  current: string | null;
}

export type CurrencyMode = 'FIXED' | 'EXCHANGE_RATE';

export type SettlementPeriod = 'WEEKLY' | 'BIWEEKLY' | 'MONTHLY';
export type PaymentMode = 'FULL_AT_TOUR' | 'COMMISSION_PREPAID' | 'CREDIT';

/** Comisión de un tour dentro de una alianza; reemplaza la general para ese tour. */
export interface TourCommission {
  tourId: string;
  tourName: string | null;
  commissionType: 'PERCENTAGE' | 'FIXED';
  commissionValue: number;
}

export interface AllianceInput {
  operatorCompanyId: string | null;
  reservantCompanyId: string;
  commissionType: string;
  commissionValue: number;
  currencyCode: string;
  startDate: string;
  endDate: string;
  notes: string | null;
  creditEnabled: boolean;
  creditLimit: number | null;
  settlementPeriod: SettlementPeriod;
  currencyMode: CurrencyMode;
  secondaryCurrencyCode: string | null;
  exchangeRate: number | null;
}

export interface User {
  userId: string;
  companyId: string | null;
  branchId: string | null;
  role: string;
  status: string;
  firstName: string;
  lastName: string;
  email: string;
  phone: string | null;
  lastLoginAt: string | null;
  lockedUntil: string | null;
}

export interface PermissionException {
  code: string;
  isGranted: boolean;
  expiresAt: string | null;
  reason: string | null;
  grantedAt: string;
  revokedAt: string | null;
}

export interface UserPermissions {
  userId: string;
  role: string;
  effective: string[];
  exceptions: PermissionException[];
}

export interface ScheduleDays {
  monday: boolean;
  tuesday: boolean;
  wednesday: boolean;
  thursday: boolean;
  friday: boolean;
  saturday: boolean;
  sunday: boolean;
}

export interface Schedule {
  tourScheduleId: string;
  tourId: string;
  startTime: string;
  capacity: number;
  price: number;
  currencyCode: string;
  status: string;
  days: ScheduleDays;
}

export interface ScheduleInput {
  startTime: string;
  capacity: number;
  price: number;
  currencyCode: string;
  days: ScheduleDays;
  priceChangeReason?: string | null;
}

export interface TourSummary {
  tourId: string;
  operatorCompanyId: string;
  operatorName: string;
  code: string;
  name: string;
  durationMinutes: number;
  status: string;
}

export interface Tour extends TourSummary {
  timeZoneId: string;
  description: string | null;
  restrictions: string | null;
  recommendations: string | null;
  schedules: Schedule[];
  /** Al reservar se pide dónde recoger al cliente. */
  offersPickup: boolean;
  operatorAddress: string | null;
  inclusions: TourInclusion[];
  cancellationPolicy: CancellationPolicy;
}

/** Cancelar con minHoursBefore horas o más de anticipación cobra penaltyPercent del total. */
export interface CancellationRule {
  minHoursBefore: number;
  penaltyPercent: number;
}

export interface CancellationPolicy {
  noShowPenaltyPercent: number;
  rules: CancellationRule[];
}

/** Algo de la lista de una operadora que pueden incluir sus tours. */
export interface InclusionItem {
  inclusionItemId: string;
  companyId: string;
  name: string;
  toursUsing: number;
}

export interface TourInclusion {
  inclusionItemId: string;
  name: string;
  details: string | null;
}

export interface TourInclusionInput {
  inclusionItemId: string;
  details: string | null;
}

export interface TourInput {
  operatorCompanyId: string | null;
  code: string;
  name: string;
  description: string | null;
  durationMinutes: number;
  restrictions: string | null;
  recommendations: string | null;
  offersPickup: boolean;
  /** Solo lo manda el administrador (permiso tour.includes). Sin enviarlo, no cambia. */
  inclusions?: TourInclusionInput[];
}

export interface CalendarException {
  operationCalendarExceptionId: string;
  date: string;
  type: 'BLOCKED' | 'HOLIDAY' | 'SUSPENDED';
  reason: string | null;
}

export interface Availability {
  tourScheduleId: string;
  date: string;
  startTime: string;
  capacity: number;
  held: number;
  available: number;
  price: number;
  currencyCode: string;
  bookable: boolean;
  reason: string | null;
}

export interface Participant {
  participantId?: string;
  firstName: string;
  lastName: string;
  email: string | null;
  phone: string | null;
  notes: string | null;
}

export interface StatusHistory {
  previousStatus: string | null;
  newStatus: string;
  changedAt: string;
  changedBy: string;
  notes: string | null;
}

export interface ReservationSummary {
  reservationId: string;
  status: string;
  tourDate: string;
  startTime: string;
  tourId: string;
  tourName: string;
  operatorName: string;
  /** Null en una reserva directa de la operadora. */
  reservantName: string | null;
  branchName: string;
  numberOfParticipants: number;
  totalPrice: number;
  currencyCode: string;
  createdAt: string;
  pickup: Pickup;
  paymentMode: PaymentMode;
  /** Lo que la operadora le cobra al cliente: total menos comisión si la reservante ya la cobró. */
  balance: number;
  /** De qué web conectada llegó; null si no viene de una. */
  websiteName: string | null;
  paidOnline: number | null;
}

export interface BookingBranch {
  branchId: string;
  name: string;
  address: string | null;
}

/** Para quién puede reservar la operadora: sus sucursales (reserva directa) y las empresas con alianza vigente ese día. */
export interface BookingParties {
  ownBranches: BookingBranch[];
  partners: { allianceId: string; companyId: string; companyName: string; branches: BookingBranch[] }[];
}

/** Condiciones para reservar: comisión que aplica, modalidades de pago permitidas, crédito y política de cancelación. */
export interface BookingTerms {
  allianceId: string | null;
  unitPrice: number;
  currencyCode: string;
  commissionType: 'PERCENTAGE' | 'FIXED';
  commissionValue: number;
  commissionCurrencyCode: string;
  tourSpecificCommission: boolean;
  allowedPaymentModes: PaymentMode[];
  /** Unidades de la moneda de la alianza por 1 unidad de la moneda del tour. */
  exchangeRate: number;
  creditEnabled: boolean;
  creditLimit: number | null;
  creditUsed: number;
  creditAvailable: number | null;
  allianceCurrencyCode: string;
  cancellationPolicy: CancellationPolicy;
}

export interface ReservationPayment {
  paymentMode: PaymentMode;
  /** Balance que la operadora le cobra al cliente; cuando la reserva termina, lo que cobró según el cargo final. */
  dueAtTour: number;
  cancellationPolicy: CancellationPolicy;
  penaltyPercent: number | null;
  chargedAmount: number | null;
  chargeAdjustmentReason: string | null;
  finalCommission: number | null;
  /** La comisión la fijó un administrador (no es la proporcional). */
  commissionOverridden: boolean;
  operatorOwes: number | null;
  reservantOwes: number | null;
  settlementId: string | null;
  settlementStatus: SettlementStatus | null;
  canAdjustCharge: boolean;
}

export type SettlementStatus = 'PROPOSED' | 'ACCEPTED' | 'PAID' | 'REJECTED';

/** Saldo de una alianza en una moneda. Montos netos: positivo = la reservante le debe a la operadora. */
export interface BalanceRow {
  allianceId: string;
  operatorCompanyId: string;
  operatorName: string;
  reservantCompanyId: string;
  reservantName: string;
  currencyCode: string;
  settlementPeriod: SettlementPeriod;
  reservationCount: number;
  totalCharged: number;
  totalCommission: number;
  collectedByReservant: number;
  collectedByOperator: number;
  operatorOwes: number;
  reservantOwes: number;
  net: number;
  pendingNet: number;
  inProcessNet: number;
  paidNet: number;
  creditEnabled: boolean;
  creditLimit: number | null;
  creditUsed: number | null;
}

export interface LedgerLine {
  reservationId: string;
  tourDate: string;
  tourName: string;
  branchName: string;
  status: string;
  paymentMode: PaymentMode;
  participants: number;
  total: number;
  charged: number;
  commission: number;
  collectedByReservant: number;
  collectedByOperator: number;
  operatorOwes: number;
  reservantOwes: number;
  net: number;
  currencyCode: string;
  settlementId: string | null;
  settlementStatus: SettlementStatus | null;
  chargeAdjustmentReason: string | null;
  originalTotal: number;
  originalCurrencyCode: string;
  exchangeRate: number;
}

export interface Settlement {
  settlementId: string;
  allianceId: string;
  operatorCompanyId: string;
  operatorName: string;
  reservantCompanyId: string;
  reservantName: string;
  currencyCode: string;
  periodFrom: string;
  periodTo: string;
  status: SettlementStatus;
  reservationCount: number;
  totalCharged: number;
  totalCommission: number;
  operatorOwes: number;
  reservantOwes: number;
  netAmount: number;
  proposedByCompanyId: string;
  createdAt: string;
  acceptedAt: string | null;
  paidAt: string | null;
  paymentReference: string | null;
  rejectedAt: string | null;
  rejectionReason: string | null;
  notes: string | null;
  canAccept: boolean;
  canReject: boolean;
  canMarkPaid: boolean;
  lines: LedgerLine[] | null;
}

/** BRANCH: la dirección de la sucursal ("donde siempre"). CUSTOM: otra dirección. OWN_WAY: llega por su cuenta a la oficina. */
export type PickupType = 'BRANCH' | 'CUSTOM' | 'OWN_WAY';

export interface PickupInput {
  type: PickupType;
  address: string | null;
  notes: string | null;
}

/** type es null en reservas anteriores al pick up. Con OWN_WAY, address es la oficina de la operadora. */
export interface Pickup {
  type: PickupType | null;
  address: string | null;
  notes: string | null;
  time: string | null;
  needsTime: boolean;
}

export interface Reservation {
  /** De qué web conectada llegó. Solo lo ve la empresa dueña de la web. */
  website: { name: string; reference: string; paidOnline: number | null } | null;
  /** Precio actual del tour, si la reserva llegó de una web con otro y falta confirmarla. */
  tourPrice: { unitPrice: number; currencyCode: string } | null;
  reservationId: string;
  status: string;
  /** Null en una reserva directa de la operadora, igual que reservantCompanyId y reservantName. */
  allianceId: string | null;
  tourId: string;
  tourName: string;
  tourScheduleId: string;
  tourDate: string;
  startTime: string;
  timeZoneId: string;
  operatorCompanyId: string;
  operatorName: string;
  reservantCompanyId: string | null;
  reservantName: string | null;
  branchId: string;
  branchName: string;
  numberOfParticipants: number;
  unitPrice: number;
  totalPrice: number;
  currencyCode: string;
  commissionType: string;
  commissionValue: number;
  commissionAmount: number;
  commissionCurrencyCode: string;
  confirmationDate: string | null;
  cancellationDate: string | null;
  cancellationReason: string | null;
  createdAt: string;
  canModify: boolean;
  participants: Participant[];
  history: StatusHistory[];
  pickup: Pickup;
  offersPickup: boolean;
  operatorAddress: string | null;
  branchAddress: string | null;
  payment: ReservationPayment;
  /** El usuario es de la empresa que hizo la reserva: puede editarla y cancelarla. */
  canManage: boolean;
}

export interface Role {
  code: string;
  name: string;
  description: string | null;
  permissions: string[];
}

export interface Permission {
  code: string;
  module: string;
  name: string;
  description: string | null;
}

export interface Catalogs {
  roles: Role[];
  permissions: Permission[];
}

export interface AuditEntry {
  auditLogId: string;
  occurredAt: string;
  userId: string | null;
  userEmail: string | null;
  companyId: string | null;
  action: string;
  entityName: string;
  recordId: string;
  previousValues: string | null;
  newValues: string | null;
  ipAddress: string | null;
}

/** Dinero en la moneda del tour. total = commissionCollected + balance + onCredit. */
export interface OperationsMoney {
  total: number;
  commissionCollected: number;
  /** Lo que el cliente le paga a la operadora el día del tour. */
  balance: number;
  /** Lo que la reservante le queda debiendo a la operadora. */
  onCredit: number;
  commissionOwed: number;
  /** Lo que el cliente ya le pagó a la operadora en su web. */
  paidOnline: number;
  net: number;
}

export interface OperationsLine {
  reservationId: string;
  status: string;
  startTime: string;
  tourName: string;
  reservantName: string | null;
  branchName: string | null;
  contactName: string | null;
  contactPhone: string | null;
  people: number;
  pickupNotes: string | null;
  paymentMode: WebsitePaymentMode;
  currencyCode: string;
  money: OperationsMoney;
}

export interface OperationsGroup {
  pickupType: 'PICKUP' | 'OWN_WAY' | null;
  time: string | null;
  place: string | null;
  people: number;
  lines: OperationsLine[];
}

export interface OperationsCurrencyTotal {
  currencyCode: string;
  reservations: number;
  people: number;
  money: OperationsMoney;
  byMode: { paymentMode: WebsitePaymentMode; reservations: number; people: number; money: OperationsMoney }[];
}

/** Reporte de operaciones de un día de una operadora. */
export interface DailyOperations {
  date: string;
  operatorCompanyId: string;
  operatorName: string;
  reservations: number;
  people: number;
  pendingReservations: number;
  pendingPeople: number;
  groups: OperationsGroup[];
  cancelledWithCharge: OperationsLine[];
  totals: OperationsCurrencyTotal[];
}

/** PAID_ONLINE solo para operadoras: el cliente ya le pagó en su web. */
export type WebsitePaymentMode = PaymentMode | 'PAID_ONLINE';

export interface WebsiteInput {
  name: string;
  url: string | null;
  branchId: string;
  paymentMode: WebsitePaymentMode;
  dateOrder: 'DMY' | 'MDY';
  isActive: boolean;
  /** Dato (date, people...) → nombre del campo en la web. */
  fieldMap: Record<string, string>;
}

/** Una web de la empresa que envía sus reservas al sistema. */
export interface Website extends WebsiteInput {
  websiteConnectionId: string;
  companyId: string;
  branchName: string;
  products: { websiteProductId: string; externalProduct: string; tourId: string; tourName: string; tourScheduleId: string | null; startTime: string | null }[];
  lastReceivedAt: string | null;
  received: number;
  lastFields: Record<string, string>;
}

/** La clave de la dirección privada solo llega al crearla o cambiarla. */
export interface WebsiteKey {
  website: Website;
  key: string;
}

export interface WebBooking {
  websiteBookingId: string;
  websiteConnectionId: string;
  websiteName: string;
  reference: string;
  receivedAt: string;
  status: 'REVIEW' | 'CREATED' | 'DISCARDED';
  issue: string | null;
  issueDetail: string | null;
  reservationId: string | null;
  product: string | null;
  tourDate: string | null;
  startTime: string | null;
  people: number | null;
  firstName: string | null;
  lastName: string | null;
  email: string | null;
  phone: string | null;
  notes: string | null;
  pickup: string | null;
  tourId: string | null;
  tourScheduleId: string | null;
  fields: Record<string, string>;
  /** La web mandó un precio. Si unitPrice (por persona) es null, hay que indicarlo. */
  sentPrice: boolean;
  unitPrice: number | null;
  currencyCode: string | null;
}
