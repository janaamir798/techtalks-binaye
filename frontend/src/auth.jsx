import { createContext, useContext, useEffect, useState } from 'react'
import api, { setSessionExpiredHandler, setToken } from './api.js'

// A React "context" makes the logged-in user available to every component without passing it
// down by hand: const { user, logout } = useAuth()
const AuthContext = createContext(null)
export const useAuth = () => useContext(AuthContext)

export function AuthProvider({ children }) {
  const [user, setUser] = useState(null)
  const [notice, setNotice] = useState('')

  // Used after login and after accepting an invitation: both return { token, user }.
  function startSession(session) {
    setToken(session.token)
    setNotice('')
    setUser(session.user)
  }

  function logout(message = '') {
    setToken(null)
    setUser(null)
    setNotice(message)
  }

  async function login(email, password) {
    startSession(await api.post('/api/auth/login', { email, password }))
  }

  useEffect(() => {
    setSessionExpiredHandler(() => logout('Your session has expired. Please log in again.'))
  }, [])

  return (
    <AuthContext.Provider value={{ user, isTreasurer: user?.role === 'Treasurer', notice, login, logout, startSession }}>
      {children}
    </AuthContext.Provider>
  )
}
