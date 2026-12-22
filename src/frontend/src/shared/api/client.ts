import createClient from 'openapi-fetch';
import type { paths } from './schema';

/** What the client needs from the session; the application registers it (src/app/auth/session.ts). */
export interface AccessProvider {
  token(): string | null;
  /** One renewal; true when a new access token is in place. */
  renew(): Promise<boolean>;
}

let access: AccessProvider | null = null;

export function registerAccess(provider: AccessProvider | null) {
  access = provider;
}

function withToken(request: Request): Request {
  const token = access?.token();
  if (token) {
    request.headers.set('Authorization', `Bearer ${token}`);
  }
  return request;
}

/** Sign-in, renewal and sign-out answer 401 for their own reasons; they are never retried. */
const isAuthCall = (request: Request) => new URL(request.url).pathname.startsWith('/api/auth/');

/** Sends the access token; on a 401 renews once and repeats the request once. */
async function send(request: Request): Promise<Response> {
  const again = request.clone();
  const response = await globalThis.fetch(withToken(request));
  if (response.status !== 401 || isAuthCall(request) || !access || !(await access.renew())) {
    return response;
  }
  return globalThis.fetch(withToken(again));
}

/** The only way to the backend: typed from the OpenAPI document. */
export const api = createClient<paths>({
  baseUrl: window.location.origin,
  fetch: send,
});
