/**
 * Phần tính toán của chức năng cắt hình từ đề PDF (docs/02-nghiep-vu.md mục 1.5, D-50). Tách khỏi giao diện để test.
 * Vùng chọn lưu theo tỉ lệ 0..1 của trang nên không phụ thuộc kích thước hiển thị.
 */
export type Selection = { x: number; y: number; width: number; height: number };
export type Point = { x: number; y: number };

/** Bề rộng (px) dựng trang PDF để cắt: đủ nét cho đồ thị, bảng biến thiên của trang scan A4. */
export const PAGE_RENDER_WIDTH = 2000;
/** Hình cắt ra rộng tối đa chừng này (ảnh nhẹ, vẫn nét trên màn hình học sinh). */
export const MAX_FIGURE_WIDTH = 1200;
/** Vùng nhỏ hơn (px trên trang đã dựng) coi như bấm nhầm. */
export const MIN_FIGURE_SIZE = 20;
export const MAX_PDF_BYTES = 50 * 1024 * 1024;

const clamp = (v: number) => Math.min(1, Math.max(0, v));

/** Vùng chữ nhật từ hai điểm kéo chuột (theo bất kỳ hướng nào), cắt trong phạm vi trang. */
export function selectionFromPoints(a: Point, b: Point): Selection {
  const x1 = clamp(Math.min(a.x, b.x));
  const y1 = clamp(Math.min(a.y, b.y));
  return { x: x1, y: y1, width: clamp(Math.max(a.x, b.x)) - x1, height: clamp(Math.max(a.y, b.y)) - y1 };
}

export function cropPixels(selection: Selection, pageWidth: number, pageHeight: number): Selection {
  const x = Math.round(selection.x * pageWidth);
  const y = Math.round(selection.y * pageHeight);
  return {
    x,
    y,
    width: Math.min(pageWidth - x, Math.round(selection.width * pageWidth)),
    height: Math.min(pageHeight - y, Math.round(selection.height * pageHeight)),
  };
}

export function isUsableCrop(crop: Selection): boolean {
  return crop.width >= MIN_FIGURE_SIZE && crop.height >= MIN_FIGURE_SIZE;
}

/** Kích thước ảnh xuất ra: giữ tỉ lệ, không phóng to, rộng tối đa {@link MAX_FIGURE_WIDTH}. */
export function outputSize(width: number, height: number): { width: number; height: number } {
  if (width <= MAX_FIGURE_WIDTH) {
    return { width, height };
  }
  return { width: MAX_FIGURE_WIDTH, height: Math.max(1, Math.round((height * MAX_FIGURE_WIDTH) / width)) };
}

const IMAGE_REF = /!\[[^\]]*\]\(([^)\s]+)(?:\s+"[^"]*")?\)/g;

export type ImageTarget = { target: string; line: number };

/** Các hình file .md cần (dòng ảnh trỏ tới file, không tính ảnh đã tải lên hay link ngoài), theo thứ tự xuất hiện. */
export function imageTargets(markdown: string): ImageTarget[] {
  const seen = new Set<string>();
  const targets: ImageTarget[] = [];
  markdown.split(/\r?\n/).forEach((text, index) => {
    for (const match of text.matchAll(IMAGE_REF)) {
      const target = (match[1] ?? "").toLowerCase();
      if (!/^(media:|https?:|data:)/.test(target) && !seen.has(target)) {
        seen.add(target);
        targets.push({ target, line: index + 1 });
      }
    }
  });
  return targets;
}

/** Tên file ảnh hợp lệ từ chữ người dùng gõ (bỏ thư mục, khoảng trắng; thiếu đuôi thì thêm .png); null nếu trống. */
export function cleanImageName(input: string): string | null {
  const base = (input.split(/[\\/]/).pop() ?? "").trim().toLowerCase().replace(/[\s()]+/g, "-");
  const stem = base.replace(/\.(png|jpe?g|gif|webp)$/, "").replace(/^[.-]+|[.-]+$/g, "");
  return stem ? `${stem}.png` : null;
}

/** Tên gợi ý khi file .md chưa cần hình nào: hinh-trang2-1.png, không trùng hình đã có. */
export function fallbackImageName(page: number, existing: readonly string[]): string {
  const used = new Set(existing.map((n) => n.toLowerCase()));
  let index = 1;
  while (used.has(`hinh-trang${page}-${index}.png`)) {
    index++;
  }
  return `hinh-trang${page}-${index}.png`;
}

/** Hình còn thiếu kế tiếp sau `current` (quay vòng về đầu); null khi đã đủ. */
export function nextMissing(targets: readonly string[], done: ReadonlySet<string>, current: string | null): string | null {
  const start = current === null ? 0 : targets.indexOf(current) + 1;
  const ordered = [...targets.slice(start), ...targets.slice(0, start)];
  return ordered.find((t) => !done.has(t)) ?? null;
}
