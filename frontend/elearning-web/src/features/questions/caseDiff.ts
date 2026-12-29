import { markText } from "../../components/common/highlightMarks";

/** Phần của câu hỏi hiển thị chữ có thể khác hoa thường. */
export interface CaseText {
  content: string;
  options: readonly string[];
}

/**
 * Những đoạn không so: công thức, mã nguồn, ảnh, địa chỉ link, ký tự thoát, thẻ HTML. Trong công thức `$A$` và `$a$` đã là
 * hai câu khác nhau nên hai câu "chỉ khác hoa thường" luôn có công thức giống nhau.
 */
const NOT_TEXT =
  /```[\s\S]*?```|`[^`]*`|\\\([\s\S]*?\\\)|\\\[[\s\S]*?\\\]|\\[\s\S]|\$\$[\s\S]*?\$\$|\$(?:\\[\s\S]|[^$\\])+\$|!\[[^\]]*\]\([^)]*\)|\]\([^)]*\)|(?:https?:\/\/|www\.)\S+|&#?\w+;|<\/?[a-z][^<>]*>/gi;

/** Nhãn "Câu 12:" ở đầu đề không tính là khác nhau. */
const LABEL = /^[\s*]*(?:câu|bài)\s*\d+\s*[.:)]/iu;

const blank = (match: string) => " ".repeat(match.length);

interface Letter {
  char: string;
  index: number;
}

function letters(text: string): Letter[] {
  const plain = text.replace(NOT_TEXT, blank).replace(LABEL, blank);
  return [...plain.matchAll(/\p{L}/gu)].map((m) => ({ char: m[0], index: m.index }));
}

/** Hai bên chỉ khác khoảng trắng, dấu câu và hoa thường nên khớp từng chữ cái, tính từ cuối lên (đầu đề có thể thừa nhãn). */
function markPair(left: string, right: string): [string, string] {
  const a = letters(left);
  const b = letters(right);
  const inLeft = new Set<number>();
  const inRight = new Set<number>();
  for (let i = a.length - 1, j = b.length - 1; i >= 0 && j >= 0; i--, j--) {
    const x = a[i]!;
    const y = b[j]!;
    if (x.char === y.char) continue;
    if (x.char.toLowerCase() !== y.char.toLowerCase()) break;
    inLeft.add(x.index);
    inRight.add(y.index);
  }
  return [markText(left, inLeft), markText(right, inRight)];
}

/** Phương án ở hai câu có thể khác thứ tự: ghép cặp giống hệt trước, rồi giống khi bỏ qua hoa thường. */
function matchOptions(left: readonly string[], right: readonly string[]): Map<number, number> {
  const pairs = new Map<number, number>();
  const used = new Set<number>();
  const compact = (s: string) => s.replace(/\s+/g, " ").trim();
  const keys = [compact, (s: string) => compact(s).toLowerCase(), (s: string) => letters(s).map((l) => l.char.toLowerCase()).join("")];
  for (const key of keys) {
    left.forEach((text, i) => {
      if (pairs.has(i)) return;
      const j = right.findIndex((other, k) => !used.has(k) && key(other) === key(text));
      if (j >= 0) {
        pairs.set(i, j);
        used.add(j);
      }
    });
  }
  return pairs;
}

const normalize = (q: CaseText): CaseText => ({ content: q.content.normalize("NFC"), options: q.options.map((o) => o.normalize("NFC")) });

/** Đánh dấu các chữ khác hoa thường giữa hai câu của cặp CASE_ONLY; hiện bằng `MarkdownView marks`. */
export function markCaseDifferences(leftQuestion: CaseText, rightQuestion: CaseText): { left: CaseText; right: CaseText } {
  const left = normalize(leftQuestion);
  const right = normalize(rightQuestion);
  const [leftContent, rightContent] = markPair(left.content, right.content);
  const leftOptions = [...left.options];
  const rightOptions = [...right.options];
  for (const [i, j] of matchOptions(left.options, right.options)) {
    [leftOptions[i], rightOptions[j]] = markPair(left.options[i]!, right.options[j]!);
  }
  return { left: { content: leftContent, options: leftOptions }, right: { content: rightContent, options: rightOptions } };
}
