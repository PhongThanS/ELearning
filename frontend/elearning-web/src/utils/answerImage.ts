/** Chuẩn bị ảnh bài làm trước khi tải lên (D-80): thu nhỏ và xuất lại JPEG, nhờ đó ảnh gửi đi không còn vị trí GPS. */

export const MAX_IMAGES_PER_ANSWER = 10;
export const MAX_IMAGE_BYTES = 10 * 1024 * 1024;
const MAX_EDGE = 2000;
const JPEG_QUALITY = 0.85;
const THUMBNAIL_EDGE = 300;

export type AnswerImageProblem = "heic" | "unreadable";

export class AnswerImageError extends Error {
  readonly problem: AnswerImageProblem;

  constructor(problem: AnswerImageProblem) {
    super(problem);
    this.problem = problem;
  }
}

export function isHeic(file: Pick<File, "name" | "type">): boolean {
  return /^image\/hei[cf]/i.test(file.type) || /\.hei[cf]$/i.test(file.name);
}

/** Windows thường không điền type cho file HEIC nên phải xét cả phần mở rộng. */
export function isImageFile(file: Pick<File, "name" | "type">): boolean {
  return file.type.startsWith("image/") || isHeic(file);
}

/** Kích thước sau khi thu để cạnh dài không quá `max`; ảnh nhỏ giữ nguyên. */
export function fitWithin(width: number, height: number, max = MAX_EDGE): { width: number; height: number } {
  const scale = Math.min(1, max / Math.max(width, height, 1));
  return { width: Math.max(1, Math.round(width * scale)), height: Math.max(1, Math.round(height * scale)) };
}

export interface PreparedImage {
  file: File;
  /** Ảnh nhỏ dạng data: để hiển thị trong lúc tải lên. */
  thumbnail: string;
}

/** Dùng data:, không dùng blob:, vì CSP của server chỉ cho img-src 'self' data: (deploy/nginx/snippets/security-headers.conf). */
export async function prepareAnswerImage(file: File): Promise<PreparedImage> {
  try {
    const image = await loadImage(await readAsDataUrl(file));
    const canvas = draw(image, MAX_EDGE);
    const blob = await new Promise<Blob | null>((resolve) => canvas.toBlob(resolve, "image/jpeg", JPEG_QUALITY));
    if (!blob) throw new Error("canvas");
    return {
      file: new File([blob], `${file.name.replace(/\.[^.]+$/, "") || "anh"}.jpg`, { type: "image/jpeg" }),
      thumbnail: draw(image, THUMBNAIL_EDGE).toDataURL("image/jpeg", JPEG_QUALITY),
    };
  } catch {
    throw new AnswerImageError(isHeic(file) ? "heic" : "unreadable");
  }
}

function draw(image: HTMLImageElement, maxEdge: number): HTMLCanvasElement {
  const { width, height } = fitWithin(image.naturalWidth, image.naturalHeight, maxEdge);
  const canvas = document.createElement("canvas");
  canvas.width = width;
  canvas.height = height;
  const context = canvas.getContext("2d");
  if (!context) throw new Error("canvas");
  // JPEG không có nền trong suốt: phần trong suốt của PNG thành trắng thay vì đen
  context.fillStyle = "#fff";
  context.fillRect(0, 0, width, height);
  context.drawImage(image, 0, 0, width, height);
  return canvas;
}

function readAsDataUrl(file: File): Promise<string> {
  return new Promise((resolve, reject) => {
    const reader = new FileReader();
    reader.onload = () => resolve(String(reader.result));
    reader.onerror = () => reject(reader.error ?? new Error("read"));
    reader.readAsDataURL(file);
  });
}

function loadImage(url: string): Promise<HTMLImageElement> {
  return new Promise((resolve, reject) => {
    const image = new Image();
    image.onload = () => (image.naturalWidth > 0 ? resolve(image) : reject(new Error("empty")));
    image.onerror = () => reject(new Error("decode"));
    image.src = url;
  });
}
