// PulseBeat - Worker du site (Cloudflare Workers / Freebuff Sites)
// Sert uniquement les fichiers publics du site avec des en-tetes de securite stricts (anti-XSS).

const FILES = new Set([
  '/index.html',
  '/assets/app.js',
  '/assets/i18n.js',
  '/assets/i18n2.js',
  '/assets/style.css',
  '/assets/favicon.svg',
  '/assets/logo.svg',
  '/assets/hero.svg',
]);

const CSP = [
  "default-src 'none'",
  "script-src 'self'",
  "style-src 'self'",
  "img-src 'self' data:",
  "connect-src 'self'",
  "font-src 'self'",
  "worker-src 'none'",
  "object-src 'none'",
  "frame-src 'none'",
  "base-uri 'none'",
  "form-action 'none'",
  "frame-ancestors 'none'",
].join('; ');

function text(message, status, extra) {
  const h = new Headers({
    'Content-Type': 'text/plain; charset=utf-8',
    'X-Content-Type-Options': 'nosniff',
    'Content-Security-Policy': "default-src 'none'; frame-ancestors 'none'",
    'Cache-Control': 'no-store',
  });
  if (extra) for (const k in extra) h.set(k, extra[k]);
  return new Response(message, { status, headers: h });
}

function harden(res, method) {
  const h = new Headers(res.headers);
  h.set('Content-Security-Policy', CSP);
  h.set('X-Content-Type-Options', 'nosniff');
  h.set('X-Frame-Options', 'DENY');
  h.set('Referrer-Policy', 'strict-origin-when-cross-origin');
  h.set('Permissions-Policy', 'accelerometer=(), camera=(), geolocation=(), microphone=(), payment=(), usb=()');
  h.set('Cross-Origin-Opener-Policy', 'same-origin');
  h.set('Cross-Origin-Resource-Policy', 'same-origin');
  h.set('Strict-Transport-Security', 'max-age=31536000; includeSubDomains');
  h.set('Cache-Control', 'no-cache');
  h.delete('X-Powered-By');
  return new Response(method === 'HEAD' ? null : res.body, { status: res.status, headers: h });
}

export default {
  async fetch(request, env) {
    const method = request.method;
    let url;
    try { url = new URL(request.url); } catch { return text('400 Bad Request', 400); }
    let path;
    try { path = decodeURIComponent(url.pathname); } catch { return text('400 Bad Request', 400); }

    if (method !== 'GET' && method !== 'HEAD') return text('405 Method Not Allowed', 405, { Allow: 'GET, HEAD' });

    if (path.includes('\0') || path.includes('\\') || path.includes('..') || path.includes('//')) {
      return text('403 Forbidden', 403);
    }
    if (path === '/') path = '/index.html';
    if (!FILES.has(path)) return text('404 Not Found', 404);

    const assetRequest = new Request(url.origin + path, { method, headers: request.headers });
    const res = await env.ASSETS.fetch(assetRequest);
    if (res.status === 404) return text('404 Not Found', 404);
    if (!res.ok && res.status !== 304) return text('502 Bad Gateway', 502);
    return harden(res, method);
  },
};
