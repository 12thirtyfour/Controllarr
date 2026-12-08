import path from 'path';
import { readdirSync } from 'fs';
import react from '@vitejs/plugin-react';
import { defineConfig } from 'vitest/config';

const src = path.resolve(import.meta.dirname, 'frontend/src');

const srcAliases = Object.fromEntries(
  readdirSync(src, { withFileTypes: true })
    .filter((entry) => entry.isDirectory())
    .map((entry) => [entry.name, path.join(src, entry.name)])
);

export default defineConfig({
  plugins: [react()],

  define: {
    __DEV__: JSON.stringify(true),
  },

  resolve: {
    alias: {
      ...srcAliases,
      jquery: 'jquery/dist/jquery.min.js',
    },
  },

  css: {
    modules: {
      classNameStrategy: 'non-scoped',
    },
  },

  test: {
    environment: 'jsdom',
    setupFiles: ['./frontend/src/test/setup.ts'],
    include: ['frontend/src/**/*.test.{ts,tsx}'],
  },
});
