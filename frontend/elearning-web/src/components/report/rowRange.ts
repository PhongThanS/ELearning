import { useCallback, useMemo, useState } from "react";

/** Đoạn dòng đã chọn, tính từ 0, gồm cả hai đầu. */
export interface RowRange {
  from: number;
  to: number;
}

export interface RowMarks {
  a: number | null;
  b: number | null;
}

export const NO_MARKS: RowMarks = { a: null, b: null };

/**
 * Bấm ô CHỌN của một dòng: lần 1 đánh dấu dòng bắt đầu, lần 2 đánh dấu dòng kết thúc (tự đổi chỗ khi bấm ngược từ dưới lên),
 * bấm lại đúng dòng bắt đầu thì bỏ chọn, đã đủ hai đầu thì bắt đầu đoạn mới.
 */
export function nextMarks({ a, b }: RowMarks, row: number): RowMarks {
  if (a === null || b !== null) return { a: row, b: null };
  if (row === a) return NO_MARKS;
  return row < a ? { a: row, b: a } : { a, b: row };
}

export interface RowRangeSelection {
  marks: RowMarks;
  /** Đoạn đang chọn; mới đánh dấu dòng bắt đầu thì đoạn là đúng một dòng đó (chụp riêng một học sinh). null khi chưa chọn. */
  range: RowRange | null;
  mark: (row: number) => void;
  clear: () => void;
  /** Dòng đang được tô (dòng bắt đầu, hoặc nằm trong đoạn). */
  contains: (row: number) => boolean;
}

/** Trạng thái chọn đoạn dòng của khung báo cáo. Gọi `clear` khi đổi thứ tự hoặc bộ lọc dòng. */
export function useRowRange(): RowRangeSelection {
  const [marks, setMarks] = useState<RowMarks>(NO_MARKS);
  const mark = useCallback((row: number) => setMarks((current) => nextMarks(current, row)), []);
  const clear = useCallback(() => setMarks(NO_MARKS), []);
  return useMemo(() => {
    const { a, b } = marks;
    return {
      marks,
      range: a === null ? null : { from: a, to: b ?? a },
      mark,
      clear,
      contains: (row: number) => a !== null && (b === null ? row === a : row >= a && row <= b),
    };
  }, [marks, mark, clear]);
}
