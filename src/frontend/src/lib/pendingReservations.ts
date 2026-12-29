import { useQuery } from '@tanstack/react-query';
import { api } from '../api/client';
import type { Paged, ReservationSummary } from '../api/types';
import { useAuth } from '../auth/AuthContext';
import { P } from '../auth/permissions';
import { today } from './format';

/**
 * Reservas de hoy en adelante que esperan confirmación. La usan Inicio y el número rojo del menú, así siempre coinciden.
 * Se consulta cada 30 segundos para que una reserva nueva aparezca sin recargar la página.
 */
export function usePendingReservations() {
  const { can } = useAuth();
  const from = today();
  return useQuery({
    queryKey: ['reservations', 'pending', from],
    queryFn: () => api.get<Paged<ReservationSummary>>('/api/reservations', { status: 'REQUESTED', from, pageSize: 50 }),
    enabled: can(P.reservationView) && can(P.reservationConfirm),
    refetchInterval: 30_000,
  });
}

/** Cuántas debe confirmar este usuario. El Super Admin ve las de todas las empresas en Inicio, pero no recibe el aviso. */
export function usePendingCount(): number {
  const { user } = useAuth();
  const { data } = usePendingReservations();
  return user?.companyType === 'OPERATOR' ? (data?.total ?? 0) : 0;
}
