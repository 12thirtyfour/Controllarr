import React from 'react';
import { create } from 'zustand';
import { SelectInputOption } from 'Components/Form/SelectInput';
import Icon from 'Components/Icon';
import { icons, kinds } from 'Helpers/Props';
import InteractiveImport from 'InteractiveImport/InteractiveImport';
import hasDifferentItems from 'Utilities/Object/hasDifferentItems';
import translate from 'Utilities/String/translate';
import InteractiveImportRow from './InteractiveImportRow';

export type SelectType =
  | 'select'
  | 'platform'
  | 'region'
  | 'game'
  | 'quality'
  | 'language'
  | 'indexerFlags'
  | 'releaseType';

// TODO: This feels janky to do, but not sure of a better way currently
export type OnSelectedChangeCallback = React.ComponentProps<
  typeof InteractiveImportRow
>['onSelectedChange'];

export const COLUMNS = [
  {
    name: 'relativePath',
    label: () => translate('RelativePath'),
    isSortable: true,
    isVisible: true,
  },
  {
    name: 'platform',
    label: () => translate('Platform'),
    isSortable: true,
    isVisible: true,
  },
  {
    name: 'region',
    label: () => translate('Region'),
    isVisible: true,
  },
  {
    name: 'games',
    label: () => translate('Games'),
    isVisible: true,
  },
  {
    name: 'quality',
    label: () => translate('Quality'),
    isSortable: true,
    isVisible: true,
  },
  {
    name: 'languages',
    label: () => translate('Languages'),
    isSortable: true,
    isVisible: true,
  },
  {
    name: 'size',
    label: () => translate('Size'),
    isSortable: true,
    isVisible: true,
  },
  {
    name: 'releaseType',
    label: () => translate('ReleaseType'),
    isSortable: true,
    isVisible: true,
  },
  {
    name: 'customFormats',
    label: React.createElement(Icon, {
      name: icons.INTERACTIVE,
      title: () => translate('CustomFormatScore'),
    }),
    isSortable: true,
    isVisible: true,
  },
  {
    name: 'indexerFlags',
    label: React.createElement(Icon, {
      name: icons.FLAG,
      title: () => translate('IndexerFlags'),
    }),
    isSortable: true,
    isVisible: true,
  },
  {
    name: 'rejections',
    label: React.createElement(Icon, {
      name: icons.DANGER,
      kind: kinds.DANGER,
      title: () => translate('Rejections'),
    }),
    isSortable: true,
    isVisible: true,
  },
];

export const importModeOptions: SelectInputOption[] = [
  {
    key: 'chooseImportMode',
    value: () => translate('ChooseImportMode'),
    disabled: true,
  },
  {
    key: 'move',
    value: () => translate('MoveFiles'),
  },
  {
    key: 'copy',
    value: () => translate('HardlinkCopyFiles'),
  },
];

export const DISC_SHEET_EXTENSIONS = new Set([
  '.cue',
  '.gdi',
  '.ccd',
  '.mds',
  '.toc',
]);
export const DISC_COMPANION_EXTENSIONS = new Set([
  '.bin',
  '.img',
  '.iso',
  '.raw',
  '.wav',
  '.mp3',
  '.ogg',
  '.flac',
  '.ape',
  '.sub',
  '.mdf',
  '.mds',
  '.cue',
  '.gdi',
  '.ccd',
  '.toc',
  '.cdi',
]);

export function getFileExtensionLower(filePath: string): string {
  const lastDot = filePath.lastIndexOf('.');
  const lastSlash = Math.max(
    filePath.lastIndexOf('/'),
    filePath.lastIndexOf('\\')
  );

  if (lastDot <= lastSlash || lastDot < 0) {
    return '';
  }

  return filePath.slice(lastDot).toLowerCase();
}

export function getParentDirectory(filePath: string): string {
  const lastSlash = Math.max(
    filePath.lastIndexOf('/'),
    filePath.lastIndexOf('\\')
  );

  return lastSlash >= 0 ? filePath.slice(0, lastSlash).toLowerCase() : '';
}

export function areCompanionDiscFiles(paths: string[]): boolean {
  if (paths.length <= 1) {
    return true;
  }

  const directories = new Set(paths.map(getParentDirectory));
  if (directories.size !== 1) {
    return false;
  }

  const extensions = paths.map(getFileExtensionLower);
  const hasDiscSheet = extensions.some((ext) => DISC_SHEET_EXTENSIONS.has(ext));
  const allDiscRelated = extensions.every((ext) =>
    DISC_COMPANION_EXTENSIONS.has(ext)
  );

  return hasDiscSheet && allDiscRelated;
}

export function isSameRomFile(
  file: InteractiveImport,
  originalFile?: InteractiveImport
) {
  const { series, seasonNumber, games } = file;

  if (!originalFile) {
    return false;
  }

  if (!originalFile.series || series?.id !== originalFile.series.id) {
    return false;
  }

  if (seasonNumber !== originalFile.seasonNumber) {
    return false;
  }

  return !hasDifferentItems(originalFile.games, games);
}

export const filterExistingFilesStore = create<boolean>(() => false);

