import { strToU8, zipSync, type Zippable } from "fflate";
import { MAX_FILES, readGradingFiles, type GradingFilesProblem } from "./gradingFiles";

const GRADES = "# elearning-grading/1\n@exam: e1\n\n## K7M2Q9XD\n@score: 1.25\n";
const JPG = new Uint8Array([0xff, 0xd8, 0xff, 1, 2, 3]);

const zipOf = (files: Zippable, name = "ket-qua.zip") => new File([zipSync(files) as Uint8Array<ArrayBuffer>], name);
const text = (name: string, content: string) => new File([content], name);
const problemOf = async (files: File[]): Promise<GradingFilesProblem | "ok"> => {
  try {
    await readGradingFiles(files);
    return "ok";
  } catch (e) {
    return (e as { problem: GradingFilesProblem }).problem;
  }
};

/** Đổi 4 byte ở một vị trí của mỗi mục trong danh mục zip. */
function patchDirectory(zip: Uint8Array, offset: number, value: number): Uint8Array<ArrayBuffer> {
  const copy = new Uint8Array(zip);
  const view = new DataView(copy.buffer);
  for (let i = 0; i + 46 <= copy.length; i++) if (view.getUint32(i, true) === 0x02014b50) view.setUint32(i + offset, value, true);
  return copy;
}

describe("đọc file kết quả (D-95)", () => {
  it("AC-21: zip có cả anh/ và da-chua/ thì chỉ lấy ảnh đã chữa, bỏ file hệ thống và hình đề", async () => {
    const graded = new Uint8Array([0xff, 0xd8, 0xff, 9]);
    const result = await readGradingFiles([
      zipOf({
        "goi/cham-diem.md": strToU8(GRADES),
        "goi/de-bai.md": strToU8("# Đề"),
        "goi/HUONG-DAN.md": strToU8("# Hướng dẫn"),
        "goi/anh/K7M2Q9XD_t1.jpg": JPG,
        "goi/anh/K7M2Q9XD_t2.jpg": JPG,
        "goi/da-chua/K7M2Q9XD_t1.jpg": graded,
        "goi/hinh-de/Q1-1.png": JPG,
        "goi/ghi-chu.txt": strToU8("x"),
        "__MACOSX/goi/._cham-diem.md": strToU8("x"),
        "goi/.DS_Store": strToU8("x"),
      }),
    ]);
    expect(result.markdown).toEqual([{ name: "goi/cham-diem.md", content: GRADES }]);
    expect([...result.images.keys()]).toEqual(["goi/da-chua/K7M2Q9XD_t1.jpg"]);
    expect([...new Uint8Array(await result.images.get("goi/da-chua/K7M2Q9XD_t1.jpg")!.arrayBuffer())]).toEqual([...graded]);
    expect(result.ignored).toEqual(["goi/ghi-chu.txt"]);
    expect(result.maybeOriginals).toBe(false);
  });

  it("zip chỉ có anh/: vẫn lấy nhưng nhắc có thể là ảnh gốc", async () => {
    const result = await readGradingFiles([zipOf({ "cham-diem.md": strToU8(GRADES), "anh/K7M2Q9XD_t1.jpg": JPG })]);
    expect(result.images.size).toBe(1);
    expect(result.maybeOriginals).toBe(true);
  });

  it("nhiều file rời: gửi mọi file .md và ảnh, bỏ file lạ", async () => {
    const result = await readGradingFiles([text("diem.md", GRADES), text("nhan-xet.md", GRADES), new File([JPG], "K7M2Q9XD_t1.jpg"), text("a.pdf", "x")]);
    expect(result.markdown.map((m) => m.name)).toEqual(["diem.md", "nhan-xet.md"]);
    expect([...result.images.keys()]).toEqual(["K7M2Q9XD_t1.jpg"]);
    expect(result.ignored).toEqual(["a.pdf"]);
  });

  it("từ chối khi chọn sai hoặc file hỏng", async () => {
    const zip = zipOf({ "cham-diem.md": strToU8(GRADES) });
    expect(await problemOf([zip, text("a.md", GRADES)])).toBe("mixedZip");
    expect(await problemOf([zipOf({ "de-bai.md": strToU8("x"), "da-chua/K7M2Q9XD_t1.jpg": JPG })])).toBe("noMarkdown");
    expect(await problemOf([new File(["không phải zip"], "a.zip")])).toBe("badZip");
    expect(await problemOf([new File([new Uint8Array([0x23, 0xff, 0xfe])], "a.md")])).toBe("notUtf8");
    expect(await problemOf([text("a.md", "x".repeat(1024 * 1024 + 1))])).toBe("markdownTooLarge");
    expect(await problemOf(Array.from({ length: MAX_FILES + 1 }, (_, i) => text(`${i}.md`, "x")))).toBe("tooManyFiles");
  });

  it("zip có mật khẩu hoặc khai kích thước quá lớn: từ chối trước khi giải nén", async () => {
    const zip = zipSync({ "cham-diem.md": strToU8(GRADES), "da-chua/K7M2Q9XD_t1.jpg": JPG }, { level: 0 });
    expect(await problemOf([new File([patchDirectory(zip, 8, 0x0008_0001)], "a.zip")])).toBe("encrypted");
    expect(await problemOf([new File([patchDirectory(zip, 24, 200 * 1024 * 1024)], "a.zip")])).toBe("tooLarge");
  });
});
