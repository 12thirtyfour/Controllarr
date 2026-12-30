import ModelBase from 'App/ModelBase';
import DownloadProtocol from 'DownloadClient/DownloadProtocol';
import Language from 'Language/Language';
import { QualityModel } from 'Quality/Quality';

interface Blocklist extends ModelBase {
  languages: Language[];
  quality: QualityModel;
  title: string;
  date?: string;
  protocol: DownloadProtocol;
  sourceTitle: string;
  platformId?: number;
  indexer?: string;
  message?: string;
  source?: string;
}

export default Blocklist;
