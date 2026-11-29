import { lazy, Suspense } from 'react'
import { BrowserRouter, Route, Routes, useLocation } from 'react-router'
import { ErrorBoundary } from './components/ErrorBoundary.tsx'

// Each page is its own file, fetched when it is first shown: a shared report link does not
// load the upload form, and the start page does not load the report.
const ComparePage = lazy(() => import('./pages/ComparePage.tsx').then((page) => ({ default: page.ComparePage })))
const ReportPage = lazy(() => import('./pages/ReportPage.tsx').then((page) => ({ default: page.ReportPage })))
const UsagePage = lazy(() => import('./pages/UsagePage.tsx').then((page) => ({ default: page.UsagePage })))
const SeveralPage = lazy(() => import('./pages/SeveralPage.tsx').then((page) => ({ default: page.SeveralPage })))
const ShortlistPage = lazy(() => import('./pages/ShortlistPage.tsx').then((page) => ({ default: page.ShortlistPage })))

export default function App() {
  return (
    <BrowserRouter>
      <Pages />
    </BrowserRouter>
  )
}

function Pages() {
  const { pathname } = useLocation()

  return (
    <ErrorBoundary resetKey={pathname}>
      <Suspense fallback={null}>
        <Routes>
          <Route path="/" element={<ComparePage />} />
          <Route path="/analyses/:id" element={<ReportPage />} />
          <Route path="/usage" element={<UsagePage />} />
          <Route path="/several" element={<SeveralPage />} />
          <Route path="/shortlist" element={<ShortlistPage />} />
          <Route path="*" element={<ComparePage />} />
        </Routes>
      </Suspense>
    </ErrorBoundary>
  )
}
