import { unzipSync } from "fflate";

/** Đọc các file giáo viên chọn để nạp điểm (D-95): giải nén ngay trong trình duyệt, server không nhận file zip. */

export const MAX_FILES = 1000;
export const MAX_TOTAL_BYTES = 300 * 1024 * 1024;
export const MAX_MARKDOWN_BYTES = 1024 * 1024;

export type GradingFilesProblem =
  | "mixedZip" | "tooManyFiles" | "tooLarge" | "markdownTooLarge" | "noMarkdown" | "encrypted" | "badZip" | "notUtf8" | "unreadable";

export class GradingFilesError extends Error {
  readonly problem: GradingFilesProblem;
  readonly fileName: string;

  constructor(problem: GradingFilesProblem, fileName = "") {
    super(problem);
    this.name = "GradingFilesError";
    this.problem = problem;
    this.fileName = fileName;
  }
}

export interface GradingFiles {
  markdown: { name: string; content: string }[];
  /** Đường dẫn trong zip (hoặc tên file) → ảnh. Máy chủ ghép ảnh với bài theo tên này. */
  images: Map<string, File>;
  /** File không dùng tới, cần báo cho giáo viên biết. */
  ignored: string[];
  /** Zip chỉ có thư mục `anh/`: có thể là ảnh gốc chưa chữa. */
  maybeOriginals: boolean;
}

interface Entry {
  path: string;
  size: number;
}

const isZip = (name: string) => /\.zip$/i.test(name);
const isMarkdown = (name: string) => /\.md$/i.test(name);
const isPhoto = (name: string) => /\.(?:jpe?g|png)$/i.test(name);
const baseName = (path: string) => path.split("/").at(-1)!;
/** Thư mục có thể nằm trong một thư mục bọc ngoài. */
const inFolder = (path: string, folder: string) => path.toLowerCase().split("/").slice(0, -1).includes(folder);
const isHidden = (path: string) => path.split("/").some((part) => part.startsWith(".") || part === "__MACOSX");
/** Hai file đi kèm gói tải về, chỉ để người chữa đọc. */
const isReference = (path: string) => ["huong-dan.md", "de-bai.md"].includes(baseName(path).toLowerCase());

export async function readGradingFiles(chosen: File[]): Promise<GradingFiles> {
  const zip = chosen.find((f) => isZip(f.name));
  if (zip && chosen.length > 1) throw new GradingFilesError("mixedZip");

  let entries: Entry[];
  let read: (paths: Set<string>) => Promise<Map<string, Uint8Array<ArrayBuffer>>>;
  if (zip) {
    if (zip.size > MAX_TOTAL_BYTES) throw new GradingFilesError("tooLarge");
    const data = await readBytes(zip);
    entries = listZip(data);
    read = async (paths) => extractZip(data, paths);
  } else {
    entries = chosen.map((f) => ({ path: f.name, size: f.size }));
    read = async (paths) => {
      const result = new Map<string, Uint8Array<ArrayBuffer>>();
      for (const file of chosen) if (paths.has(file.name)) result.set(file.name, await readBytes(file));
      return result;
    };
  }

  // Kiểm bằng kích thước khai trong zip, trước khi giải nén
  if (entries.length > MAX_FILES) throw new GradingFilesError("tooManyFiles");
  if (sumSizes(entries) > MAX_TOTAL_BYTES) throw new GradingFilesError("tooLarge");

  const visible = entries.filter((e) => !isHidden(e.path));
  const markdownEntries = visible.filter((e) => isMarkdown(e.path) && !isReference(e.path));
  if (markdownEntries.length === 0) throw new GradingFilesError("noMarkdown");
  if (sumSizes(markdownEntries) > MAX_MARKDOWN_BYTES) throw new GradingFilesError("markdownTooLarge");

  let photos = visible.filter((e) => isPhoto(e.path) && !inFolder(e.path, "hinh-de"));
  const hasOriginals = photos.some((e) => inFolder(e.path, "anh") && !inFolder(e.path, "da-chua"));
  const hasGraded = photos.some((e) => inFolder(e.path, "da-chua"));
  // Có cả ảnh gốc lẫn ảnh đã chữa: chỉ lấy ảnh đã chữa
  if (hasOriginals && hasGraded) photos = photos.filter((e) => inFolder(e.path, "da-chua"));

  const contents = await read(new Set([...markdownEntries, ...photos].map((e) => e.path)));
  const bytes = (entry: Entry) => {
    const data = contents.get(entry.path);
    if (!data) throw new GradingFilesError("badZip");
    return data;
  };

  return {
    markdown: markdownEntries.map((e) => ({ name: e.path, content: decodeUtf8(bytes(e), e.path) })),
    images: new Map(
      photos.map((e) => [e.path, new File([bytes(e)], baseName(e.path), { type: /\.png$/i.test(e.path) ? "image/png" : "image/jpeg" })]),
    ),
    ignored: visible.filter((e) => !isMarkdown(e.path) && !isPhoto(e.path)).map((e) => e.path),
    maybeOriginals: hasOriginals && !hasGraded,
  };
}

const sumSizes = (entries: Entry[]) => entries.reduce((sum, e) => sum + e.size, 0);

async function readBytes(file: File): Promise<Uint8Array<ArrayBuffer>> {
  try {
    return new Uint8Array(await file.arrayBuffer());
  } catch {
    // File vừa bị sửa, đổi tên hoặc xóa sau khi chọn
    throw new GradingFilesError("unreadable", file.name);
  }
}

function decodeUtf8(data: Uint8Array, name: string): string {
  try {
    return new TextDecoder("utf-8", { fatal: true }).decode(data);
  } catch {
    throw new GradingFilesError("notUtf8", name);
  }
}

const unixPath = (name: string) => name.replaceAll("\\", "/");

/** Chỉ dùng hàm đồng bộ của fflate: bản chạy nền tạo worker từ `blob:`, có thể bị CSP chặn. */
function listZip(data: Uint8Array): Entry[] {
  const entries: Entry[] = [];
  try {
    unzipSync(data, {
      filter: (f) => {
        const path = unixPath(f.name);
        if (!path.endsWith("/")) entries.push({ path, size: f.originalSize });
        return false;
      },
    });
  } catch {
    throw new GradingFilesError("badZip");
  }
  if (isEncrypted(data)) throw new GradingFilesError("encrypted");
  return entries;
}

function extractZip(data: Uint8Array, paths: Set<string>): Map<string, Uint8Array<ArrayBuffer>> {
  try {
    const files = unzipSync(data, { filter: (f) => paths.has(unixPath(f.name)) });
    return new Map(Object.entries(files).map(([name, content]) => [unixPath(name), content]));
  } catch {
    throw new GradingFilesError("badZip");
  }
}

/** fflate không báo zip có mật khẩu: tự đọc bit 0 của cờ trong danh mục cuối file zip. */
function isEncrypted(data: Uint8Array): boolean {
  const view = new DataView(data.buffer, data.byteOffset, data.byteLength);
  let end = data.length - 22;
  while (end >= 0 && view.getUint32(end, true) !== 0x06054b50) end--;
  if (end < 0) return false;
  let at = view.getUint32(end + 16, true);
  while (at + 46 <= data.length && view.getUint32(at, true) === 0x02014b50) {
    if (view.getUint16(at + 8, true) & 1) return true;
    at += 46 + view.getUint16(at + 28, true) + view.getUint16(at + 30, true) + view.getUint16(at + 32, true);
  }
  return false;
}
