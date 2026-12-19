import { useCallback, useEffect, useRef, useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import api from './api.js'
import { thisMonth } from './format.js'

/** Loads an address from the API when the page opens (or the address changes). reload() fetches it again. */
export function useLoad(url) {
  const [state, setState] = useState({ data: null, error: null })
  const latest = useRef(0)

  const reload = useCallback(async () => {
    const request = ++latest.current
    try {
      const data = await api.get(url)
      // Ignore an old answer that arrives after a newer request (fast clicking through months).
      if (request === latest.current) setState({ data, error: null })
    } catch (error) {
      if (request === latest.current) setState({ data: null, error })
    }
  }, [url])

  useEffect(() => {
    setState({ data: null, error: null })
    reload()
  }, [reload])

  return { ...state, reload }
}

/**
 * Wraps a form's submit. While one submission is running, further clicks are ignored, so a double
 * click sends one request. The ref blocks immediately; the state (busy) greys out the button.
 */
export function useSubmit(action) {
  const running = useRef(false)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState(null)

  async function submit(event) {
    event?.preventDefault()
    if (running.current) return
    running.current = true
    setBusy(true)
    setError(null)
    try {
      await action()
    } catch (failure) {
      setError(failure)
    } finally {
      running.current = false
      setBusy(false)
    }
  }

  return { submit, busy, error, fields: error?.fields ?? {} }
}

/** The month shown on a page, kept in the address (?month=2026-11) so pages can link to a month. */
export function useMonth() {
  const [params, setParams] = useSearchParams()
  const value = params.get('month')
  const month = /^20\d\d-(0[1-9]|1[0-2])$/.test(value ?? '') ? value : thisMonth()
  return [month, (next) => setParams({ month: next }, { replace: true })]
}
