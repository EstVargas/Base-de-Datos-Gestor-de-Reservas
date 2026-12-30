import { useEffect, useState } from 'react';
import { NavLink, Outlet, useLocation } from 'react-router';
import { useTranslation } from 'react-i18next';
import { useAuth } from '../auth/AuthContext';
import { P } from '../auth/permissions';
import { LANGUAGES } from '../i18n';
import { usePendingCount } from '../lib/pendingReservations';
import { useWebReviewCount } from '../lib/webBookings';

interface NavItem {
  to: string;
  label: string;
  show: boolean;
  end?: boolean;
}

export function useNavItems(): NavItem[] {
  const { t } = useTranslation();
  const { can, isSuperAdmin, user } = useAuth();
  // El menú sale de los permisos: si cambia un permiso, cambia el menú sin tocar código.
  return [
    { to: '/', label: t('nav.home'), show: true, end: true },
    // Reserva la empresa reservante, la operadora (directa o para una aliada) o el Super Admin, que elige la empresa.
    { to: '/book', label: t('nav.book'), show: can(P.reservationCreate) },
    { to: '/reservations', label: t('nav.reservations'), show: can(P.reservationView) },
    { to: '/operations', label: t('operations.title'), show: can(P.reservationView) && (isSuperAdmin || user?.companyType === 'OPERATOR') },
    // El Super Admin entra desde la ficha de cada empresa.
    { to: '/websites', label: t('nav.websites'), show: !isSuperAdmin && can(P.reservationCreate) },
    // Gestión de tours: para quien crea o mantiene tours. Los agentes buscan tours desde Reservar.
    // El administrador de una reservante también tiene estos permisos, pero solo las operadoras tienen tours.
    {
      to: '/tours',
      label: t('nav.tours'),
      show: isSuperAdmin ? can(P.tourView) : user?.companyType === 'OPERATOR' && (can(P.tourCreate) || can(P.tourUpdate) || can(P.scheduleCreate)),
    },
    {
      to: isSuperAdmin || !user?.companyId ? '/companies' : `/companies/${user.companyId}`,
      label: isSuperAdmin ? t('nav.companies') : t('nav.myCompany'),
      show: can(P.companyView),
    },
    { to: '/alliances', label: t('nav.alliances'), show: can(P.companyView) },
    { to: '/accounts', label: t('nav.accounts'), show: can(P.reportCommissions) },
    { to: '/users', label: t('nav.users'), show: can(P.userView) },
    { to: '/catalogs', label: t('nav.catalogs'), show: isSuperAdmin && can(P.roleView) },
    { to: '/audit', label: t('nav.audit'), show: can(P.auditView) },
    { to: '/billing', label: t('nav.billing'), show: isSuperAdmin && can(P.reportSales) },
  ].filter((i) => i.show);
}

export function LanguageSwitch() {
  const { i18n, t } = useTranslation();
  return (
    <label className="lang-switch">
      <span className="sr-only">{t('common.language')}</span>
      <select value={i18n.language} onChange={(e) => i18n.changeLanguage(e.target.value)}>
        {LANGUAGES.map((l) => (
          <option key={l.code} value={l.code}>
            {l.label}
          </option>
        ))}
      </select>
    </label>
  );
}

/** Número rojo de lo que falta por confirmar. No muestra nada si no hay pendientes. */
function PendingBadge({ count, label = 'nav.pendingCount' }: { count: number; label?: string }) {
  const { t } = useTranslation();
  if (count === 0) return null;
  return (
    <span className="nav-badge">
      <span aria-hidden>{count > 99 ? '99+' : count}</span>
      <span className="sr-only">{t(label, { count })}</span>
    </span>
  );
}

export function Layout() {
  const { t } = useTranslation();
  const { user, logout } = useAuth();
  const items = useNavItems();
  const pendingCount = usePendingCount();
  const webCount = useWebReviewCount();
  const [open, setOpen] = useState(false);
  const location = useLocation();

  useEffect(() => setOpen(false), [location.pathname]);

  return (
    <div className={`shell ${open ? 'nav-open' : ''}`}>
      <header className="topbar">
        <button type="button" className="icon-btn menu-btn" aria-label={t('nav.menu')} onClick={() => setOpen((o) => !o)}>
          <svg width="22" height="22" viewBox="0 0 24 24" aria-hidden>
            <path d="M4 7h16M4 12h16M4 17h16" stroke="currentColor" strokeWidth="2" strokeLinecap="round" />
          </svg>
          <PendingBadge count={pendingCount} />
        </button>
        <NavLink to="/" className="brand">
          <img src="/favicon.svg" alt="" width="26" height="26" />
          <span>{t('app.name')}</span>
        </NavLink>
        <div className="topbar-right">
          <LanguageSwitch />
        </div>
      </header>

      <nav className="sidebar" aria-label={t('nav.menu')}>
        <ul>
          {items.map((i) => (
            <li key={i.to}>
              <NavLink to={i.to} end={i.end}>
                {i.label}
                {i.to === '/' ? <PendingBadge count={pendingCount} /> : null}
                {i.to === '/websites' ? <PendingBadge count={webCount} label="nav.webReviewCount" /> : null}
              </NavLink>
            </li>
          ))}
        </ul>
        <div className="sidebar-user">
          <div className="user-name">
            {user?.firstName} {user?.lastName}
          </div>
          <div className="muted small">{t(`role.${user?.role}`, user?.role ?? '')}</div>
          <div className="sidebar-links">
            <NavLink to="/account">{t('nav.account')}</NavLink>
            <button type="button" className="link-btn" onClick={logout}>
              {t('nav.logout')}
            </button>
          </div>
        </div>
      </nav>
      <button type="button" className="scrim" aria-hidden tabIndex={-1} onClick={() => setOpen(false)} />

      <main className="content">
        <Outlet />
      </main>
    </div>
  );
}
