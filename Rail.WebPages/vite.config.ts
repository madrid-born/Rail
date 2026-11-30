import { defineConfig, loadEnv } from 'vite';
import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import vue from '@vitejs/plugin-vue';
import serveStatic from 'serve-static';
import { railMapSearchIndex } from './mapSearchIndex.ts';

export default defineConfig(({ mode }) => {
  const envDir = fileURLToPath(new URL('.', import.meta.url));
  const env = loadEnv(mode, envDir);
  const apiUrl = env.VITE_API_BASE_URL?.trim();
  if (!apiUrl) throw new Error('Set VITE_API_BASE_URL in Rail.WebPages/.env.local before starting or building Rail.');
  const parsed = new URL(apiUrl);
  if (!['http:', 'https:'].includes(parsed.protocol) || parsed.search || parsed.hash || parsed.username || parsed.password)
    throw new Error('VITE_API_BASE_URL must be an HTTP(S) API base URL without credentials, a query or a fragment.');
  const mauiProject = readFileSync(new URL('../Rail.Maui/Rail.Maui.csproj', import.meta.url), 'utf8');
  const previewVersion = /<ApplicationDisplayVersion>\s*([^<]+?)\s*<\/ApplicationDisplayVersion>/.exec(mauiProject)?.[1] ?? '';
  return {
    envDir,
    define: { __RAIL_PREVIEW_VERSION__: JSON.stringify(previewVersion) },
    plugins: [vue(), railMapSearchIndex(), {
      name: 'rail-local-map-assets',
      configureServer(server) {
        const archive = serveStatic(
          fileURLToPath(new URL('../Rail.Resource/Data/', import.meta.url)),
          { index: false, fallthrough: false, maxAge: '1h' },
        );
        server.middlewares.use('/maps', (req, res, next) => {
          if (req.url?.split('?')[0] === '/tehran-region.pmtiles') archive(req, res, next);
          else next();
        });
        server.middlewares.use('/maps', serveStatic(
          fileURLToPath(new URL('../Rail.Resource/map-data/', import.meta.url)),
          { index: false, fallthrough: false, maxAge: '1h' },
        ));
      },
      configurePreviewServer(server) {
        const archive = serveStatic(
          fileURLToPath(new URL('../Rail.Resource/Data/', import.meta.url)),
          { index: false, fallthrough: false, maxAge: '1h' },
        );
        server.middlewares.use('/maps', (req, res, next) => {
          if (req.url?.split('?')[0] === '/tehran-region.pmtiles') archive(req, res, next);
          else next();
        });
        server.middlewares.use('/maps', serveStatic(
          fileURLToPath(new URL('../Rail.Resource/map-data/', import.meta.url)),
          { index: false, fallthrough: false, maxAge: '1h' },
        ));
      },
    }],
    // MAUI serves these files from its bundled HybridWebView root.
    base: './',
    server: {
      port: 5173,
      // The MAUI development profile must always reach the same port.
      strictPort: true,
      proxy: {
        '/api': {
          target: apiUrl.replace(/\/+$/, ''),
          changeOrigin: true,
          // Accept the self-signed development certificate only on loopback.
          secure: !['localhost', '127.0.0.1', '[::1]'].includes(parsed.hostname),
        },
      },
    },
  };
});
