import { type FormEvent, useEffect, useId, useRef, useState } from 'react';
import { strings } from '../../shared/strings.tr';
import { session } from './session';

const text = strings.signIn;

type Notice = 'wrong' | 'throttled' | 'unavailable' | 'expired' | null;
type FieldErrors = { email?: string; password?: string };

/** Deliberately loose: the service decides; this only catches what cannot be an address. */
const looksLikeEmail = (value: string) => /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(value.trim());

export function SignIn({
  expired = false,
  onSignedIn,
}: {
  expired?: boolean;
  onSignedIn: () => void;
}) {
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [errors, setErrors] = useState<FieldErrors>({});
  const [notice, setNotice] = useState<Notice>(expired ? 'expired' : null);
  const [submitting, setSubmitting] = useState(false);
  const [failures, setFailures] = useState(0);
  const emailField = useRef<HTMLInputElement>(null);
  const passwordField = useRef<HTMLInputElement>(null);
  const id = useId();

  // After a failed attempt the form is enabled again first; only then can the password take focus.
  useEffect(() => {
    if (failures > 0) {
      passwordField.current?.focus();
    }
  }, [failures]);

  async function submit(event: FormEvent) {
    event.preventDefault();
    const found: FieldErrors = {};
    if (!looksLikeEmail(email)) {
      found.email = text.emailInvalid;
    }
    if (password.length === 0) {
      found.password = text.passwordMissing;
    }
    setErrors(found);
    if (found.email || found.password) {
      (found.email ? emailField : passwordField).current?.focus();
      return;
    }

    setSubmitting(true);
    setNotice(null);
    const result = await session.signIn(email.trim(), password);
    setSubmitting(false);
    if (result.kind === 'signed-in') {
      onSignedIn();
      return;
    }
    setPassword('');
    setNotice(result.kind);
    setFailures((count) => count + 1);
  }

  const field = (name: 'email' | 'password') => ({
    id: `${id}-${name}`,
    'aria-invalid': errors[name] ? true : undefined,
    'aria-describedby': errors[name] ? `${id}-${name}-error` : undefined,
  });

  return (
    <div className="auth-page">
      <div className="auth-bar">
        <div className="brand">
          {strings.brand.first} <span>{strings.brand.second}</span>
        </div>
      </div>
      <main className="auth-main">
        <form className="auth-card" noValidate onSubmit={(event) => void submit(event)}>
          <div className="auth-title">
            <h1>{text.title}</h1>
            <p>{text.lead}</p>
          </div>
          {notice === 'expired' && (
            <div role="status" className="notice notice-info">
              {text.expired}
            </div>
          )}
          {notice !== null && notice !== 'expired' && (
            <div role="alert" className="notice notice-error">
              {text[notice]}
            </div>
          )}
          <fieldset disabled={submitting}>
            <div className="field">
              <label htmlFor={`${id}-email`}>{text.email}</label>
              <input
                ref={emailField}
                {...field('email')}
                name="email"
                type="email"
                autoComplete="username"
                value={email}
                onChange={(event) => setEmail(event.target.value)}
              />
              {errors.email && (
                <div id={`${id}-email-error`} className="field-error">
                  {errors.email}
                </div>
              )}
            </div>
            <div className="field">
              <label htmlFor={`${id}-password`}>{text.password}</label>
              <input
                ref={passwordField}
                {...field('password')}
                name="password"
                type="password"
                autoComplete="current-password"
                value={password}
                onChange={(event) => setPassword(event.target.value)}
              />
              {errors.password && (
                <div id={`${id}-password-error`} className="field-error">
                  {errors.password}
                </div>
              )}
            </div>
            <button type="submit" className="primary wide">
              {submitting ? text.submitting : text.submit}
            </button>
          </fieldset>
          {/* One lasting live region, so the progress is read when it starts. */}
          <div role="status" className="visually-hidden">
            {submitting ? text.submitting : ''}
          </div>
          <p className="auth-foot">{text.noAccount}</p>
        </form>
      </main>
    </div>
  );
}
