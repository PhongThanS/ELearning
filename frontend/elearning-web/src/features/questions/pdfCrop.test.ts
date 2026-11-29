import { cleanImageName, cropPixels, fallbackImageName, imageTargets, isUsableCrop, nextMissing, outputSize, selectionFromPoints } from "./pdfCrop";

describe("cắt hình từ PDF (D-50)", () => {
  it("vùng chọn đúng khi kéo ngược và kéo ra ngoài trang", () => {
    expect(selectionFromPoints({ x: 0.8, y: 0.6 }, { x: -0.2, y: 0.1 })).toEqual({ x: 0, y: 0.1, width: 0.8, height: 0.5 });
  });

  it("đổi tỉ lệ thành pixel không vượt mép trang, vùng quá nhỏ bị bỏ", () => {
    expect(cropPixels({ x: 0.5, y: 0.5, width: 0.5, height: 0.5 }, 2001, 2829)).toEqual({ x: 1001, y: 1415, width: 1000, height: 1414 });
    expect(isUsableCrop({ x: 0, y: 0, width: 19, height: 200 })).toBe(false);
    expect(isUsableCrop({ x: 0, y: 0, width: 20, height: 20 })).toBe(true);
  });

  it("thu ảnh rộng về 1200 px, không phóng to ảnh nhỏ", () => {
    expect(outputSize(1600, 800)).toEqual({ width: 1200, height: 600 });
    expect(outputSize(500, 300)).toEqual({ width: 500, height: 300 });
  });

  it("liệt kê hình file .md cần, bỏ trùng, ảnh đã tải lên và link ngoài", () => {
    const md = "@content:\n![a](hinh-p1-c1.png)\n![b](media:abc)\n![c](https://x/y.png)\n![d](HINH-P1-C1.png)\n![e](hinh-p2-c14.png \"bảng\")";
    expect(imageTargets(md)).toEqual([
      { target: "hinh-p1-c1.png", line: 2 },
      { target: "hinh-p2-c14.png", line: 6 },
    ]);
  });

  it("đặt tên ảnh hợp lệ và không trùng", () => {
    expect(cleanImageName("  Hinh (1).JPG ")).toBe("hinh-1.png");
    expect(cleanImageName("thu muc/do thi")).toBe("do-thi.png");
    expect(cleanImageName("   ")).toBeNull();
    expect(fallbackImageName(2, ["hinh-trang2-1.png"])).toBe("hinh-trang2-2.png");
  });

  it("chuyển sang hình còn thiếu kế tiếp, quay vòng và dừng khi đã đủ", () => {
    const targets = ["a", "b", "c"];
    expect(nextMissing(targets, new Set(["b"]), "a")).toBe("c");
    expect(nextMissing(targets, new Set(["c"]), "c")).toBe("a");
    expect(nextMissing(targets, new Set(targets), "a")).toBeNull();
  });
});
