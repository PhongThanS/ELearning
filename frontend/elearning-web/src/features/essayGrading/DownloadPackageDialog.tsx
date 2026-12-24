import { useState } from "react";
import { Alert, Button, Form, Modal } from "react-bootstrap";
import { useTranslation } from "react-i18next";
import { useMutation, useQuery } from "@tanstack/react-query";
import { ErrorAlert, Loading } from "../../components/common/Feedback";
import { useToast } from "../../components/common/toast";
import { toApiError } from "../../services/apiClient";
import { essayPackageApi, type PackageStatus } from "../../services/essayPackageApi";
import { formatNumber } from "../../utils/format";

const STATUSES: PackageStatus[] = ["PENDING", "ALL"];

/** Tải ảnh bài làm kèm đề bài, thang điểm và file điểm mẫu để chữa ngoài hệ thống (D-95). Nơi gọi chỉ vẽ khi mở. */
export function DownloadPackageDialog({ examId, onHide }: { examId: string; onHide: () => void }) {
  const { t } = useTranslation();
  const toast = useToast();
  const [status, setStatus] = useState<PackageStatus>("PENDING");
  const [downloaded, setDownloaded] = useState<string[]>([]);
  const summary = useQuery({
    queryKey: ["essay-grading", examId, "package", status],
    queryFn: () => essayPackageApi.summary(examId, status),
    staleTime: 0,
  });
  const data = summary.data;

  const download = useMutation({
    mutationFn: (part: number) => essayPackageApi.download(examId, status, part),
    onSuccess: (_, part) => setDownloaded((done) => [...done, `${status}-${part}`]),
    onError: (e) => {
      // Response dạng blob nên không đọc được mã lỗi của API: báo câu chung và hỏi lại số bài
      const error = toApiError(e);
      toast.error(error.code.startsWith("HTTP_") ? t("essayPackage.downloadFailed") : error);
      void summary.refetch();
    },
  });

  const copyGuide = async (guide: string) => {
    try {
      await navigator.clipboard.writeText(guide);
      toast.success(t("essayPackage.guideCopied"));
    } catch {
      toast.info(t("essayPackage.guideCopyBlocked"));
    }
  };

  const parts = Array.from({ length: Math.max(1, data?.partCount ?? 1) }, (_, i) => i + 1);

  return (
    <Modal show onHide={onHide} centered>
      <Modal.Header closeButton>
        <Modal.Title as="h2" className="h5">{t("essayPackage.downloadTitle")}</Modal.Title>
      </Modal.Header>
      <Modal.Body>
        <p className="small text-secondary">{t("essayPackage.downloadIntro")}</p>
        <fieldset className="mb-3">
          <legend className="visually-hidden">{t("essayPackage.filter")}</legend>
          {STATUSES.map((s) => (
            <Form.Check
              key={s}
              inline
              type="radio"
              name="package-status"
              id={`package-status-${s}`}
              label={t(`essayPackage.filter${s}`)}
              checked={status === s}
              disabled={download.isPending}
              onChange={() => setStatus(s)}
            />
          ))}
        </fieldset>
        {summary.error ? (
          <ErrorAlert error={summary.error} onRetry={() => void summary.refetch()} />
        ) : !data ? (
          <Loading />
        ) : (
          <>
            <p className="fw-semibold">
              {data.itemCount === 0
                ? t("essayPackage.nothing")
                : t("essayPackage.summary", { items: data.itemCount, images: data.imageCount, size: formatMegabytes(data.imageBytes) })}
            </p>
            {data.questionsWithoutAnswerCount > 0 && (
              <Alert variant="warning" className="py-2 small">
                {t("essayPackage.missingExplanation", { value: data.questionsWithoutAnswerCount })}
              </Alert>
            )}
            <div className="d-flex flex-wrap gap-2 mb-3">
              {parts.map((part) => {
                const done = downloaded.includes(`${status}-${part}`);
                const running = download.isPending && download.variables === part;
                return (
                  <Button key={part} variant={done ? "outline-success" : "primary"} disabled={data.itemCount === 0 || download.isPending} onClick={() => download.mutate(part)}>
                    <i className={`bi ${done ? "bi-check2" : "bi-download"} me-1`} aria-hidden="true" />
                    {running
                      ? t("essayPackage.downloading")
                      : parts.length > 1
                        ? t("essayPackage.downloadPart", { part, total: parts.length })
                        : t("essayPackage.download")}
                  </Button>
                );
              })}
            </div>
          </>
        )}
        <Alert variant="light" className="border py-2 small mb-0">{t("essayPackage.privacy")}</Alert>
      </Modal.Body>
      <Modal.Footer>
        {data?.guide && (
          <Button variant="outline-secondary" className="me-auto" onClick={() => void copyGuide(data.guide)}>
            <i className="bi bi-clipboard me-1" aria-hidden="true" />
            {t("essayPackage.copyGuide")}
          </Button>
        )}
        <Button variant="secondary" onClick={onHide}>{t("common.close")}</Button>
      </Modal.Footer>
    </Modal>
  );
}

function formatMegabytes(bytes: number): string {
  return `${formatNumber(Math.max(0.1, Math.round((bytes / 1024 / 1024) * 10) / 10))} MB`;
}
