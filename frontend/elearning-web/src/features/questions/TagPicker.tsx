import { useMemo } from "react";
import { SearchableSelect, type SearchableOption } from "../../components/common/SearchableSelect";
import type { Category } from "../../types/api";
import "./tagChips.css";

/** Giới hạn khớp backend (Question.MaxTags / MaxTagLength). */
export const MAX_TAGS = 10;
export const MAX_TAG_LENGTH = 50;

/** Chuẩn hóa như backend: bỏ khoảng trắng thừa, chữ thường. */
export function normalizeTag(tag: string): string {
  return tag.normalize("NFC").trim().split(/\s+/).filter(Boolean).join(" ").toLowerCase();
}

/**
 * Lựa chọn tag: tên các chuyên đề (gắn thêm chuyên đề phụ cho câu hỏi) và các tag đã dùng ở câu khác.
 * Bỏ tag đã chọn và tên dài quá giới hạn.
 */
export function tagOptions(categories: Category[], usedTags: string[], selected: string[]): SearchableOption[] {
  const taken = new Set(selected);
  const seen = new Set<string>();
  const result: SearchableOption[] = [];
  for (const c of categories) {
    const tag = normalizeTag(c.name);
    if (!tag || tag.length > MAX_TAG_LENGTH || taken.has(tag) || seen.has(tag)) continue;
    seen.add(tag);
    result.push({ value: tag, label: c.name, code: c.code, sublabel: "Chuyên đề" });
  }
  for (const used of usedTags) {
    const tag = normalizeTag(used);
    if (!tag || taken.has(tag) || seen.has(tag)) continue;
    seen.add(tag);
    result.push({ value: tag, label: tag, sublabel: "Tag đã dùng" });
  }
  return result;
}

/** Ô chọn tag: chọn chuyên đề (hoặc tag đã dùng) để thêm, bấm × trên tag để bỏ. */
export function TagPicker({
  id,
  value,
  onChange,
  categories,
  usedTags,
  isInvalid,
}: {
  id?: string;
  value: string[];
  onChange: (tags: string[]) => void;
  categories: Category[];
  usedTags: string[];
  isInvalid?: boolean;
}) {
  const options = useMemo(() => tagOptions(categories, usedTags, value), [categories, usedTags, value]);
  const full = value.length >= MAX_TAGS;
  return (
    <div>
      {value.length > 0 && (
        <div className="tag-chips mb-2" style={{ maxWidth: "none", minWidth: 0 }}>
          {value.map((tag) => (
            <TagChip key={tag} tag={tag} onRemove={() => onChange(value.filter((t) => t !== tag))} />
          ))}
        </div>
      )}
      <SearchableSelect
        id={id}
        value=""
        isInvalid={isInvalid}
        disabled={full}
        clearable={false}
        onChange={(val) => {
          const tag = normalizeTag(val);
          if (tag && !value.includes(tag) && !full) onChange([...value, tag]);
        }}
        options={options}
        placeholder={full ? `Đã đủ ${MAX_TAGS} tag` : "Chọn chuyên đề để thêm tag..."}
        searchPlaceholder="Nhập mã hoặc tên chuyên đề..."
      />
    </div>
  );
}

/** Một tag dạng pill: bấm chữ để lọc, × để bỏ (khi có quyền sửa). */
export function TagChip({ tag, onClick, onRemove, removeLabel, disabled }: {
  tag: string;
  onClick?: () => void;
  onRemove?: () => void;
  removeLabel?: string;
  disabled?: boolean;
}) {
  return (
    <span className={`tag-chip${onRemove ? " is-removable" : ""}`} title={tag}>
      {onClick ? (
        <button type="button" className="tag-chip__label" title={`Lọc câu có tag "${tag}"`} onClick={onClick}>
          {tag}
        </button>
      ) : (
        <span className="tag-chip__label">{tag}</span>
      )}
      {onRemove && (
        <button type="button" className="tag-chip__remove" aria-label={removeLabel ?? `Bỏ tag ${tag}`} disabled={disabled} onClick={onRemove}>
          <i className="bi bi-x" aria-hidden="true" />
        </button>
      )}
    </span>
  );
}

/** Tag trên một dòng danh sách: các pill + nút "+ Tag" gọn (ô select thật nằm trong suốt bên trên). */
export function TagCell({ tags, options, editable, busy, label, onChange, onFilter }: {
  tags: string[];
  options: SearchableOption[];
  editable: boolean;
  busy?: boolean;
  /** Mô tả dòng cho trình đọc màn hình, ví dụ "câu Q000123". */
  label: string;
  onChange: (tags: string[]) => void;
  onFilter: (tag: string) => void;
}) {
  if (!editable && tags.length === 0) return <span className="text-secondary">—</span>;
  const full = tags.length >= MAX_TAGS;
  return (
    <div className={`tag-chips${busy ? " tag-busy" : ""}`}>
      {tags.map((tag) => (
        <TagChip
          key={tag}
          tag={tag}
          onClick={() => onFilter(tag)}
          onRemove={editable ? () => onChange(tags.filter((t) => t !== tag)) : undefined}
          removeLabel={`Bỏ tag ${tag} của ${label}`}
          disabled={busy}
        />
      ))}
      {editable && (
        <span className={`tag-add${full || busy ? " is-disabled" : ""}`} title={full ? `Đã đủ ${MAX_TAGS} tag` : "Thêm tag"}>
          <i className="bi bi-plus-lg" aria-hidden="true" />
          {tags.length === 0 && <span>Thêm tag</span>}
          <select
            aria-label={`Thêm tag cho ${label}`}
            value=""
            disabled={full || busy}
            onChange={(e) => e.target.value && onChange([...tags, e.target.value])}
          >
            <option value="">— Chọn tag —</option>
            {options.map((o) => (
              <option key={o.value} value={o.value}>{o.code ? `${o.label} (${o.code})` : o.label}</option>
            ))}
          </select>
        </span>
      )}
    </div>
  );
}
