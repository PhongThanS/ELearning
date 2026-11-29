/**
 * Nạp pdf.js (bản legacy để chạy được trên trình duyệt cũ). Module này chỉ được import động khi người dùng chọn PDF,
 * nên không làm nặng trang. File PDF được đọc ngay trên máy, không gửi lên server.
 *
 * CSP của hệ thống là `script-src 'self'` (không cho biên dịch WebAssembly) nên tắt wasm: ảnh scan JBIG2 / JPX được giải
 * bằng bản JavaScript dự phòng phục vụ ở /pdfjs/wasm/ (xem plugin trong vite.config.ts).
 */
import { GlobalWorkerOptions, getDocument, type PDFDocumentProxy } from "pdfjs-dist/legacy/build/pdf.mjs";
import PdfWorker from "pdfjs-dist/legacy/build/pdf.worker.min.mjs?worker";

export type { PDFDocumentProxy };

let worker: Worker | null = null;

export async function openPdf(file: File): Promise<PDFDocumentProxy> {
  if (!worker) {
    worker = new PdfWorker();
    GlobalWorkerOptions.workerPort = worker;
  }
  const base = `${window.location.origin}${import.meta.env.BASE_URL}pdfjs/`;
  return getDocument({
    data: new Uint8Array(await file.arrayBuffer()),
    wasmUrl: `${base}wasm/`,
    standardFontDataUrl: `${base}standard_fonts/`,
    useWasm: false,
  }).promise;
}
