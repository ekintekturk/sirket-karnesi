import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { delay, http, HttpResponse } from 'msw';
import { setupServer } from 'msw/node';
import { afterAll, afterEach, beforeAll, describe, expect, it, vi } from 'vitest';
import { SignIn } from '../SignIn';
import { session } from '../session';

const url = '*/api/auth/sign-in';
const server = setupServer();
let requests = 0;

beforeAll(() => server.listen({ onUnhandledFrame: 'error' }));
afterEach(() => {
  server.resetHandlers();
  session.reset();
  requests = 0;
});
afterAll(() => server.close());

function answer(response: () => unknown) {
  server.use(
    http.post(url, () => {
      requests++;
      return response() as Response;
    }),
  );
}

function renderForm() {
  const onSignedIn = vi.fn();
  render(<SignIn onSignedIn={onSignedIn} />);
  return {
    onSignedIn,
    email: screen.getByLabelText('E-posta'),
    password: screen.getByLabelText('Parola'),
    submit: screen.getByRole('button', { name: 'Giriş yap' }),
  };
}

async function fillAndSend(
  user: ReturnType<typeof userEvent.setup>,
  email: string,
  password: string,
) {
  const form = renderForm();
  if (email) await user.type(form.email, email);
  if (password) await user.type(form.password, password);
  await user.click(form.submit);
  return form;
}

describe('SignIn', () => {
  it('works with password managers: named, typed and labelled fields', () => {
    const { email, password } = renderForm();
    expect(email).toHaveAttribute('autocomplete', 'username');
    expect(email).toHaveAttribute('type', 'email');
    expect(password).toHaveAttribute('autocomplete', 'current-password');
    expect(password).toHaveAttribute('type', 'password');
  });

  it('AC-2: a malformed e-mail and an empty password show field errors and send nothing', async () => {
    const user = userEvent.setup();
    answer(() => HttpResponse.json({ accessToken: 't', expiresAt: '2026-12-21T00:00:00Z' }));
    const { email, password } = await fillAndSend(user, 'ayse@', '');

    expect(email).toHaveAttribute('aria-invalid', 'true');
    expect(email).toHaveAccessibleDescription('Geçerli bir e-posta adresi girin.');
    expect(password).toHaveAttribute('aria-invalid', 'true');
    expect(password).toHaveAccessibleDescription('Parolanızı girin.');
    expect(email).toHaveFocus();
    expect(requests).toBe(0);
  });

  it('AC-3: while submitting the form is disabled and the progress is announced', async () => {
    const user = userEvent.setup();
    answer(() => delay('infinite'));
    const { email, password } = await fillAndSend(user, 'ayse@ornek.test', 'parola');

    expect(email).toBeDisabled();
    expect(password).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Giriş yapılıyor…' })).toBeDisabled();
    expect(screen.getAllByRole('status').some((s) => s.textContent === 'Giriş yapılıyor…')).toBe(
      true,
    );
  });

  it('opens the application after a successful sign-in, keeping the token in memory only', async () => {
    const user = userEvent.setup();
    answer(() => HttpResponse.json({ accessToken: 'erişim', expiresAt: '2026-12-21T00:00:00Z' }));
    const { onSignedIn } = await fillAndSend(user, 'Ayse@Ornek.test', 'parola');

    await vi.waitFor(() => expect(onSignedIn).toHaveBeenCalledOnce());
    expect(session.token()).toBe('erişim');
    expect(JSON.stringify({ ...localStorage })).not.toContain('erişim');
    expect(JSON.stringify({ ...sessionStorage })).not.toContain('erişim');
    expect(document.cookie).not.toContain('erişim');
  });

  it('says only that e-mail or password is wrong, keeps the e-mail and clears the password', async () => {
    const user = userEvent.setup();
    answer(() => HttpResponse.json({ title: 'Sign-in failed' }, { status: 401 }));
    const { email, password, onSignedIn } = await fillAndSend(user, 'ayse@ornek.test', 'yanlis');

    expect(await screen.findByRole('alert')).toHaveTextContent('E-posta veya parola hatalı.');
    expect(email).toHaveValue('ayse@ornek.test');
    expect(password).toHaveValue('');
    expect(password).toHaveFocus();
    expect(onSignedIn).not.toHaveBeenCalled();
  });

  it('shows one text for every limit and the form stays usable', async () => {
    const user = userEvent.setup();
    answer(() => HttpResponse.json({}, { status: 429, headers: { 'Retry-After': '900' } }));
    const { email, password } = await fillAndSend(user, 'ayse@ornek.test', 'parola');

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Çok fazla başarısız deneme yapıldı. Lütfen bir süre sonra yeniden deneyin.',
    );
    expect(email).toBeEnabled();
    expect(password).toBeEnabled();
    expect(screen.getByRole('button', { name: 'Giriş yap' })).toBeEnabled();
  });

  it.each([
    ['the service is unreachable', () => HttpResponse.error()],
    ['the attempt counters are unavailable', () => HttpResponse.json({}, { status: 503 })],
    ['the service fails', () => HttpResponse.json({}, { status: 500 })],
  ])('AC-11: when %s it shows the service error and keeps the e-mail', async (_, response) => {
    const user = userEvent.setup();
    answer(response);
    const { email, onSignedIn } = await fillAndSend(user, 'ayse@ornek.test', 'parola');

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Şu an giriş yapılamıyor. Birkaç saniye sonra yeniden deneyin.',
    );
    expect(email).toHaveValue('ayse@ornek.test');
    expect(onSignedIn).not.toHaveBeenCalled();
    expect(session.token()).toBeNull();
  });

  it('announces an expired session above the form', () => {
    render(<SignIn expired onSignedIn={() => undefined} />);
    expect(
      screen.getByText('Oturumunuz sona erdi. Devam etmek için yeniden giriş yapın.'),
    ).toHaveAttribute('role', 'status');
  });
});
