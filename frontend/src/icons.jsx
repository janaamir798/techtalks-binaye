// Small line drawings (SVG) used next to text. They are decoration only: the words are always there too,
// so screen readers skip them (aria-hidden).
const PATHS = {
  // Menu
  dashboard: 'M4 21V5l8-3 8 3v16M2 21h20M9 8h1m4 0h1M9 12h1m4 0h1m-5 9v-4h4v4',
  apartments: 'M6 21V3h12v18M3 21h18M14 12v1',
  expenses: 'M5 3l2 1.5L9.5 3 12 4.5 14.5 3 17 4.5 19 3v18l-2-1.5-2.5 1.5-2.5-1.5L9.5 21 7 19.5 5 21zM9 9h6M9 13h6',
  months: 'M4 6h16v15H4zM4 10.5h16M8 3v4m8-4v4M9 15.5l2 2 4-4',
  spending: 'M4 21h16M6 17v-5m6 5V4m6 13V9',
  statement: 'M6 3h9l4 4v14H6zM15 3v4h4M9.5 12h6m-6 4h6',
  // Expense categories
  Cleaning: 'M14 3l-3 9M6.5 12h9l2 9h-13zM9 21l.5-4m3.5 4v-4',
  Elevator: 'M5 3h14v18H5zM9 10l3-3 3 3M9 14l3 3 3-3',
  WaterPump: 'M12 3c4 5 6 7.5 6 11a6 6 0 0 1-12 0c0-3.5 2-6 6-11zM9.5 14.5a2.5 2.5 0 0 0 2.5 2.5',
  Diesel: 'M13 2L5 13.5h6L10 22l9-12h-6.5z',
  Repairs: 'M20 7a5 5 0 0 1-6.7 4.7L6.5 18.5a2 2 0 0 1-3-3l6.8-6.8A5 5 0 0 1 16 3l-2.5 3L15 8.5 17.5 9z',
  Other: 'M4 8l8-5 8 5v8l-8 5-8-5zM4 8l8 5 8-5M12 13v8',
  // Statement
  payment: 'M3 6h18v12H3zM12 9.5a2.5 2.5 0 1 0 0 5 2.5 2.5 0 0 0 0-5zM6.5 12h.01M17.5 12h.01',
  // Actions
  add: 'M12 5v14M5 12h14',
  invite: 'M15 20c0-3.5-2.5-5-6-5s-6 1.5-6 5M9 11a3.5 3.5 0 1 0 0-7 3.5 3.5 0 0 0 0 7zM19 8v6m-3-3h6',
  edit: 'M4 20l1-4L16 5l3 3L8 19zM14 7l3 3',
  reverse: 'M8 5L4 9l4 4M4 9h10a5.5 5.5 0 0 1 0 11h-3',
  receipt: 'M4 5h16v14H4zM4 16l5-5 4 4 2-2 5 4M15.5 9.5h.01',
}

export function Icon({ name }) {
  return <svg className="icon" viewBox="0 0 24 24" aria-hidden="true"><path d={PATHS[name]} /></svg>
}

/** The colored tile of an expense category. The colors are in styles.css (.cat-Cleaning, ...). */
export function CategoryIcon({ category }) {
  return <span className={`cat cat-${category}`}><Icon name={category} /></span>
}

/** The Binaye mark: a small building with one lit window. */
export function Logo() {
  return (
    <svg className="logo" viewBox="0 0 32 32" aria-hidden="true">
      <path className="logo-wall" d="M6 29V9l10-5 10 5v20z" />
      <path className="logo-dark" d="M11 12h4v4h-4zM11 19h4v4h-4zM17 19h4v4h-4z" />
      <path className="logo-lit" d="M17 12h4v4h-4z" />
    </svg>
  )
}
