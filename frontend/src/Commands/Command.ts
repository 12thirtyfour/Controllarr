import ModelBase from 'App/ModelBase';
import { InteractiveImportCommandOptions } from 'InteractiveImport/InteractiveImport';

export type CommandStatus =
  | 'queued'
  | 'started'
  | 'completed'
  | 'failed'
  | 'aborted'
  | 'cancelled'
  | 'orphaned';

export type CommandResult = 'unknown' | 'successful' | 'unsuccessful';
export type CommandPriority = 'low' | 'normal' | 'high';

// Base command body with common properties
export interface BaseCommandBody {
  sendUpdatesToClient: boolean;
  updateScheduledTask: boolean;
  completionMessage: string;
  requiresDiskAccess: boolean;
  isExclusive: boolean;
  isLongRunning: boolean;
  name: string;
  lastExecutionTime: string;
  lastStartTime: string;
  trigger: string;
  suppressMessages: boolean;
}

// Specific command body interfaces
export interface SeriesCommandBody extends BaseCommandBody {
  platformId: number;
}

export interface MultipleSeriesCommandBody extends BaseCommandBody {
  platformIds: number[];
}

export interface SeasonCommandBody extends BaseCommandBody {
  platformId: number;
  regionNumber: number;
}

export interface GameCommandBody extends BaseCommandBody {
  gameIds: number[];
}

export interface SeriesGameCommandBody extends BaseCommandBody {
  platformId: number;
  gameIds: number[];
}

export interface RenameFilesCommandBody extends BaseCommandBody {
  platformId: number;
  files: number[];
}

export interface MovePlatformCommandBody extends BaseCommandBody {
  platformId: number;
  destinationPath: string;
}

export interface LibraryIntegrityCommandBody extends BaseCommandBody {
  platformId?: number;
}

export interface ManualImportCommandBody extends BaseCommandBody {
  files: Array<{
    path: string;
    platformId: number;
    gameIds: number[];
    quality: Record<string, unknown>;
    language: Record<string, unknown>;
    releaseGroup?: string;
  }>;
}

export type CommandBody =
  | SeriesCommandBody
  | MultipleSeriesCommandBody
  | SeasonCommandBody
  | GameCommandBody
  | SeriesGameCommandBody
  | RenameFilesCommandBody
  | MovePlatformCommandBody
  | LibraryIntegrityCommandBody
  | ManualImportCommandBody
  | BaseCommandBody;

// Simplified interface for creating new commands
export interface NewCommandBody {
  name: string;
  priority?: CommandPriority;
  platformId?: number;
  platformIds?: number[];
  regionNumber?: number;
  gameIds?: number[];
  files?: number[] | InteractiveImportCommandOptions[];
  destinationPath?: string;
  [key: string]: string | number | boolean | number[] | object | undefined;
}

export interface CommandBodyMap {
  RefreshPlatform: SeriesCommandBody | MultipleSeriesCommandBody;
  PlatformSearch: SeriesCommandBody;
  PlatformCollectionSearch: SeriesCommandBody;
  RegionSearch: SeasonCommandBody;
  GameSearch: GameCommandBody | SeriesGameCommandBody;
  MissingGameSearch: BaseCommandBody;
  CutoffUnmetGameSearch: BaseCommandBody;
  RenameFiles: RenameFilesCommandBody;
  RenamePlatform: MultipleSeriesCommandBody;
  MovePlatform: MovePlatformCommandBody;
  LibraryIntegrityCheck: LibraryIntegrityCommandBody;
  ManualImport: ManualImportCommandBody;
  SmartLibraryImport: BaseCommandBody;
  DownloadedGamesScan: SeriesCommandBody | BaseCommandBody;
  RssSync: BaseCommandBody;
  ApplicationUpdate: BaseCommandBody;
  Backup: BaseCommandBody;
  ClearBlocklist: BaseCommandBody;
  ClearLog: BaseCommandBody;
  DeleteLogFiles: BaseCommandBody;
  DeleteUpdateLogFiles: BaseCommandBody;
  RefreshMonitoredDownloads: BaseCommandBody;
  ResetApiKey: BaseCommandBody;
  ResetQualityDefinitions: BaseCommandBody;
}

export type CommandBodyForName<T extends keyof CommandBodyMap> =
  CommandBodyMap[T];

interface Command extends ModelBase {
  name: string;
  commandName: string;
  message: string;
  body: CommandBody;
  priority: CommandPriority;
  status: CommandStatus;
  result: CommandResult;
  queued: string;
  started: string;
  ended: string;
  duration: string;
  trigger: string;
  stateChangeTime: string;
  sendUpdatesToClient: boolean;
  updateScheduledTask: boolean;
  lastExecutionTime: string;
}

export default Command;
