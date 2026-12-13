import { describe, expect, it } from 'vitest';
import {
  areCompanionDiscFiles,
  getFileExtensionLower,
  getParentDirectory,
} from './interactiveImportUtils';

describe('interactiveImportUtils', () => {
  it('extracts lowercase file extensions and parent directories across path separators', () => {
    expect(getFileExtensionLower('/roms/ps1/Final Fantasy VII (Disc 1).CUE')).toBe(
      '.cue'
    );
    expect(getFileExtensionLower('C:\\roms\\no-ext')).toBe('');
    expect(getParentDirectory('/roms/ps1/game.cue')).toBe('/roms/ps1');
    expect(getParentDirectory('C:\\Roms\\PS1\\game.bin')).toBe('c:\\roms\\ps1');
  });

  it('validates companion disc files in the same directory with a disc sheet', () => {
    expect(
      areCompanionDiscFiles([
        '/roms/ps1/Game (Disc 1).cue',
        '/roms/ps1/Game (Disc 1) (Track 1).bin',
      ])
    ).toBe(true);

    expect(
      areCompanionDiscFiles([
        '/roms/ps1/Game (Track 1).bin',
        '/roms/ps1/Game (Track 2).bin',
        '/roms/ps1/Game (Track 3).bin',
        '/roms/ps1/Game.cue',
      ])
    ).toBe(true);

    expect(
      areCompanionDiscFiles([
        '/roms/dc/Game.gdi',
        '/roms/dc/track01.bin',
        '/roms/dc/track02.raw',
        '/roms/dc/track03.bin',
      ])
    ).toBe(true);

    expect(
      areCompanionDiscFiles([
        '/roms/ps1/Game.bin',
        '/roms/ps1/Other.bin',
      ])
    ).toBe(false);

    expect(
      areCompanionDiscFiles([
        '/roms/nes/Game (Rev 1).nes',
        '/roms/nes/Game (Rev 2).nes',
      ])
    ).toBe(false);

    expect(
      areCompanionDiscFiles([
        '/roms/ps1/disc1/Game.cue',
        '/roms/ps1/disc2/Game.bin',
      ])
    ).toBe(false);
  });
});
