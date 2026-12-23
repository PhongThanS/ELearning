import { useMemo, useState } from "react";
import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { questionSetsApi } from "../../services/api";
import { formatDateTime } from "../../utils/format";
import { SearchableSelect, type SearchableOption } from "./SearchableSelect";

/**
 * Chọn ngân hàng nhỏ (D-81): mỗi file .md đã đẩy là một ngân hàng nhỏ. Tìm trên server; tên có thể trùng (đẩy một file hai
 * lần) nên luôn kèm số câu và lúc đẩy.
 */
export function QuestionSetSelect({ id, value, onChange }: { id?: string; value: string; onChange: (id: string) => void }) {
  const { t } = useTranslation();
  const [keyword, setKeyword] = useState("");
  const [picked, setPicked] = useState<SearchableOption | null>(null);
  const sets = useQuery({
    queryKey: ["question-sets", keyword],
    queryFn: () => questionSetsApi.list({ keyword: keyword.trim() || undefined, page: 1, pageSize: 100 }),
    placeholderData: keepPreviousData,
  });
  const options = useMemo<SearchableOption[]>(() => {
    const items = (sets.data?.items ?? []).map((s) => ({
      value: s.id,
      label: s.name,
      // Có tên file để ô tìm kiếm không lọc mất kết quả server tìm theo tên file
      sublabel: [t("questionSets.detail", { count: s.questionCount, date: formatDateTime(s.createdAt) }), s.sourceFileName].filter(Boolean).join(", "),
    }));
    // Đang chọn một mục rồi gõ từ khóa khác: giữ tên mục đang chọn
    return picked && picked.value === value && !items.some((o) => o.value === value) ? [picked, ...items] : items;
  }, [sets.data, picked, value, t]);

  return (
    <SearchableSelect
      id={id}
      size="sm"
      value={value}
      onChange={(next) => {
        setPicked(options.find((o) => o.value === next) ?? null);
        onChange(next);
      }}
      options={options}
      emptyLabel={t("questionSets.any")}
      emptyValue=""
      placeholder={t("questionSets.any")}
      searchPlaceholder={t("questionSets.search")}
      loading={sets.isFetching}
      onSearch={setKeyword}
    />
  );
}
