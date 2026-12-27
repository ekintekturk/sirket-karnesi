import { type KeyboardEvent, type ReactNode, useRef, useState } from 'react';
import { Icon } from '../shared/Icon';
import { strings } from '../shared/strings.tr';
import { type Identity, roleLabel } from './Scorecard';

const { menu } = strings;

/** The pages reached by address (spec 0005: no router package for two pages). */
export type Page = 'scorecard' | 'quotes' | 'jobs';

const pages = [
  {
    page: 'scorecard' as Page,
    href: '#/',
    label: menu.scorecard,
    icon: 'M4 20V10M12 20V4M20 20v-7',
  },
  {
    page: 'quotes' as Page,
    href: '#/teklifler',
    label: menu.quotes,
    icon: 'M6 3h9l4 4v14H6zM9 12h7M9 16h7',
  },
  {
    page: 'jobs' as Page,
    href: '#/isler',
    label: menu.jobs,
    icon: 'M3 8h18v12H3zM9 8V4h6v4',
  },
];

const upcoming = [
  { label: menu.expenses, icon: 'M3 6h18v12H3zM3 11h18' },
  { label: menu.targets, icon: 'M5 21V4h12l-2 4 2 4H5' },
  { label: menu.settings, icon: 'M4 7h10M18 7h2M4 17h2M10 17h10M14 5v4M8 15v4' },
];

const titles: Record<Page, string> = {
  scorecard: menu.scorecard,
  quotes: menu.quotes,
  jobs: menu.jobs,
};

/** Initials of the first and last word: "Ayşe Yılmaz" → "AY". */
const initials = (name: string) => {
  const words = name.trim().split(/\s+/);
  const first = words[0] ?? '';
  const last = words.length > 1 ? (words[words.length - 1] ?? '') : '';
  return (first.charAt(0) + last.charAt(0)).toLocaleUpperCase('tr-TR');
};

export function AppShell({
  children,
  onSignOut,
  identity,
  page = 'scorecard',
}: {
  children: ReactNode;
  onSignOut: () => void;
  identity?: Identity | null;
  page?: Page;
}) {
  const [menuOpen, setMenuOpen] = useState(false);
  const toggle = useRef<HTMLButtonElement>(null);

  function closeOnEscape(event: KeyboardEvent) {
    if (event.key === 'Escape' && menuOpen) {
      setMenuOpen(false);
      toggle.current?.focus();
    }
  }

  return (
    <div className="shell">
      <div className="sidebar" onKeyDown={closeOnEscape}>
        <div className="sidebar-top">
          <div className="brand">
            {strings.brand.first} <span>{strings.brand.second}</span>
          </div>
          <button
            ref={toggle}
            type="button"
            className="menu-toggle"
            aria-expanded={menuOpen}
            aria-controls="ana-menu"
            aria-label={menuOpen ? menu.close : menu.open}
            onClick={() => setMenuOpen(!menuOpen)}
          >
            <Icon size={24} path={menuOpen ? 'M6 6l12 12M18 6L6 18' : 'M4 7h16M4 12h16M4 17h16'} />
          </button>
        </div>
        <nav id="ana-menu" aria-label={menu.label} data-open={menuOpen}>
          <ul>
            {pages.map((item) => (
              <li key={item.page}>
                <a
                  href={item.href}
                  aria-current={item.page === page ? 'page' : undefined}
                  onClick={() => setMenuOpen(false)}
                >
                  <Icon path={item.icon} />
                  <span>{item.label}</span>
                </a>
              </li>
            ))}
            {upcoming.map(({ label, icon }) => (
              <li key={label}>
                <button type="button" disabled>
                  <Icon path={icon} />
                  <span className="menu-label">{label}</span>
                  <span className="menu-soon">{menu.soon}</span>
                </button>
              </li>
            ))}
          </ul>
        </nav>
        <div className="sidebar-foot">
          {strings.version}
          {identity && (
            <>
              <br />
              {identity.organizationName}
            </>
          )}
        </div>
      </div>
      <div className="page">
        <header>
          <span className="header-title">{titles[page]}</span>
          <div className="header-user">
            {identity && (
              <>
                <div className="identity">
                  <div className="identity-name">{identity.userName}</div>
                  <div className="identity-role">{roleLabel(identity.role)}</div>
                </div>
                <div className="avatar" aria-hidden="true">
                  {initials(identity.userName)}
                </div>
              </>
            )}
            <button type="button" className="secondary" onClick={onSignOut}>
              {strings.signIn.signOut}
            </button>
          </div>
        </header>
        <main id="icerik" tabIndex={-1}>
          {children}
        </main>
      </div>
    </div>
  );
}
