import { useEffect, useRef, useState, type KeyboardEvent, type PointerEvent, type ReactNode } from "react";
import { Box, Link, Stack, Table, TableBody, TableCell, TableHead, TableRow, Typography, useTheme } from "@mui/material";
import { chartPair } from "../theme";

// Bağımlılıksız SVG grafikler. Kurallar: ince çubuk, yuvarlatılmış uç, tek eksen, üzerine gelince ya da ok tuşlarıyla değer,
// her grafiğin tablo hâli. Yazılar metin renginde kalır; rengi sadece işaret taşır.

export function StatCard({ label, value, sub, color, icon, onClick }: { label: string; value: ReactNode; sub?: ReactNode; color?: string; icon?: ReactNode; onClick?: () => void }) {
  return (
    <Box component={onClick ? "button" : "div"} type={onClick ? "button" : undefined} onClick={onClick}
      sx={{ p: 2, border: 1, borderColor: "divider", borderRadius: "12px", bgcolor: "background.paper", minWidth: 0, font: "inherit", color: "inherit", textAlign: "left",
        ...(onClick && { cursor: "pointer", "&:hover": { borderColor: "primary.main" } }) }}>
      <Stack direction="row" spacing={1} sx={{ alignItems: "center", color: "text.secondary", "& svg": { fontSize: 18 } }}>
        {icon}
        <Typography variant="body2" sx={{ fontWeight: 600 }}>{label}</Typography>
      </Stack>
      <Typography component="div" sx={{ fontSize: { xs: 26, sm: 30 }, fontWeight: 800, letterSpacing: -0.6, mt: 0.5, color, lineHeight: 1.2 }}>{value}</Typography>
      {sub && <Typography variant="body2" color="text.secondary">{sub}</Typography>}
    </Box>
  );
}

function useWidth(initial = 560) {
  const ref = useRef<HTMLDivElement>(null);
  const [w, setW] = useState(initial);
  useEffect(() => {
    if (!ref.current) return;
    const ro = new ResizeObserver((e) => setW(Math.max(220, Math.round(e[0].contentRect.width))));
    ro.observe(ref.current);
    return () => ro.disconnect();
  }, []);
  return [ref, w] as const;
}

const nf = (v: number) => v.toLocaleString("tr-TR", { maximumFractionDigits: 1 });
// Eksen üst sınırı: 1, 2, 5 × 10ⁿ
export function niceMax(v: number): number {
  if (v <= 4) return 4;
  const p = 10 ** Math.floor(Math.log10(v));
  return [1, 2, 4, 5, 8, 10].map((m) => m * p).find((x) => x >= v) ?? v;
}

interface Series { label: string; values: (number | null)[]; color: string; kind: "bar" | "line" }

