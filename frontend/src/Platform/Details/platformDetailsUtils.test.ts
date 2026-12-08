import { describe, expect, it } from 'vitest';
import {
  getConsoleArtUrl,
  isDiscBasedPlatform,
  normalizeContentUrl,
} from './platformDetailsUtils';

describe('platformDetailsUtils', () => {
  it('identifies disc-based platforms by slug and title', () => {
    expect(isDiscBasedPlatform('ps1')).toBe(true);
    expect(isDiscBasedPlatform('dreamcast')).toBe(true);
    expect(isDiscBasedPlatform('snes')).toBe(false);
    expect(isDiscBasedPlatform('custom', 'Sony PlayStation 2')).toBe(true);
    expect(isDiscBasedPlatform('custom', 'Super Nintendo')).toBe(false);
  });

  it('normalizes local /Content/Images/ URLs and preserves external URLs', () => {
    expect(normalizeContentUrl('/Content/Images/Consoles/snes.png')).toBe(
      '/Content/Images/Consoles/snes.png'
    );
    expect(normalizeContentUrl('https://example.com/art.png')).toBe(
      'https://example.com/art.png'
    );
    expect(normalizeContentUrl(undefined)).toBeUndefined();
  });

  it('resolves console art URL from titleSlug fallback when no console image is present', () => {
    expect(getConsoleArtUrl([], 'SNES')).toBe(
      '/Content/Images/Consoles/snes.png'
    );
  });
});
