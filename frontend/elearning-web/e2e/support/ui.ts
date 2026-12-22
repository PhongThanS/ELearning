import { expect, type Page } from "@playwright/test";

export async function loginUi(page: Page, userName: string, password: string): Promise<void> {
  await page.goto("/login");
  await page.getByLabel("Tên đăng nhập hoặc email").fill(userName);
  await page.getByLabel("Mật khẩu").fill(password);
  await page.getByRole("button", { name: "Đăng nhập" }).click();
  await expect(page).not.toHaveURL(/\/login/);
}

/** Huy hiệu trạng thái lưu trên thanh đầu của player. */
export function saveStatus(page: Page) {
  return page.locator("header").getByText(/^(Đã lưu|Đang lưu…|Chưa lưu — đang thử lại)$/);
}

/** Chọn một phương án như học viên: bấm vào khung chữ của phương án (nhãn phủ lên ô chọn), rồi kiểm tra ô đã được chọn. */
export async function chooseAnswer(page: Page, role: "radio" | "checkbox", name: RegExp): Promise<void> {
  const input = page.getByRole(role, { name });
  await expect(input).not.toBeChecked();
  await page.locator("label").filter({ hasText: name }).click();
  await expect(input).toBeChecked();
}

export async function nextQuestion(page: Page): Promise<void> {
  await page.getByRole("button", { name: "Câu sau →" }).click();
}

/** Điểm lớn ở đầu trang kết quả, VD "5 / 5 điểm" (trang còn dòng "Điểm phần tự động chấm" nên không tìm theo chữ trên cả trang). */
export function resultScore(page: Page) {
  return page.locator(".result-summary-score .result-score-value");
}

export async function gotoQuestion(page: Page, order: number): Promise<void> {
  await page.getByRole("listitem", { name: new RegExp(`^Câu ${order},`) }).first().click();
}
