import { useState } from "react";
import { Accordion, Alert, Badge, Button, Card, Col, Form, Row, Spinner } from "react-bootstrap";
import { useTranslation } from "react-i18next";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { PageHeader } from "../../components/common/DataTable";
import { ConfirmDialog, ErrorAlert, Loading } from "../../components/common/Feedback";
import { useToast } from "../../components/common/toast";
import { zoomSettingApi } from "../../services/api";
import { describeError } from "../../utils/errors";
import type { ZoomSetting } from "../../types/api";

const QUERY_KEY = ["zoom-setting"];

/** Kết nối ứng dụng Zoom do quản trị viên tự nhập, kèm hướng dẫn sử dụng (D-110). */
export function ZoomSettingsPage() {
  const { t } = useTranslation();
  const query = useQuery({ queryKey: QUERY_KEY, queryFn: zoomSettingApi.get });

  return (
    <>
      <PageHeader title={t("zoomSettings.title")} />
      {query.isLoading && <Loading />}
      {query.error && <ErrorAlert error={query.error} onRetry={() => void query.refetch()} />}
      <Row className="g-3">
        {query.data && (
          <Col xl={5}>
            {/* key: mã đổi (lưu / gỡ) thì form nạp lại từ dữ liệu mới */}
            <ConnectionCard key={query.data.updatedAt ?? "none"} setting={query.data} />
          </Col>
        )}
        <Col xl={7}>
          <Guide />
        </Col>
      </Row>
    </>
  );
}

function StatusBadge({ setting }: { setting: ZoomSetting }) {
  const { t } = useTranslation();
  if (setting.secretUnreadable) return <Badge bg="danger">{t("zoomSettings.unreadableBadge")}</Badge>;
  return setting.connected ? <Badge bg="success">{t("zoomSettings.saved")}</Badge> : <Badge bg="secondary">{t("zoomSettings.none")}</Badge>;
}

