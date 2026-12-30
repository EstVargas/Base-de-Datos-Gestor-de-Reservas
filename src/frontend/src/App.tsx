import type { ReactNode } from 'react';
import { Link, Navigate, Route, Routes } from 'react-router';
import { useTranslation } from 'react-i18next';
import { useAuth } from './auth/AuthContext';
import { P } from './auth/permissions';
import { Layout } from './components/Layout';
import { Empty, Loading } from './components/ui';
import { LoginPage } from './pages/LoginPage';
import { HomePage } from './pages/HomePage';
import { AccountPage } from './pages/AccountPage';
import { CompaniesPage } from './pages/CompaniesPage';
import { CompanyDetailPage } from './pages/CompanyDetailPage';
import { AlliancesPage } from './pages/AlliancesPage';
import { UsersPage } from './pages/UsersPage';
import { UserDetailPage } from './pages/UserDetailPage';
import { ToursPage } from './pages/ToursPage';
import { TourDetailPage } from './pages/TourDetailPage';
import { BookPage, BookTourPage } from './pages/BookPage';
import { ReservationsPage } from './pages/ReservationsPage';
import { ReservationDetailPage } from './pages/ReservationDetailPage';
import { CatalogsPage } from './pages/CatalogsPage';
import { AuditPage } from './pages/AuditPage';
import { BillingPage } from './pages/BillingPage';
import { SettlementsPage } from './pages/SettlementsPage';
import { DailyOperationsPage } from './pages/DailyOperationsPage';
import { WebsitesPage } from './pages/WebsitesPage';

/** Muestra la pantalla solo si el usuario tiene el permiso. La API valida igual cada llamada. */
function Need({ perm, children }: { perm: string; children: ReactNode }) {
  const { can } = useAuth();
  const { t } = useTranslation();
  return can(perm) ? <>{children}</> : <Empty>{t('errors.forbidden')}</Empty>;
}

function NotFound() {
  const { t } = useTranslation();
  return (
    <Empty>
      {t('errors.pageNotFound')} <Link to="/">{t('nav.home')}</Link>
    </Empty>
  );
}

export function App() {
  const { user, loading } = useAuth();
  if (loading) return <Loading />;
  if (!user) return <LoginPage />;

  return (
    <Routes>
      <Route element={<Layout />}>
        <Route index element={<HomePage />} />
        <Route path="account" element={<AccountPage />} />
        <Route path="book" element={<Need perm={P.reservationCreate}><BookPage /></Need>} />
        <Route path="book/:tourId" element={<Need perm={P.reservationCreate}><BookTourPage /></Need>} />
        <Route path="reservations" element={<Need perm={P.reservationView}><ReservationsPage /></Need>} />
        <Route path="reservations/:id" element={<Need perm={P.reservationView}><ReservationDetailPage /></Need>} />
        <Route path="operations" element={<Need perm={P.reservationView}><DailyOperationsPage /></Need>} />
        <Route path="websites" element={<Need perm={P.reservationCreate}><WebsitesPage /></Need>} />
        <Route path="tours" element={<Need perm={P.tourView}><ToursPage /></Need>} />
        <Route path="tours/:id" element={<Need perm={P.tourView}><TourDetailPage /></Need>} />
        <Route path="companies" element={<Need perm={P.companyView}><CompaniesPage /></Need>} />
        <Route path="companies/:id" element={<Need perm={P.companyView}><CompanyDetailPage /></Need>} />
        <Route path="alliances" element={<Need perm={P.companyView}><AlliancesPage /></Need>} />
        <Route path="users" element={<Need perm={P.userView}><UsersPage /></Need>} />
        <Route path="users/:id" element={<Need perm={P.userView}><UserDetailPage /></Need>} />
        <Route path="catalogs" element={<Need perm={P.roleView}><CatalogsPage /></Need>} />
        <Route path="audit" element={<Need perm={P.auditView}><AuditPage /></Need>} />
        <Route path="accounts" element={<Need perm={P.reportCommissions}><SettlementsPage /></Need>} />
        <Route path="billing" element={<Need perm={P.reportSales}><BillingPage /></Need>} />
        <Route path="login" element={<Navigate to="/" replace />} />
        <Route path="*" element={<NotFound />} />
      </Route>
    </Routes>
  );
}
