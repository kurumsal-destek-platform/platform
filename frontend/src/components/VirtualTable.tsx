import { useRef, type ReactNode } from "react";
import { Box } from "@mui/material";
import { useVirtualizer } from "@tanstack/react-virtual";

export interface VColumn<T> { label: ReactNode; width: string; align?: "left" | "right"; cell: (row: T) => ReactNode }

// Uzun liste: sadece ekranda görünen satırlar çizilir (binlerce kayıtta da akıcı kalır)
export default function VirtualTable<T>({ rows, columns, label, rowHeight = 44, maxHeight = 560, minWidth = 760, rowKey }: {
  rows: T[]; columns: VColumn<T>[]; label: string; rowHeight?: number; maxHeight?: number; minWidth?: number; rowKey: (row: T, i: number) => string;
}) {
  const box = useRef<HTMLDivElement>(null);
  const v = useVirtualizer({ count: rows.length, getScrollElement: () => box.current, estimateSize: () => rowHeight, overscan: 10 });
  const grid = { display: "grid", gridTemplateColumns: columns.map((c) => c.width).join(" "), columnGap: 16, px: 2, alignItems: "center" } as const;
  return (
    <Box ref={box} tabIndex={0} role="region" aria-label={label} sx={{ maxHeight, overflow: "auto" }}>
      <Box role="table" aria-label={label} aria-rowcount={rows.length + 1} sx={{ minWidth, fontSize: 14 }}>
        <Box role="row" aria-rowindex={1} sx={{ ...grid, position: "sticky", top: 0, zIndex: 1, bgcolor: "background.paper", borderBottom: 1, borderColor: "divider", minHeight: 42, py: 0.75, fontWeight: 700, fontSize: 13, color: "text.secondary" }}>
          {columns.map((c, i) => <Box key={i} role="columnheader" sx={{ textAlign: c.align, lineHeight: 1.25 }}>{c.label}</Box>)}
        </Box>
        <Box role="rowgroup" sx={{ height: v.getTotalSize(), position: "relative" }}>
          {v.getVirtualItems().map((it) => (
            <Box key={rowKey(rows[it.index], it.index)} role="row" aria-rowindex={it.index + 2}
              sx={{ ...grid, position: "absolute", top: 0, left: 0, right: 0, height: it.size, transform: `translateY(${it.start}px)`, borderBottom: 1, borderColor: "divider", "&:hover": { bgcolor: "action.hover" } }}>
              {columns.map((c, i) => <Box key={i} role="cell" sx={{ textAlign: c.align, overflow: "hidden", textOverflow: "ellipsis", whiteSpace: "nowrap", fontVariantNumeric: c.align === "right" ? "tabular-nums" : undefined }}>{c.cell(rows[it.index])}</Box>)}
            </Box>
          ))}
        </Box>
      </Box>
    </Box>
  );
}
