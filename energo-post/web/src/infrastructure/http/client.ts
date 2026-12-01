import createClient from 'openapi-fetch';
import type { paths } from './schema';
export const api = createClient<paths>({ baseUrl: '/api/v1', credentials: 'include' });
// Add the short-lived access token via middleware when the login use case is implemented.
