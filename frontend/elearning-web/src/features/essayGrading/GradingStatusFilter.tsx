import { Button, ButtonGroup } from "react-bootstrap";
import type { GradingStatus } from "../../types/api";

const FILTERS: [GradingStatus, string][] = [
  ["PENDING", "Chờ chấm"],
  ["GRADED", "Đã chấm"],
  ["ALL", "Tất cả"],
];

export function GradingStatusFilter({ value, onChange, className = "mb-3" }: { value: GradingStatus; onChange: (value: GradingStatus) => void; className?: string }) {
  return (
    <ButtonGroup size="sm" className={className} aria-label="Lọc bài chấm tay">
      {FILTERS.map(([status, label]) => (
        <Button key={status} variant={value === status ? "primary" : "outline-primary"} aria-pressed={value === status} onClick={() => onChange(status)}>
          {label}
        </Button>
      ))}
    </ButtonGroup>
  );
}
