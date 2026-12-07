export class ApiError extends Error {
  constructor(public status: number, public code: string, message: string, public fields?: Record<string, string[]>, public traceId?: string) { super(message) }
}

let refreshPromise: Promise<'refreshed' | 'expired' | 'unavailable'> | null = null

async function refreshAccessToken() {
  if (!import.meta.client) return 'unavailable' as const
  const refreshToken = localStorage.getItem('workshop.refreshToken')
  if (!refreshToken) return 'expired' as const
  if (!refreshPromise) {
    const config = useRuntimeConfig()
    refreshPromise = $fetch<{ accessToken: string; refreshToken?: string }>(`${config.public.apiBase}/auth/refresh`, {
      method: 'POST',
      body: { refreshToken },
    }).then(result => {
      localStorage.setItem('workshop.accessToken', result.accessToken)
      if (result.refreshToken) localStorage.setItem('workshop.refreshToken', result.refreshToken)
      return 'refreshed' as const
    }).catch(error => {
      if (error?.statusCode === 401) {
        localStorage.removeItem('workshop.accessToken')
        localStorage.removeItem('workshop.refreshToken')
        return 'expired' as const
      }
      return 'unavailable' as const
    }).finally(() => { refreshPromise = null })
  }
  return refreshPromise
}

export async function apiFetch<T>(path: string, options: Parameters<typeof $fetch<T>>[1] = {}) {
  const config = useRuntimeConfig()
  const request = () => {
    const token = import.meta.client ? localStorage.getItem('workshop.accessToken') : null
    return $fetch<T>(path, { baseURL: config.public.apiBase, ...options, headers: { ...(options.headers || {}), ...(token ? { Authorization: `Bearer ${token}` } : {}) } })
  }
  try {
    return await request()
  } catch (error: any) {
    if (error?.statusCode === 401 && !path.startsWith('/auth/')) {
      const refreshResult = await refreshAccessToken()
      if (refreshResult === 'refreshed') return request()
      if (refreshResult === 'unavailable') throw new ApiError(503, 'api_unavailable', 'Die Verbindung zum Server ist momentan nicht verfügbar.')
    }
    const data = error?.data
    throw new ApiError(error?.statusCode ?? 500, data?.code ?? 'request_failed', data?.detail ?? data?.message ?? 'Die Anfrage konnte nicht verarbeitet werden.', data?.errors && typeof data.errors === 'object' ? data.errors : undefined, data?.traceId)
  }
}

