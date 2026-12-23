import { render, screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import "../../i18n";
import { AnswerImageField } from "./AnswerImageField";
import type { AnswerImages } from "./useAnswerImages";

describe("AnswerImageField", () => {
  it("chỉ cho chọn ảnh từ máy, không mở thẳng camera", () => {
    const uploads = { pending: [], notice: null } as unknown as AnswerImages;
    const { container } = render(<AnswerImageField questionId="q1" images={[]} uploads={{ ...uploads, add: vi.fn() }} />);

    expect(screen.getByText("Chọn ảnh từ máy")).toBeInTheDocument();
    expect(screen.queryByText("Chụp ảnh")).not.toBeInTheDocument();
    expect(container.querySelectorAll('input[type="file"]')).toHaveLength(1);
    expect(container.querySelector("input[capture]")).toBeNull();
  });
});
