import createClient from 'openapi-fetch';
import type { paths } from './schema';

/** The only way to the backend: typed from the OpenAPI document. */
export const api = createClient<paths>({
  baseUrl: window.location.origin,
  fetch: (request) => globalThis.fetch(request),
});