function Frame({ labels, series, min = 0, max, suffix = "", height, name }: {
  labels: string[]; series: Series[]; min?: number; max?: number; suffix?: string; height: number; name: string;
}) {
  const t = useTheme();
  const [ref, W] = useWidth();
  const [at, setAt] = useState<number | null>(null);
  const [table, setTable] = useState(false);
  const top = max ?? niceMax(Math.max(0, ...series.flatMap((s) => s.values.map((v) => v ?? 0))));
  const pad = { l: 38, r: 10, t: 10, b: 26 }, H = height, n = labels.length;
  const step = (W - pad.l - pad.r) / Math.max(1, n);
  const x = (i: number) => pad.l + i * step + step / 2;
  const y = (v: number) => pad.t + (1 - (v - min) / (top - min || 1)) * (H - pad.t - pad.b);
  const ticks = [0, 0.5, 1].map((f) => min + (top - min) * f);
  const every = Math.max(1, Math.ceil(n / Math.max(2, Math.floor((W - pad.l) / 58))));
  const bars = series.filter((s) => s.kind === "bar");
  const bw = Math.min(24, (step * 0.62) / Math.max(1, bars.length));
  const bar = (i: number, v: number, k: number) => {
    const left = x(i) - (bw * bars.length + 2 * (bars.length - 1)) / 2 + k * (bw + 2), h = H - pad.b - y(v), r = Math.min(4, bw / 2, h);
    return `M${left},${H - pad.b}v${-(h - r)}q0,${-r} ${r},${-r}h${bw - 2 * r}q${r},0 ${r},${r}v${h - r}z`;
  };
  const line = (vals: (number | null)[]) => {
    let d = "", pen = false;
    vals.forEach((v, i) => { if (v == null) { pen = false; return; } d += `${pen ? "L" : "M"}${x(i)},${y(v)}`; pen = true; });
    return d;
  };
  const onMove = (e: PointerEvent<SVGSVGElement>) => {
    const box = e.currentTarget.getBoundingClientRect();
    setAt(Math.min(n - 1, Math.max(0, Math.floor((e.clientX - box.left - pad.l) / step))));
  };
  const onKey = (e: KeyboardEvent) => {
    if (e.key === "ArrowRight") { e.preventDefault(); setAt((a) => Math.min(n - 1, (a ?? -1) + 1)); }
    else if (e.key === "ArrowLeft") { e.preventDefault(); setAt((a) => Math.max(0, (a ?? n) - 1)); }
    else if (e.key === "Escape") setAt(null);
  };
  const fmt = (v: number | null) => (v == null ? "veri yok" : `${nf(v)}${suffix}`);

  return (
    <Box>
      <Stack direction="row" sx={{ gap: 2, mb: 0.5, flexWrap: "wrap", alignItems: "center", minHeight: 22 }}>
        {series.length > 1 && series.map((s) => (
          <Stack key={s.label} direction="row" spacing={0.75} sx={{ alignItems: "center" }}>
            <Box sx={s.kind === "bar" ? { width: 10, height: 10, borderRadius: 0.5, bgcolor: s.color } : { width: 16, borderTop: `2px solid ${s.color}` }} />
            <Typography variant="caption" color="text.secondary">{s.label}</Typography>
          </Stack>
        ))}
        <Link component="button" type="button" variant="caption" onClick={() => setTable((v) => !v)} aria-pressed={table} sx={{ ml: "auto !important" }}>{table ? "Grafik" : "Tablo"}</Link>
      </Stack>
      <Box ref={ref} sx={{ position: "relative" }}>
        {table ? <DataTable labels={labels} series={series} fmt={fmt} /> : (<>
          <Box component="svg" width="100%" height={H} viewBox={`0 0 ${W} ${H}`} role="img" tabIndex={0} aria-label={`${name}. Değerler için ok tuşlarını kullanın.`}
            onPointerMove={onMove} onPointerLeave={() => setAt(null)} onKeyDown={onKey} onBlur={() => setAt(null)} sx={{ display: "block", touchAction: "pan-y", borderRadius: 1 }}>
            {ticks.map((v) => (
              <g key={v}>
                <line x1={pad.l} x2={W - pad.r} y1={y(v)} y2={y(v)} stroke={t.palette.divider} />
                <text x={pad.l - 8} y={y(v) + 4} fontSize="11" textAnchor="end" fill={t.palette.text.secondary}>{nf(v)}{suffix}</text>
              </g>
            ))}
            {at !== null && <line x1={x(at)} x2={x(at)} y1={pad.t} y2={H - pad.b} stroke={t.palette.text.disabled} />}
            {bars.map((s, k) => s.values.map((v, i) => !v ? null : <path key={`${k}-${i}`} d={bar(i, v, k)} fill={s.color} opacity={at === null || at === i ? 1 : 0.55} />))}
            {series.filter((s) => s.kind === "line").map((s) => (
              <g key={s.label}>
                <path d={line(s.values)} fill="none" stroke={s.color} strokeWidth={2} strokeLinejoin="round" strokeLinecap="round" />
                {s.values.map((v, i) => v == null || (n > 16 && at !== i) ? null : <circle key={i} cx={x(i)} cy={y(v)} r={at === i ? 5 : 4} fill={s.color} stroke={t.palette.background.paper} strokeWidth={2} />)}
              </g>
            ))}
            {labels.map((l, i) => (i % every === 0) && <text key={i} x={x(i)} y={H - 7} fontSize="11" textAnchor="middle" fill={t.palette.text.secondary}>{l}</text>)}
          </Box>
          {at !== null && (
            <Box role="status" sx={{ position: "absolute", top: 0, left: Math.min(Math.max(x(at), 80), W - 80), transform: "translateX(-50%)", pointerEvents: "none", bgcolor: "background.paper", border: 1, borderColor: "divider", borderRadius: 2, boxShadow: 3, px: 1.25, py: 0.75, whiteSpace: "nowrap", zIndex: 1 }}>
              <Typography variant="caption" color="text.secondary" component="div">{labels[at]}</Typography>
              {series.map((s) => (
                <Stack key={s.label} direction="row" spacing={0.75} sx={{ alignItems: "center" }}>
                  <Box sx={{ width: 10, borderTop: `3px solid ${s.color}` }} />
                  <Typography variant="body2"><b>{fmt(s.values[at])}</b> {s.label}</Typography>
                </Stack>
              ))}
            </Box>
          )}
        </>)}
      </Box>
    </Box>
  );
}

