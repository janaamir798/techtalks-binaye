import { Link } from 'react-router-dom'
import { money } from './format.js'

// The drawings of Binaye: "the building at dusk". A lit window = settled, a dark window = still owes.

const FLOORS = [446, 526, 606]
const COLUMNS = [146, 206, 266, 326]
const DARK = ['446-206', '526-326', '606-146'] // "floor-column" of the windows without light

/** The evening scene next to the login, register and invitation forms. Decoration only. */
export function DuskScene() {
  return (
    <svg className="scene" viewBox="0 0 480 800" preserveAspectRatio="xMidYMax slice" aria-hidden="true">
      <defs>
        <linearGradient id="sky" x1="0" y1="0" x2="0" y2="1">
          <stop offset="0" stopColor="#0c3540" /><stop offset=".45" stopColor="#1d5f6a" />
          <stop offset=".72" stopColor="#c98a55" /><stop offset=".85" stopColor="#f4b860" />
        </linearGradient>
        <linearGradient id="wall" x1="0" y1="0" x2="1" y2="0">
          <stop offset="0" stopColor="#e6c79a" /><stop offset="1" stopColor="#c99f73" />
        </linearGradient>
      </defs>
      <rect width="480" height="800" fill="url(#sky)" />
      <g fill="#fff">
        {[[60, 250], [170, 296], [232, 260], [318, 264], [430, 246], [96, 330], [448, 330]].map(([x, y]) => <circle key={x} cx={x} cy={y} r="1.6" opacity=".8" />)}
      </g>
      <circle cx="398" cy="300" r="24" fill="#fbe3b0" />
      {/* Mountains, then the neighbourhood, then the building: far things are paler */}
      <path d="M0 600c60-50 90-70 140-52s80-58 150-46 90 40 190 12v286H0z" fill="#3c6f78" opacity=".55" />
      <path d="M0 800V590h52v-34h46v60h24v184zM372 800V560h44v-30h38v46h26v224z" fill="#1f5560" />
      {[[16, 610], [66, 580], [66, 620], [394, 586], [430, 560], [430, 600]].map(([x, y]) => <rect key={`${x}-${y}`} x={x} y={y} width="12" height="16" fill="#f4ae3d" opacity=".75" />)}
      {/* Roof: water tanks, as on every roof in Lebanon */}
      <g fill="#8d6c50"><rect x="146" y="384" width="4" height="20" /><rect x="186" y="384" width="4" height="20" /><rect x="300" y="390" width="4" height="14" /><rect x="334" y="390" width="4" height="14" /></g>
      <rect x="140" y="358" width="56" height="28" rx="7" fill="#dfe7e6" /><rect x="140" y="374" width="56" height="12" rx="6" fill="#b4c4c5" />
      <rect x="296" y="368" width="46" height="23" rx="6" fill="#2f7d8a" /><rect x="296" y="381" width="46" height="10" rx="5" fill="#225f6a" />
      <path d="M244 402v-40m-10 6h20m-16 8h12" stroke="#8d6c50" strokeWidth="3" fill="none" />
      <rect x="120" y="408" width="250" height="392" fill="url(#wall)" />
      <path d="M348 408h22v392h-22z" fill="#a67c57" opacity=".55" />
      <rect x="112" y="400" width="266" height="14" rx="3" fill="#f3dcb4" />
      {FLOORS.map((y) => (
        <g key={y}>
          {COLUMNS.map((x) => {
            const lit = !DARK.includes(`${y}-${x}`)
            return (
              <g key={x}>
                <path d={`M${x - 3} ${y + 48}V${y + 12}a18 18 0 0 1 36 0v36z`} fill="#f6e4c4" />
                <path d={`M${x} ${y + 46}V${y + 13}a15 15 0 0 1 30 0v33z`} fill={lit ? '#ffcf66' : '#1f4a53'} />
                <path d={`M${x + 15} ${y - 1}v47M${x} ${y + 20}h30`} stroke={lit ? '#b97a24' : '#3b6f79'} strokeWidth="2" />
              </g>
            )
          })}
          <path d={`M134 ${y + 50}h106v4H134zM254 ${y + 50}h112v4H254z`} fill="#8d6c50" />
        </g>
      ))}
      <path d="M208 800v-76a37 37 0 0 1 74 0v76z" fill="#f6e4c4" /><path d="M215 800v-75a30 30 0 0 1 60 0v75z" fill="#124e57" />
      <path d="M245 696v104" stroke="#0c3a41" strokeWidth="3" /><circle cx="253" cy="752" r="3" fill="#f4ae3d" />
      <path d="M143 722h44v38h-44zM303 722h38v38h-38z" fill="#ffcf66" /><path d="M165 722v38M322 722v38" stroke="#b97a24" strokeWidth="2" />
      <path d="M82 800c-24-64-18-150 4-206 22 56 28 142 4 206z" fill="#0f3d3c" /><path d="M412 800c-20-50-14-122 4-168 18 46 24 118 4 168z" fill="#0f3d3c" />
      <path d="M0 784h480v16H0z" fill="#0c3037" />
    </svg>
  )
}

/** The treasurer's building: one window per apartment, which opens that apartment's statement. */
export function ApartmentBuilding({ apartments }) {
  const count = apartments.length
  const columns = count <= 3 ? count : count === 4 ? 2 : count <= 6 ? 3 : count <= 16 ? 4 : 6
  return (
    <section className="dusk" aria-label="The building, one window per apartment">
      <div className="house" style={{ '--columns': columns, '--columns-phone': Math.min(columns, 4) }}>
        <svg className="roof" viewBox="0 0 200 44" preserveAspectRatio="xMidYMax meet" aria-hidden="true">
          <path d="M18 24v20m40-20v20M134 30v14m30-14v14M96 44V12m-9 5h18m-14 7h10" stroke="#8d6c50" strokeWidth="3" fill="none" />
          <rect x="12" y="4" width="52" height="24" rx="6" fill="#dfe7e6" /><rect x="12" y="18" width="52" height="10" rx="5" fill="#b4c4c5" />
          <rect x="128" y="12" width="42" height="20" rx="5" fill="#2f7d8a" /><rect x="128" y="23" width="42" height="9" rx="4" fill="#1d5560" />
        </svg>
        <div className="wall">
          {apartments.map((a) => <Window key={a.apartmentId} apartment={a} />)}
        </div>
        <div className="entrance" aria-hidden="true"><i /><b /><i /></div>
      </div>
      <p>A lit window is settled. A dark one still owes.</p>
    </section>
  )
}

function Window({ apartment: { apartmentId, apartmentNumber, balanceCents, isActive } }) {
  const owes = balanceCents > 0
  return (
    <Link to={`/apartments/${apartmentId}`} className={`window ${owes ? 'dark' : 'lit'}`}>
      <strong>{apartmentNumber}</strong>
      <span>{owes ? 'Owes' : balanceCents < 0 ? 'Credit' : isActive ? 'Settled' : 'Inactive'}</span>
      {balanceCents !== 0 && <span className="window-amount">{money(Math.abs(balanceCents))}</span>}
    </Link>
  )
}
