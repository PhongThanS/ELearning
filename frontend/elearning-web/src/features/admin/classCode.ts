/**
 * Mã lớp suy từ tên khi tạo nhanh trong popup Chỉnh sửa lớp: bỏ dấu, khoảng trắng thành "-", bỏ ký tự server không nhận
 * (server chỉ nhận chữ, số và . _ -, dài 2 đến 50). Trả null khi không còn đủ 2 chữ hoặc số.
 */
export function classCodeFromName(name: string): string | null {
  const code = name
    .trim()
    .normalize("NFD")
    .replace(/[̀-ͯ]/g, "")
    .replace(/đ/g, "d")
    .replace(/Đ/g, "D")
    .replace(/\s+/g, "-")
    .replace(/[^A-Za-z0-9._-]/g, "")
    .slice(0, 50);
  return (code.match(/[A-Za-z0-9]/g)?.length ?? 0) >= 2 ? code : null;
}
