import ModelBase from 'App/ModelBase';
import ReleaseType from 'InteractiveImport/ReleaseType';
import Language from 'Language/Language';
import Quality from 'Quality/Quality';

export type SeriesType = 'anime' | 'daily' | 'standard';
export type SeriesMonitor =
  | 'all'
  | 'allRetail'
  | 'defaultRegion'
  | 'missing'
  | 'none'
  | 'nonRetail';

export type PlatformStatus = 'continuing' | 'ended' | 'upcoming' | 'deleted';

export type MonitorNewItems = 'all' | 'none';

export type CoverType = 'poster' | 'banner' | 'fanart' | 'season';

export interface Image {
  coverType: CoverType;
  url: string;
  remoteUrl: string;
}

export interface Statistics {
  seasonCount: number;
  gameCount: number;
  romFileCount: number;
  percentOfGames: number;
  previousRelease?: Date;
  releaseGroups: string[];
  releaseTypes: ReleaseType[];
  romFileQualities: Quality[];
  sizeOnDisk: number;
  totalGameCount: number;
  monitoredGameCount: number;
}

export interface Season {
  monitored: boolean;
  regionNumber: number;
  statistics: Statistics;
  title?: string;
}

export interface Ratings {
  votes: number;
  value: number;
}

export interface AlternateTitle {
  regionNumber: number;
  title: string;
  comment?: string;
}

export interface SeriesAddOptions {
  monitor: SeriesMonitor;
  searchForMissingGames: boolean;
  searchForCutoffUnmetGames: boolean;
  importMode?: string;
}

export interface Translation {
  language: Language;
  title: string;
  overview: string;
}

export interface SeasonType {
  name: string;
  type: string;
  regionNumbers: number[];
  gameCount: number;
}

interface Platform extends ModelBase {
  added: string;
  alternateTitles: AlternateTitle[];
  certification: string;
  cleanTitle: string;
  ended: boolean;
  firstReleased?: string;
  lastReleased?: string;
  genres: string[];
  images: Image[];
  monitored: boolean;
  monitorNewItems: MonitorNewItems;
  collectionStrategy: string | number;
  revisionPreference: string | number;
  encryptionPreference?: string | number;
  preferredArchiveFormat?: string | number;
  preferEncryptedRoms?: boolean;
  pinnedVersion?: string;
  network: string;
  originalCountry: string;
  originalLanguage: Language;
  language: Language;
  overview: string;
  path: string;
  pendingPath?: string;
  previousRelease?: string;
  nextRelease?: string;
  qualityProfileId: number;
  ratings: Ratings;
  rootFolderPath: string;
  runtime: number;
  regionFolder: boolean;
  seasons: Season[];
  seriesType: SeriesType;
  sortTitle: string;
  statistics?: Statistics;
  status: PlatformStatus;
  tags: number[];
  title: string;
  originalTitle?: string;
  titleSlug: string;
  catalogId: number;
  tmdbId: number;
  useSceneNumbering: boolean;
  seasonType: string;
  seasonTypes: SeasonType[];
  translations: Translation[];
  verificationDatabases?: string[];
  verificationMethods?: string[];
  year: number;
  addOptions: SeriesAddOptions;
}

export default Platform;
