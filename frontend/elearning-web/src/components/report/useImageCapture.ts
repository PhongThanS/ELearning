import { useState } from "react";
import { useTranslation } from "react-i18next";
import { canvasToBlob, copyImage, downloadImage } from "../../utils/captureImage";
import { useToast } from "../common/toast";

export type CaptureMode = "copy" | "download";

/**
 * Vẽ ảnh báo cáo rồi chép vào bộ nhớ tạm hoặc tải PNG. Trình duyệt không cho chép (http, trình duyệt cũ) thì báo và tải về máy.
 * `busy`: thao tác đang chạy, để khóa nút và hiện biểu tượng chờ.
 */
export function useImageCapture() {
  const { t } = useTranslation();
  const toast = useToast();
  const [busy, setBusy] = useState<CaptureMode | null>(null);

  const capture = async (render: () => Promise<HTMLCanvasElement>, fileName: string, mode: CaptureMode) => {
    setBusy(mode);
    try {
      const blob = await canvasToBlob(await render());
      if (mode === "copy" && (await copyImage(blob))) {
        toast.success(t("report.copied"));
        return;
      }
      downloadImage(blob, `${fileName}.png`);
      if (mode === "copy") toast.info(t("report.copyBlocked"));
    } catch (e) {
      toast.error(e);
    } finally {
      setBusy(null);
    }
  };

  return { busy, capture };
}