function ConnectionCard({ setting }: { setting: ZoomSetting }) {
  const { t } = useTranslation();
  const toast = useToast();
  const queryClient = useQueryClient();
  const [clientId, setClientId] = useState(setting.clientId ?? "");
  const [clientSecret, setClientSecret] = useState("");
  const [confirmRemove, setConfirmRemove] = useState(false);

  const check = useMutation({ mutationKey: ["zoom-check"], mutationFn: zoomSettingApi.check });
  const apply = (saved: ZoomSetting) => {
    queryClient.setQueryData(QUERY_KEY, saved);
    void queryClient.invalidateQueries({ queryKey: ["live-room"] });
  };
  const save = useMutation({
    mutationFn: async () => {
      const saved = await zoomSettingApi.set({ clientId: clientId.trim(), clientSecret: clientSecret.trim() });
      // Lưu xong kiểm tra luôn để người dùng biết ngay mã có đúng không; kiểm tra lỗi không làm mất mã vừa lưu
      const result = await zoomSettingApi.check().catch(() => null);
      return { saved, result: result?.result ?? "UNREACHABLE" };
    },
    onSuccess: ({ saved, result }) => {
      apply(saved);
      if (result === "VALID") toast.success(t("zoomSettings.savedValid"));
      else if (result === "INVALID") toast.error(t("zoomSettings.savedInvalid"));
      else toast.info(t("zoomSettings.savedUnchecked"));
    },
  });
  const remove = useMutation({
    mutationFn: zoomSettingApi.remove,
    onSuccess: (saved) => {
      setConfirmRemove(false);
      apply(saved);
      toast.success(t("zoomSettings.removed"));
    },
    onError: (e) => {
      setConfirmRemove(false);
      toast.error(e);
    },
  });
  const pending = save.isPending || remove.isPending;
  const ownCodes = setting.updatedAt !== null;
  // Đã lưu mã thì được bỏ trống Client Secret để giữ mã cũ, miễn là Client ID không đổi
  const canKeepSecret = ownCodes && setting.connected && clientId.trim() === setting.clientId;

  return (
    <Card>
      <Card.Body>
        <div className="d-flex align-items-center justify-content-between gap-2 mb-3">
          <h2 className="h5 mb-0">{t("zoomSettings.connection")}</h2>
          <StatusBadge setting={setting} />
        </div>
        {setting.secretUnreadable && <Alert variant="danger">{t("zoomSettings.unreadable")}</Alert>}
        {setting.fromServer && <Alert variant="info">{t("zoomSettings.fromServer")}</Alert>}
        {save.error && <Alert variant="danger">{describeError(save.error)}</Alert>}
        <Form
          onSubmit={(e) => {
            e.preventDefault();
            check.reset();
            save.mutate();
          }}
        >
          <Form.Group className="mb-3" controlId="zoom-client-id">
            <Form.Label>Client ID</Form.Label>
            <Form.Control value={clientId} onChange={(e) => setClientId(e.target.value)} autoComplete="off" spellCheck={false} maxLength={200} />
          </Form.Group>
          <Form.Group className="mb-3" controlId="zoom-client-secret">
            <Form.Label>Client Secret</Form.Label>
            <Form.Control
              type="password"
              value={clientSecret}
              onChange={(e) => setClientSecret(e.target.value)}
              autoComplete="new-password"
              maxLength={200}
              placeholder={canKeepSecret ? t("zoomSettings.secretKept") : ""}
            />
            <Form.Text>{t("zoomSettings.secretHint")}</Form.Text>
          </Form.Group>
          <div className="d-flex flex-wrap gap-2">
            <Button type="submit" disabled={pending || clientId.trim() === "" || (clientSecret.trim() === "" && !canKeepSecret)}>
              {save.isPending && <Spinner size="sm" animation="border" className="me-2" />}
              {t("zoomSettings.save")}
            </Button>
            {setting.connected && (
              <Button variant="outline-primary" disabled={pending || check.isPending} onClick={() => check.mutate()}>
                {check.isPending && <Spinner size="sm" animation="border" className="me-2" />}
                {t("zoomSettings.check")}
              </Button>
            )}
            {ownCodes && (
              <Button variant="outline-danger" className="ms-auto" disabled={pending} onClick={() => setConfirmRemove(true)}>
                {t("zoomSettings.remove")}
              </Button>
            )}
          </div>
        </Form>
        {check.error && <Alert variant="danger" className="mt-3 mb-0">{describeError(check.error)}</Alert>}
        {check.data && (
          <Alert variant={check.data.result === "VALID" ? "success" : check.data.result === "INVALID" ? "danger" : "warning"} className="mt-3 mb-0">
            {t(`zoomSettings.check${check.data.result}`)}
          </Alert>
        )}
      </Card.Body>
      <ConfirmDialog
        show={confirmRemove}
        title={t("zoomSettings.remove")}
        body={t("zoomSettings.removeConfirm")}
        onCancel={() => setConfirmRemove(false)}
        onConfirm={() => remove.mutate()}
      />
    </Card>
  );
}

const GUIDES = ["admin", "teacher", "student", "trouble"] as const;

/** Hướng dẫn sử dụng: chữ nằm ở vi.json, mỗi phần là danh sách bước. */
function Guide() {
  const { t } = useTranslation();
  return (
    <Card>
      <Card.Body>
        <h2 className="h5 mb-3">{t("zoomSettings.guide.title")}</h2>
        <Accordion defaultActiveKey="admin">
          {GUIDES.map((key) => {
            const steps = t(`zoomSettings.guide.${key}.steps`, { returnObjects: true }) as string[];
            const List = key === "trouble" ? "ul" : "ol";
            return (
              <Accordion.Item eventKey={key} key={key}>
                <Accordion.Header as="h3">{t(`zoomSettings.guide.${key}.title`)}</Accordion.Header>
                <Accordion.Body>
                  <List className="mb-0 ps-3 d-grid gap-2">
                    {steps.map((step) => (
                      <li key={step}>{step}</li>
                    ))}
                  </List>
                  {key === "admin" && (
                    <a className="btn btn-sm btn-outline-primary mt-3" href="https://marketplace.zoom.us/user/build" target="_blank" rel="noopener noreferrer">
                      <i className="bi bi-box-arrow-up-right me-1" aria-hidden="true" />
                      {t("zoomSettings.guide.openZoom")}
                    </a>
                  )}
                </Accordion.Body>
              </Accordion.Item>
            );
          })}
        </Accordion>
      </Card.Body>
    </Card>
  );
}
