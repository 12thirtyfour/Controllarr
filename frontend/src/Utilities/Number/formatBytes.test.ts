import { describe, expect, it } from 'vitest';
import formatBytes from './formatBytes';

describe('formatBytes', () => {
  it('formats byte counts using base-2 units', () => {
    expect(formatBytes(0)).toBe('0 B');
    expect(formatBytes(1024)).toBe('1 KiB');
    expect(formatBytes(1024 * 1024)).toBe('1 MiB');
    expect(formatBytes('2048')).toBe('2 KiB');
  });

  it('returns empty string for non-numeric inputs', () => {
    expect(formatBytes('not-a-number')).toBe('');
    expect(formatBytes(NaN)).toBe('');
  });
});
