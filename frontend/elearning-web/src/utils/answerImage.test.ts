import { AnswerImageError, fitWithin, isHeic, isImageFile, prepareAnswerImage } from "./answerImage";

describe("chuẩn bị ảnh bài làm (D-80)", () => {
  it.each([
    [4000, 3000, 2000, 1500],
    [3000, 4000, 1500, 2000],
    [2000, 1000, 2000, 1000],
    [800, 600, 800, 600],
    [9000, 1, 2000, 1],
  ])("thu %i×%i còn %i×%i", (w, h, width, height) => {
    expect(fitWithin(w, h)).toEqual({ width, height });
  });

  it("nhận ra HEIC cả khi trình duyệt không điền loại file", () => {
    expect(isHeic({ name: "IMG_01.HEIC", type: "" })).toBe(true);
    expect(isHeic({ name: "a", type: "image/heif" })).toBe(true);
    expect(isHeic({ name: "a.jpg", type: "image/jpeg" })).toBe(false);
    expect(isImageFile({ name: "IMG_01.heic", type: "" })).toBe(true);
    expect(isImageFile({ name: "bai.pdf", type: "application/pdf" })).toBe(false);
  });

  describe("đọc ảnh", () => {
    let sources: string[];
    let decodable: boolean;

    beforeEach(() => {
      sources = [];
      decodable = true;
      class FakeImage {
        naturalWidth = 4000;
        naturalHeight = 3000;
        onload: () => void = () => {};
        onerror: () => void = () => {};
        set src(url: string) {
          sources.push(url);
          queueMicrotask(() => (decodable ? this.onload() : this.onerror()));
        }
      }
      vi.stubGlobal("Image", FakeImage);
      vi.spyOn(HTMLCanvasElement.prototype, "getContext").mockReturnValue({ fillRect: vi.fn(), drawImage: vi.fn() } as never);
      vi.spyOn(HTMLCanvasElement.prototype, "toBlob").mockImplementation((done) => done(new Blob(["x"])));
      vi.spyOn(HTMLCanvasElement.prototype, "toDataURL").mockReturnValue("data:image/jpeg;base64,eA==");
    });

    afterEach(() => {
      vi.unstubAllGlobals();
      vi.restoreAllMocks();
    });

    // Bug: dùng blob: nên CSP của Nginx chặn, mọi ảnh đều báo không đọc được
    it("chỉ dùng địa chỉ data: vì CSP của server chặn blob:", async () => {
      const prepared = await prepareAnswerImage(new File(["x"], "trang.png", { type: "image/png" }));
      expect(sources).toHaveLength(1);
      expect(sources[0]).toMatch(/^data:image\/png;base64,/);
      expect(prepared.thumbnail).toMatch(/^data:/);
      expect(prepared.file.name).toBe("trang.jpg");
      expect(prepared.file.type).toBe("image/jpeg");
    });

    it("không giải mã được thì báo đúng lý do", async () => {
      decodable = false;
      await expect(prepareAnswerImage(new File(["x"], "a.heic"))).rejects.toEqual(new AnswerImageError("heic"));
      await expect(prepareAnswerImage(new File(["x"], "a.jpg", { type: "image/jpeg" }))).rejects.toMatchObject({ problem: "unreadable" });
    });
  });
});
