import { useState } from "react";
import { Dropdown, Form } from "react-bootstrap";
import { useTranslation } from "react-i18next";
import { useQuery } from "@tanstack/react-query";
import { ErrorAlert, Loading } from "../../components/common/Feedback";
import { classesApi } from "../../services/api";
import type { AccessMode } from "../../types/api";

export interface AudienceClass {
  id: string;
  code: string;
}

/**
 * Một ô chọn "Người được thi" khi tạo đề: mọi học viên, hoặc tick các lớp (chỉ người được gán). Lớp được lưu sau khi đề
 * được tạo.
 */
export function AudiencePicker({
  accessMode,
  classes: selected,
  onChange,
}: {
  accessMode: AccessMode;
  classes: AudienceClass[];
  onChange: (accessMode: AccessMode, classes: AudienceClass[]) => void;
}) {
  const { t } = useTranslation();
  const [keyword, setKeyword] = useState("");
  const query = useQuery({
    queryKey: ["classes", "picker", keyword],
    queryFn: () => classesApi.list({ keyword, pageSize: 100, isActive: true }),
  });
  const items = query.data?.items ?? [];
  const isPublic = accessMode === "PUBLIC";
  const summary = isPublic
    ? t("enums.accessMode.PUBLIC")
    : selected.length === 0
      ? t("enums.accessMode.ASSIGNED")
      : selected.length <= 3
        ? selected.map((c) => c.code).join(", ")
        : `${selected.length} lớp`;

  return (
    <Form.Group>
      <Form.Label htmlFor="exam-audience">Người được thi</Form.Label>
      <Dropdown autoClose="outside">
        <Dropdown.Toggle as="button" type="button" id="exam-audience" bsPrefix="form-select" className="text-start text-truncate">
          {summary}
        </Dropdown.Toggle>
        <Dropdown.Menu className="w-100 px-3 py-2">
          <Form.Check id="exam-audience-public" label={t("enums.accessMode.PUBLIC")} checked={isPublic}
            onChange={(e) => onChange(e.target.checked ? "PUBLIC" : "ASSIGNED", [])} />
          <Dropdown.Divider />
          <Form.Control size="sm" className="mb-2" aria-label="Tìm lớp" placeholder="Tìm lớp (mã hoặc tên)…" value={keyword}
            // Enter trong ô tìm không được gửi form tạo đề
            onKeyDown={(e) => e.key === "Enter" && e.preventDefault()}
            onChange={(e) => setKeyword(e.target.value)} />
          {query.error && <ErrorAlert error={query.error} />}
          {query.isLoading && <Loading />}
          {query.data && items.length === 0 && <div className="small text-secondary">Không tìm thấy lớp.</div>}
          <div className="overflow-auto" style={{ maxHeight: 200 }}>
            {items.map((c) => (
              <Form.Check key={c.id} id={`exam-class-${c.id}`} label={`${c.code} — ${c.name}`} checked={selected.some((s) => s.id === c.id)}
                onChange={(e) =>
                  onChange("ASSIGNED", e.target.checked ? [...selected, { id: c.id, code: c.code }] : selected.filter((s) => s.id !== c.id))} />
            ))}
          </div>
        </Dropdown.Menu>
      </Dropdown>
    </Form.Group>
  );
}
