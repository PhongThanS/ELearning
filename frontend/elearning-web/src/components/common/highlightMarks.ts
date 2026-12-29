/** Hai ký tự vùng dùng riêng của Unicode bao quanh chữ cần tô nổi: không có trong nội dung thật và Markdown coi như chữ thường. */
const OPEN = "\uE000";
const CLOSE = "\uE001";
const MARKED = new RegExp(`${OPEN}([^${OPEN}${CLOSE}]*)${CLOSE}`);

export interface TextPart {
  text: string;
  marked: boolean;
}

/** Đánh dấu các ký tự ở vị trí cho trước (chỉ số UTF-16), để `MarkdownView marks` tô nổi. */
export function markText(text: string, positions: ReadonlySet<number>): string {
  let result = "";
  for (let i = 0; i < text.length; i++) {
    result += positions.has(i) ? `${OPEN}${text[i]}${CLOSE}` : text[i];
  }
  return result;
}

export function splitMarks(text: string): TextPart[] {
  return text
    .split(MARKED)
    .map((part, i) => ({ text: part, marked: i % 2 === 1 }))
    .filter((part) => part.text !== "");
}

/** Phần của cây HTML (hast) mà plugin cần. */
interface HtmlNode {
  type: string;
  value?: string;
  tagName?: string;
  properties?: Record<string, unknown>;
  children?: HtmlNode[];
}

function highlight(node: HtmlNode): void {
  node.children = node.children?.flatMap((child): HtmlNode[] => {
    if (child.type !== "text" || !child.value?.includes(OPEN)) {
      highlight(child);
      return [child];
    }
    return splitMarks(child.value).map((part) =>
      part.marked
        ? { type: "element", tagName: "mark", properties: { className: ["p-0"] }, children: [{ type: "text", value: part.text }] }
        : { type: "text", value: part.text },
    );
  });
}

/** Đổi chữ đã đánh dấu thành thẻ `<mark>` sau khi Markdown đã thành cây HTML, nên không cần nhận HTML thô. */
export const rehypeHighlightMarks = () => (tree: unknown) => highlight(tree as HtmlNode);