function DataTable({ labels, series, fmt }: { labels: string[]; series: Series[]; fmt: (v: number | null) => string }) {
  return (
    <Box sx={{ maxHeight: 260, overflow: "auto" }} tabIndex={0} role="region" aria-label="Grafiğin tablosu">
      <Table size="small" stickyHeader>
        <TableHead><TableRow><TableCell>Dönem</TableCell>{series.map((s) => <TableCell key={s.label} align="right">{s.label}</TableCell>)}</TableRow></TableHead>
        <TableBody>{labels.map((l, i) => <TableRow key={i}><TableCell>{l}</TableCell>{series.map((s) => <TableCell key={s.label} align="right">{fmt(s.values[i])}</TableCell>)}</TableRow>)}</TableBody>
      </Table>
    </Box>
  );
}

// Haftalık iki seri: çubuk (ör. açılan talep) + çizgi (ör. önlenen); ikisi de aynı eksende
export function BarLine({ labels, bars, line, barLabel, lineLabel, height = 200 }: {
  labels: string[]; bars: number[]; line: (number | null)[]; barLabel: string; lineLabel: string; height?: number;
}) {
  const [a, b] = chartPair(useTheme().palette.mode === "dark");
  return <Frame labels={labels} height={height} name={`${barLabel} ve ${lineLabel}`} series={[{ label: barLabel, values: bars, color: a, kind: "bar" }, { label: lineLabel, values: line, color: b, kind: "line" }]} />;
}

// Tek seri çubuk
export function Columns({ labels, values, label, suffix, height = 200 }: { labels: string[]; values: (number | null)[]; label: string; suffix?: string; height?: number }) {
  const [a] = chartPair(useTheme().palette.mode === "dark");
  return <Frame labels={labels} height={height} suffix={suffix} name={label} series={[{ label, values, color: a, kind: "bar" }]} />;
}

// Tek çizgi, sabit aralık (ör. SLA %0-100 veya puan 1-5)
export function TrendLine({ labels, values, min, max, suffix = "", label = "Değer", height = 160 }: {
  labels: string[]; values: (number | null)[]; min: number; max: number; suffix?: string; label?: string; height?: number;
}) {
  const [a] = chartPair(useTheme().palette.mode === "dark");
  return <Frame labels={labels} height={height} min={min} max={max} suffix={suffix} name={`${label}, haftalık eğilim`} series={[{ label, values, color: a, kind: "line" }]} />;
}

// Yatay çubuklar (ör. kategori dağılımı, öncelik bazında SLA)
export function HBars({ rows, max, format, labelWidth = 110, onPick }: {
  rows: { label: ReactNode; value: number; note?: string; key?: string }[]; max?: number; format?: (v: number) => string; labelWidth?: number; onPick?: (i: number) => void;
}) {
  const [a] = chartPair(useTheme().palette.mode === "dark");
  const m = max ?? Math.max(1, ...rows.map((r) => r.value));
  return (
    <Stack component="ul" spacing={0.5} sx={{ m: 0, p: 0, listStyle: "none" }}>
      {rows.map((r, i) => (
        <Box key={r.key ?? i} component="li">
          <Box component={onPick ? "button" : "div"} type={onPick ? "button" : undefined} onClick={onPick ? () => onPick(i) : undefined}
            sx={{ width: "100%", display: "flex", alignItems: "center", gap: 1.5, border: 0, p: 0.5, borderRadius: 1.5, bgcolor: "transparent", font: "inherit", color: "inherit", textAlign: "left", "&:hover": { bgcolor: "action.hover" }, ...(onPick && { cursor: "pointer" }) }}>
            <Box sx={{ width: { xs: Math.min(labelWidth, 110), sm: labelWidth }, flexShrink: 0, minWidth: 0 }}><Typography variant="body2" component="div" noWrap title={typeof r.label === "string" ? r.label : undefined}>{r.label}</Typography></Box>
            <Box sx={{ flex: 1, minWidth: 40 }}>
              <Box sx={{ width: `${Math.max(r.value > 0 ? 1.5 : 0, (r.value / m) * 100)}%`, height: 14, borderRadius: "0 4px 4px 0", bgcolor: a, transition: "width .4s" }} />
            </Box>
            <Typography variant="body2" sx={{ minWidth: 44, textAlign: "right", fontWeight: 600, fontVariantNumeric: "tabular-nums" }}>{format ? format(r.value) : nf(r.value)}</Typography>
            {r.note && <Typography variant="caption" color="text.secondary" sx={{ minWidth: 56 }}>{r.note}</Typography>}
          </Box>
        </Box>
      ))}
    </Stack>
  );
}

export const weekLabel = (iso: string) => new Date(iso).toLocaleDateString("tr-TR", { day: "numeric", month: "short" });
