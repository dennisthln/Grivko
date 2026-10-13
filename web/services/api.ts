export class ApiError extends Error {
  constructor(public status: number, public code: string, message: string) { super(message) }
}

export async function apiFetch<T>(path: string, options: Parameters<typeof $fetch<T>>[1] = {}) {
  const config = useRuntimeConfig()
  const token = import.meta.client ? localStorage.getItem('workshop.accessToken') : null
  try {
    return await $fetch<T>(path, { baseURL: config.public.apiBase, ...options, headers: { ...(options.headers || {}), ...(token ? { Authorization: `Bearer ${token}` } : {}) } })
  } catch (error: any) {
    const data = error?.data
    throw new ApiError(error?.statusCode ?? 500, data?.code ?? 'request_failed', data?.detail ?? data?.message ?? 'Die Anfrage konnte nicht verarbeitet werden.')
  }
}

