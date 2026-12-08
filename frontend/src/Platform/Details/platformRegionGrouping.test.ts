import Game from 'Game/Game';
import { describe, expect, it } from 'vitest';
import {
  compareGroupedRegionEntries,
  getRevisionScore,
  isDemoLabel,
  isEncryptedLabel,
  isPatchUpdateLabel,
  isPreReleaseLabel,
  isProtoOrBetaLabel,
  isUpdateLabel,
  parseMagazineBaseAndIssue,
} from './platformRegionGrouping';

function makeEntry(title: string, versionLabel: string, overview?: string) {
  return {
    item: { title, overview } as Game,
    versionLabel,
  };
}

describe('platformRegionGrouping', () => {
  it('classifies demo, proto/beta, pre-release, encrypted, and update/patch labels accurately', () => {
    expect(isProtoOrBetaLabel('Beta 1')).toBe(true);
    expect(isProtoOrBetaLabel('Retail (v1.0)', 'Game (Proto)')).toBe(true);
    expect(isProtoOrBetaLabel('Demo')).toBe(false);

    expect(isDemoLabel('Demo')).toBe(true);
    expect(isDemoLabel('Retail (v1.0)', 'Game (Sample)')).toBe(true);
    expect(isDemoLabel('Beta 1')).toBe(false);

    expect(isPreReleaseLabel('Beta 1')).toBe(true);
    expect(isPreReleaseLabel('Demo')).toBe(true);
    expect(isPreReleaseLabel('Retail (v1.0)', 'Game (Proto)')).toBe(true);
    expect(isPreReleaseLabel('Retail (v1.0)', 'Super Mario World')).toBe(false);

    expect(isEncryptedLabel('Encrypted')).toBe(true);
    expect(isEncryptedLabel('Decrypted')).toBe(false);

    expect(isUpdateLabel('Title Update v1.2')).toBe(true);
    expect(isUpdateLabel('DLC Pack')).toBe(true);
    expect(isPatchUpdateLabel('Title Update v1.2')).toBe(true);
    expect(isPatchUpdateLabel('DLC Pack')).toBe(false);
  });

  it('scores revisions, magazine volumes/issues, and dated releases in ascending chronological order', () => {
    expect(getRevisionScore('v1.1')).toBeGreaterThan(getRevisionScore('v1.0'));
    expect(getRevisionScore('Issue #2')).toBeGreaterThan(
      getRevisionScore('Issue #1')
    );
    expect(getRevisionScore('Issue 1 (Vol. 2)')).toBeGreaterThan(
      getRevisionScore('Issue 12 (Vol. 1)')
    );
    expect(getRevisionScore('Issue Feb 2001')).toBeGreaterThan(
      getRevisionScore('Issue Dec 2000')
    );
    expect(getRevisionScore('Issue Spring 2002')).toBeGreaterThan(
      getRevisionScore("Issue Summer '99")
    );
    expect(getRevisionScore('Issue 2001-05-10')).toBeGreaterThan(
      getRevisionScore('Issue 2001-05-01')
    );
    expect(getRevisionScore('Issue 2000-nen 4-gatsugou')).toBeGreaterThan(
      getRevisionScore('Issue 1999-nen 12-gatsugou')
    );
    expect(getRevisionScore('Proto (2001-08-15)')).toBeGreaterThan(
      getRevisionScore('Proto (2001-03-01)')
    );
  });

  it('sorts grouped game versions most recent up top, demos in the middle, and betas/protos at the bottom', () => {
    const entries = [
      makeEntry('Sonic (Proto)', 'Proto'),
      makeEntry('Sonic (Beta 1)', 'Beta 1'),
      makeEntry('Sonic (Beta 2)', 'Beta 2'),
      makeEntry('Sonic (Demo)', 'Demo'),
      makeEntry('Sonic', 'Retail (v1.0)'),
      makeEntry('Sonic (Rev 1)', 'Rev 1'),
      makeEntry('Sonic (v1.2)', 'v1.2'),
    ];

    const sortedLabels = [...entries]
      .sort((a, b) => compareGroupedRegionEntries(a, b, false))
      .map((e) => e.versionLabel);

    expect(sortedLabels).toEqual([
      'v1.2',
      'Rev 1',
      'Retail (v1.0)',
      'Demo',
      'Beta 2',
      'Beta 1',
      'Proto',
    ]);
  });

  it('sorts magazine issues and demo discs most recent up top with issue 1 at the bottom', () => {
    const issues = [
      makeEntry('Official PlayStation Magazine Issue 1', 'Issue 1'),
      makeEntry('Official PlayStation Magazine Issue 12', 'Issue 12'),
      makeEntry('Official PlayStation Magazine Issue 3', 'Issue 3'),
    ];

    expect(
      [...issues]
        .sort((a, b) => compareGroupedRegionEntries(a, b, true))
        .map((e) => e.versionLabel)
    ).toEqual(['Issue 12', 'Issue 3', 'Issue 1']);

    const demoDiscs = [
      'PlayStation Underground Demo Disc 1',
      'PlayStation Underground Demo Disc 5',
      'PlayStation Underground Demo Disc 2',
    ].map((title) => {
      const parsed = parseMagazineBaseAndIssue({ title } as Game);
      return makeEntry(title, parsed.versionLabel);
    });

    expect(
      [...demoDiscs]
        .sort((a, b) => compareGroupedRegionEntries(a, b, true))
        .map((e) => e.versionLabel)
    ).toEqual(['Issue 5', 'Issue 2', 'Issue 1']);
  });

  it('keeps multi-disc entries of the same version in ascending disc order', () => {
    const discs = [
      makeEntry('Final Fantasy VII (Disc 2)', 'Disc 2 • Retail (v1.0)'),
      makeEntry('Final Fantasy VII (Disc 1)', 'Disc 1 • Retail (v1.0)'),
      makeEntry('Final Fantasy VII (Disc 3)', 'Disc 3 • Retail (v1.0)'),
    ];

    expect(
      [...discs]
        .sort((a, b) => compareGroupedRegionEntries(a, b, false))
        .map((e) => e.versionLabel)
    ).toEqual([
      'Disc 1 • Retail (v1.0)',
      'Disc 2 • Retail (v1.0)',
      'Disc 3 • Retail (v1.0)',
    ]);
  });
});
