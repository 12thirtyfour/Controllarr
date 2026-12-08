import '@testing-library/jest-dom/vitest';
import { cleanup } from '@testing-library/react';
import { afterEach } from 'vitest';

if (typeof window !== 'undefined') {
  const win = window as unknown as Record<string, unknown>;
  win.Controllarr = {
    apiRoot: '/api/v5',
    apiKey: 'test-api-key',
    urlBase: '',
    version: '1.0.0-test',
    instanceName: 'Controllarr',
  };
  win.Sonarr = win.Controllarr;

  if (!window.matchMedia) {
    window.matchMedia = (query: string) =>
      ({
        matches: false,
        media: query,
        onchange: null,
        addListener: () => {},
        removeListener: () => {},
        addEventListener: () => {},
        removeEventListener: () => {},
        dispatchEvent: () => false,
      }) as MediaQueryList;
  }
}

afterEach(() => {
  cleanup();
});
