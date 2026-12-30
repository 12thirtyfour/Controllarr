import ModelBase from 'App/ModelBase';
import Game from 'Game/Game';
import ReleaseType from 'InteractiveImport/ReleaseType';
import Language from 'Language/Language';
import Series from 'Platform/Platform';
import { QualityModel } from 'Quality/Quality';
import Rejection from 'typings/Rejection';

export interface InteractiveImportCommandOptions {
  path: string;
  folderName: string;
  platformId: number;
  gameIds: number[];
  releaseGroup?: string;
  quality: QualityModel;
  languages: Language[];
  indexerFlags: number;
  releaseType: ReleaseType;
  downloadId?: string;
  romFileId?: number;
}

interface InteractiveImport extends ModelBase {
  path: string;
  relativePath: string;
  folderName: string;
  name: string;
  size: number;
  releaseGroup: string;
  quality: QualityModel;
  languages: Language[];
  series?: Series;
  regionNumber: number;
  games: Game[];
  qualityWeight: number;
  indexerFlags: number;
  releaseType: ReleaseType;
  rejections: Rejection[];
  romFileId?: number;
  downloadId?: string;
  crc32?: string | null;
  md5?: string | null;
  sha1?: string | null;
  datVerified?: boolean;
  isVerified?: boolean;
  verified?: boolean;
  verificationStatus?: string | null;
  datName?: string | null;
}

export default InteractiveImport;
