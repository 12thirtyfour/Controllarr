import { describe, expect, it } from 'vitest';
import {
  getRevisionScore,
  isEncryptedLabel,
  isPatchUpdateLabel,
  isPreReleaseLabel,
  isUpdateLabel,
} from './platformRegionGrouping';

describe('platformRegionGrouping', () => {
  it('classifies pre-release, encrypted, and update/patch labels accurately', () => {
    expect(isPreReleaseLabel('Beta 1')).toBe(true);
    expect(isPreReleaseLabel('Retail (v1.0)', 'Game (Proto)')).toBe(true);
    expect(isPreReleaseLabel('Retail (v1.0)', 'Super Mario World')).toBe(false);

    expect(isEncryptedLabel('Encrypted')).toBe(true);
    expect(isEncryptedLabel('Decrypted')).toBe(false);

    expect(isUpdateLabel('Title Update v1.2')).toBe(true);
    expect(isUpdateLabel('DLC Pack')).toBe(true);
    expect(isPatchUpdateLabel('Title Update v1.2')).toBe(true);
    expect(isPatchUpdateLabel('DLC Pack')).toBe(false);
  });

  it('scores retail and versioned revisions in ascending order', () => {
    const v1 = getRevisionScore('v1.0');
    const v11 = getRevisionScore('v1.1');
    const issue2 = getRevisionScore('Issue #2');
    const issue1 = getRevisionScore('Issue #1');

    expect(v11).toBeGreaterThan(v1);
    expect(issue2).toBeGreaterThan(issue1);
  });
});
