import http from 'node:http';
import fs from 'node:fs/promises';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const port = Number(process.env.PLAN_PREVIEW_PORT || 4173);
const types = new Map([
    ['.html', 'text/html; charset=utf-8'],
    ['.css', 'text/css; charset=utf-8'],
    ['.txt', 'text/plain; charset=utf-8'],
    ['.js', 'text/javascript; charset=utf-8'],
    ['.mjs', 'text/javascript; charset=utf-8'],
    ['.woff2', 'font/woff2']
]);

const server = http.createServer(async (request, response) => {
    if (request.method !== 'GET' && request.method !== 'HEAD') {
        response.writeHead(405, { Allow: 'GET, HEAD' });
        response.end();
        return;
    }
    try {
        const url = new URL(request.url, 'http://127.0.0.1');
        const pathname = url.pathname === '/' ? '/Preview/index.html' : decodeURIComponent(url.pathname);
        const filePath = path.resolve(root, '.' + pathname);
        const relativePath = path.relative(root, filePath);
        if (relativePath.startsWith('..') || path.isAbsolute(relativePath)) {
            response.writeHead(403);
            response.end();
            return;
        }
        const file = await fs.readFile(filePath);
        response.writeHead(200, {
            'Content-Type': types.get(path.extname(filePath)) || 'application/octet-stream',
            'Cache-Control': 'no-store'
        });
        response.end(request.method === 'HEAD' ? undefined : file);
    } catch (error) {
        response.writeHead(error.code === 'ENOENT' ? 404 : 500);
        response.end('Preview file unavailable.');
    }
});

server.listen(port, '127.0.0.1', () => {
    console.log(`Payment plan preview: http://127.0.0.1:${port}/Preview/index.html`);
});
