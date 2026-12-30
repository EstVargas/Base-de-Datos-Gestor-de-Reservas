import { useQuery } from '@tanstack/react-query';
import { api } from '../api/client';
import type { Paged, WebBooking } from '../api/types';
import { useAuth } from '../auth/AuthContext';
import { P } from '../auth/permissions';

/** Cuántas reservas de las webs de esta empresa esperan que alguien las revise. */
export function useWebReviewCount(): number {
  const { can, user } = useAuth();
  const { data } = useQuery({
    queryKey: ['web-bookings', user?.companyId, 'count'],
    queryFn: () => api.get<Paged<WebBooking>>(`/api/companies/${user?.companyId}/web-bookings`, { status: 'REVIEW', pageSize: 1 }),
    enabled: !!user?.companyId && can(P.reservationCreate),
    refetchInterval: 30_000,
  });
  return data?.total ?? 0;
}
