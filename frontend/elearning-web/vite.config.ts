/// <reference types="vitest/config" />
import react from "@vitejs/plugin-react";
import { readdirSync, readFileSync } from "node:fs";
import { fileURLToPath } from "node:url";
import { defineConfig, type Plugin } from "vite";

/**
 * pdf.js (cắt hình từ đề PDF, D-50) tải lúc chạy các bộ giải ảnh JavaScript dự phòng và font chuẩn: phục vụ chúng ở
 * /pdfjs/ (dev) và chép vào thư mục build. Chỉ lấy file cần dùng khi tắt WebAssembly.
 */
function pdfjsAssets(): Plugin {
  const root = fileURLToPath(new URL("./node_modules/pdfjs-dist/", import.meta.url));
  const files = new Map<string, string>();
  for (const [folder, wanted] of [["wasm", /_nowasm_fallback\.js$|^LICENSE/], ["standard_fonts", /./]] as const) {
    for (const name of readdirSync(root + folder)) {
      if (wanted.test(name)) {
        files.set(`pdfjs/${folder}/${name}`, `${root}${folder}/${name}`);
      }
    }
  }
  return {
    name: "pdfjs-assets",
    configureServer(server) {
      server.middlewares.use((req, res, next) => {
        const path = (req.url ?? "").split("?")[0]!.slice(1);
        const source = files.get(path);
        if (!source) {
          next();
          return;
        }
        res.setHeader("Content-Type", path.endsWith(".js") ? "text/javascript" : "application/octet-stream");
        res.end(readFileSync(source));
      });
    },
    generateBundle() {
      for (const [fileName, source] of files) {
        this.emitFile({ type: "asset", fileName, source: readFileSync(source) });
      }
    },
  };
}

// Dev: proxy /api về backend để frontend và API cùng origin (cookie SameSite=Strict, không cần CORS — D-15).
const apiTarget = process.env.VITE_API_TARGET ?? "http://localhost:5136";

/**
 * Safari trên iPhone / iPad dưới iOS 16.4 không hiểu regex lookbehind `(?<=…)` / `(?<!…)`: file JS chứa nó không tải được
 * ("Invalid regular expression: invalid group specifier name") và trang báo lỗi. Build dừng nếu đầu ra có lookbehind.
 * Nguồn từng gặp: remark-gfm → mdast-util-gfm-autolink-literal ≥ 2.0.1, nên package.json ghim bản 2.0.0 (overrides).
 */
function safariRegexGuard(): Plugin {
  const lookbehind = /\(\?<[=!]/;
  return {
    name: "safari-regex-guard",
    apply: "build",
    generateBundle(_options, bundle) {
      const offenders = Object.values(bundle)
        .filter((file) => file.type === "chunk" && lookbehind.test(file.code))
        .map((file) => file.fileName);
      if (offenders.length > 0) {
        this.error(`Có regex lookbehind (Safari < 16.4 không chạy được) trong: ${offenders.join(", ")}`);
      }
    },
  };
}

export default defineConfig({
  plugins: [react(), pdfjsAssets(), safariRegexGuard()],
  server: {
    port: 5173,
    strictPort: true,
    proxy: {
      "/api": { target: apiTarget, changeOrigin: false },
      "/health": { target: apiTarget, changeOrigin: false },
    },
  },
  css: {
    preprocessorOptions: {
      // Bootstrap 5.3 còn dùng @import và hàm màu cũ của Sass; ẩn cảnh báo deprecation của chính Bootstrap
      scss: { quietDeps: true, silenceDeprecations: ["import", "global-builtin", "color-functions", "mixed-decls"] },
    },
  },
  build: {
    // Chunk chính chủ yếu là thư viện dùng chung (React, Bootstrap, TanStack, i18next); các trang đã tách theo route.
    chunkSizeWarningLimit: 800,
  },
  test: {
    globals: true,
    environment: "jsdom",
    setupFiles: ["./src/test/setup.ts"],
    css: false,
  },
});
