import { Navigate, Route, Routes, useLocation } from 'react-router-dom'
import { useAuth } from './auth.jsx'
import { Layout } from './components.jsx'
import AcceptInvitePage from './pages/AcceptInvitePage.jsx'
import ApartmentsPage from './pages/ApartmentsPage.jsx'
import DashboardPage from './pages/DashboardPage.jsx'
import ExpensesPage from './pages/ExpensesPage.jsx'
import LoginPage from './pages/LoginPage.jsx'
import MonthsPage from './pages/MonthsPage.jsx'
import RegisterPage from './pages/RegisterPage.jsx'
import SpendingPage from './pages/SpendingPage.jsx'
import StatementPage from './pages/StatementPage.jsx'

// These checks only decide what is SHOWN. The real protection is in the API, which checks the
// token and the role on every request.
function RequireLogin({ children }) {
  const { user } = useAuth()
  const location = useLocation()
  return user ? children : <Navigate to="/login" replace state={{ from: location.pathname + location.search }} />
}

function TreasurerOnly({ children }) {
  const { isTreasurer } = useAuth()
  return isTreasurer ? children : <p className="alert bad" role="alert">You don't have access to this page.</p>
}

function Home() {
  const { isTreasurer } = useAuth()
  return isTreasurer ? <DashboardPage /> : <StatementPage />
}

export default function App() {
  return (
    <Routes>
      <Route path="/login" element={<LoginPage />} />
      <Route path="/register" element={<RegisterPage />} />
      <Route path="/accept-invitation" element={<AcceptInvitePage />} />
      <Route element={<RequireLogin><Layout /></RequireLogin>}>
        <Route path="/" element={<Home />} />
        <Route path="/expenses" element={<ExpensesPage />} />
        <Route path="/spending" element={<SpendingPage />} />
        <Route path="/apartments" element={<TreasurerOnly><ApartmentsPage /></TreasurerOnly>} />
        <Route path="/months" element={<TreasurerOnly><MonthsPage /></TreasurerOnly>} />
        {/* Not hidden from residents: the API refuses any apartment that isn't theirs. */}
        <Route path="/apartments/:id" element={<StatementPage />} />
        <Route path="*" element={<p>This page does not exist.</p>} />
      </Route>
    </Routes>
  )
}
