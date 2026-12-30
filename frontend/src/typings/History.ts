import Language from 'Language/Language';
import { QualityModel } from 'Quality/Quality';

export type HistoryEventType =
  | 'grabbed'
  | 'seriesFolderImported'
  | 'downloadFolderImported'
  | 'downloadFailed'
  | 'romFileDeleted'
  | 'romFileRenamed'
  | 'downloadIgnored';

export interface GrabbedHistoryData {
  indexer: string;
  nzbInfoUrl: string;
  releaseGroup: string;
  age: string;
  ageHours: string;
  ageMinutes: string;
  publishedDate: string;
  downloadClient: string;
  downloadClientName: string;
  size: string;
  downloadUrl: string;
  guid: string;
  catalogId: string;
  protocol: string;
  seriesMatchType: string;
  releaseSource: string;
  indexerFlags: string;
  releaseType: string;
}

export interface DownloadFailedHistory {
  message: string;
  indexer?: string;
  source?: string;
}

export interface DownloadFolderImportedHistory {
  downloadClient: string;
  downloadClientName: string;
  droppedPath: string;
  importedPath: string;
  size: string;
}

export interface RomFileDeletedHistory {
  reason: 'Manual' | 'MissingFromDisk' | 'Upgrade';
  size: string;
}

export interface RomFileRenamedHistory {
  sourcePath: string;
  sourceRelativePath: string;
  path: string;
  relativePath: string;
}

export interface DownloadIgnoredHistory {
  message: string;
}

export type HistoryData =
  | GrabbedHistoryData
  | DownloadFailedHistory
  | DownloadFolderImportedHistory
  | RomFileDeletedHistory
  | RomFileRenamedHistory
  | DownloadIgnoredHistory;

export default interface History {
  gameId: number;
  platformId: number;
  sourceTitle: string;
  languages: Language[];
  quality: QualityModel;
  qualityCutoffNotMet: boolean;
  date: string;
  downloadId: string;
  eventType: HistoryEventType;
  data: HistoryData;
  id: number;
}
