/** Rooflines along the horizon. Windows light up in the evening (colours come from the sky). */
const HOUSES: { x: number; w: number; h: number; roof: number; windows: [number, number][] }[] = [
  {
    x: 0,
    w: 120,
    h: 62,
    roof: 30,
    windows: [
      [28, 30],
      [74, 30],
    ],
  },
  {
    x: 132,
    w: 84,
    h: 104,
    roof: 0,
    windows: [
      [18, 22],
      [50, 22],
      [18, 58],
      [50, 58],
    ],
  },
  {
    x: 226,
    w: 140,
    h: 54,
    roof: 38,
    windows: [
      [30, 24],
      [92, 24],
    ],
  },
  {
    x: 384,
    w: 96,
    h: 84,
    roof: 24,
    windows: [
      [20, 26],
      [56, 26],
    ],
  },
  {
    x: 492,
    w: 74,
    h: 126,
    roof: 0,
    windows: [
      [14, 20],
      [42, 20],
      [14, 56],
      [42, 56],
      [14, 92],
    ],
  },
  {
    x: 580,
    w: 150,
    h: 60,
    roof: 34,
    windows: [
      [30, 26],
      [100, 26],
    ],
  },
  {
    x: 748,
    w: 104,
    h: 92,
    roof: 0,
    windows: [
      [20, 22],
      [62, 22],
      [62, 56],
    ],
  },
  {
    x: 866,
    w: 128,
    h: 58,
    roof: 36,
    windows: [
      [28, 26],
      [80, 26],
    ],
  },
  {
    x: 1008,
    w: 80,
    h: 112,
    roof: 0,
    windows: [
      [16, 22],
      [46, 22],
      [16, 60],
      [46, 60],
    ],
  },
  {
    x: 1100,
    w: 138,
    h: 64,
    roof: 30,
    windows: [
      [30, 30],
      [88, 30],
    ],
  },
  {
    x: 1252,
    w: 92,
    h: 86,
    roof: 24,
    windows: [
      [18, 28],
      [54, 28],
    ],
  },
  {
    x: 1356,
    w: 84,
    h: 60,
    roof: 0,
    windows: [
      [18, 20],
      [50, 20],
    ],
  },
];

export function Town() {
  return (
    <svg
      className="town"
      viewBox="0 0 2880 140"
      preserveAspectRatio="xMidYMax slice"
      aria-hidden="true"
    >
      {[...HOUSES, ...HOUSES.map((b) => ({ ...b, x: b.x + 1440 }))].map((b) => (
        <g key={b.x} transform={`translate(${b.x} ${140 - b.h})`}>
          <rect width={b.w} height={b.h + 2} />
          {b.roof > 0 && <path d={`M-8 1 L${b.w / 2} ${-b.roof} L${b.w + 8} 1Z`} />}
          {b.windows.map(([x, y]) => (
            <rect
              key={`${x}-${y}`}
              className="town-window"
              x={x}
              y={y}
              width={16}
              height={18}
              rx={2}
            />
          ))}
        </g>
      ))}
    </svg>
  );
}
