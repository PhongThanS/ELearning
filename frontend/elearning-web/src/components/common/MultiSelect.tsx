import { useState } from "react";
import { Badge, Dropdown, Form } from "react-bootstrap";
import { normalizeVietnamese, type SearchableOption } from "./SearchableSelect";

/** Dropdown chọn nhiều mục bằng ô đánh dấu, có tìm kiếm. Không chọn gì = không lọc (hiện placeholder). */
export function MultiSelect({
  id,
  value,
  onChange,
  options,
  placeholder,
  searchPlaceholder,
  disabled = false,
}: {
  id: string;
  value: string[];
  onChange: (value: string[]) => void;
  options: SearchableOption[];
  placeholder: string;
  /** Có thì hiện ô tìm kiếm theo mã hoặc tên. */
  searchPlaceholder?: string;
  disabled?: boolean;
}) {
  const [search, setSearch] = useState("");
  const query = normalizeVietnamese(search);
  const shown = query ? options.filter((o) => normalizeVietnamese(`${o.code ?? ""} ${o.label}`).includes(query)) : options;
  const picked = options.filter((o) => value.includes(o.value));
  const toggle = (v: string) => onChange(value.includes(v) ? value.filter((x) => x !== v) : [...value, v]);

  return (
    <>
      <Dropdown autoClose="outside" onToggle={(open) => !open && setSearch("")}>
        <Dropdown.Toggle
          id={id}
          size="sm"
          variant="outline-secondary"
          disabled={disabled}
          className="w-100 d-flex align-items-center justify-content-between bg-white text-start"
        >
          <span className="text-truncate me-2 text-body">{picked.length === 0 ? placeholder : `Đã chọn ${picked.length}`}</span>
        </Dropdown.Toggle>
        <Dropdown.Menu className="w-100 shadow" style={{ maxHeight: 300, overflowY: "auto", minWidth: 280 }}>
          {searchPlaceholder && (
            <div className="px-2 pb-2">
              <Form.Control size="sm" aria-label={searchPlaceholder} placeholder={searchPlaceholder} value={search} onChange={(e) => setSearch(e.target.value)} />
            </div>
          )}
          {shown.map((o) => (
            <Dropdown.Item as="div" key={o.value} className="d-flex align-items-start gap-2 small text-wrap" onClick={() => toggle(o.value)}>
              <Form.Check
                type="checkbox"
                aria-label={o.label}
                checked={value.includes(o.value)}
                onChange={() => toggle(o.value)}
                onClick={(e) => e.stopPropagation()}
              />
              {o.code && <Badge bg="light" text="dark" className="border font-monospace">{o.code}</Badge>}
              <span>{o.label}</span>
            </Dropdown.Item>
          ))}
          {shown.length === 0 && <div className="px-3 py-2 small text-secondary">Không có kết quả.</div>}
        </Dropdown.Menu>
      </Dropdown>
      {picked.length > 0 && (
        <div className="d-flex flex-wrap gap-1 mt-1">
          {picked.map((o) => (
            <button
              type="button"
              key={o.value}
              className="badge rounded-pill text-bg-primary border-0 d-inline-flex align-items-center gap-1"
              aria-label={`Bỏ chọn ${o.label}`}
              disabled={disabled}
              onClick={() => toggle(o.value)}
            >
              {o.label}
              <i className="bi bi-x" aria-hidden="true" />
            </button>
          ))}
        </div>
      )}
    </>
  );
}
