import ModelBase from 'App/ModelBase';
import ReleaseType from 'InteractiveImport/ReleaseType';
import Language from 'Language/Language';
import { QualityModel } from 'Quality/Quality';

export interface RomFile extends ModelBase {
  platformId: number;
  regionNumber: number;
  relativePath: string;
  path: string;
  size: number;
  dateAdded: string;
  sceneName: string;
  releaseGroup: string;
  languages: Language[];
  quality: QualityModel;
  indexerFlags: number;
  releaseType: ReleaseType;
  qualityCutoffNotMet: boolean;
}

export default RomFile;
