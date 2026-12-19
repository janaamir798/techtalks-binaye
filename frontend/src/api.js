import axios from 'axios'

// In development the API runs on another port (.env.development). On the live site the API serves
// this app itself, so the address is empty = "same site".
const http = axios.create({ baseURL: import.meta.env.VITE_API_BASE_URL ?? '' })

// The login token lives only in this variable (TDD §6.3), not in localStorage, so other scripts or
// the next person on this computer can't find it. The price: refreshing the page logs you out.
let token = null
let onSessionExpired = () => {}

export function setToken(value) { token = value }
export function setSessionExpiredHandler(handler) { onSessionExpired = handler }

// Runs before every request: attach the token.
http.interceptors.request.use((config) => {
  if (token) config.headers.Authorization = `Bearer ${token}`
  return config
})

// Runs after every response. The API always answers { success, data } or { success, error }.
// Here we unwrap "data", and turn every failure into one simple object: { code, message, fields, details }.
http.interceptors.response.use(
  (response) => (response.config.responseType === 'blob' ? response.data : response.data.data),
  async (failure) => {
    const error = failure.response?.data?.error
    if (failure.response?.status === 401 && token) onSessionExpired()
    return Promise.reject({
      code: error?.code ?? 'NETWORK_ERROR',
      message: error?.message
        ?? (failure.response ? 'Something went wrong, please try again.' : 'The server could not be reached. Please try again.'),
      fields: error?.code === 'VALIDATION_ERROR' ? fieldErrors(error.details) : {},
      details: error?.details,
    })
  },
)

// { "ExpenseDate": ["The date..."] } → { expenseDate: "The date..." }
function fieldErrors(details) {
  return Object.fromEntries(Object.entries(details ?? {}).map(([name, messages]) => {
    const clean = name.replace('$.', '')
    return [clean.charAt(0).toLowerCase() + clean.slice(1), messages[0]]
  }))
}

export default http
