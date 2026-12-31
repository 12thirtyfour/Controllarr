import { useMutation, useQueryClient } from '@tanstack/react-query';
import React, {
  useCallback,
  useEffect,
  useMemo,
  useRef,
  useState,
} from 'react';
import { useParams } from 'react-router';
import Alert from 'Components/Alert';
import FormLabel from 'Components/Form/FormLabel';
import PathInput from 'Components/Form/PathInput';
import Icon from 'Components/Icon';
import Button from 'Components/Link/Button';
import SpinnerButton from 'Components/Link/SpinnerButton';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import PageContent from 'Components/Page/PageContent';
import PageContentBody from 'Components/Page/PageContentBody';
import PageHeading from 'Components/Page/PageHeading';
import useApiMutation from 'Helpers/Hooks/useApiMutation';
import useApiQuery from 'Helpers/Hooks/useApiQuery';
import { icons, kinds } from 'Helpers/Props';
import useRootFolders, { useRootFolder } from 'RootFolder/useRootFolders';
import { useIsWindows } from 'System/Status/useSystemStatus';
import { InputChanged } from 'typings/inputs';
import fetchJson, { ApiError } from 'Utilities/Fetch/fetchJson';
import getQueryPath from 'Utilities/Fetch/getQueryPath';
import formatBytes from 'Utilities/Number/formatBytes';
import translate from 'Utilities/String/translate';
import useImportFolders, { useImportFolder } from './useImportFolders';
import styles from './ImportPlatform.module.css';

type SmartImportMode = 'Move' | 'Copy' | 'AdoptInPlace';

type NormalizedJobState =
  | 'queued'
  | 'scanning'
  | 'importing'
  | 'completed'
  | 'cancelled'
  | 'failed';

interface SmartImportScanItem {
  filePath: string;
  fileName: string;
  size: number;
  status: number | string;
  platformSlug: string;
  platformName: string;
  existingPlatformId?: number | null;
  platformCatalogId: number;
  gameName: string;
  regionFolder: string;
  crc32?: string;
  sha1?: string;
  reason?: string;
}

interface SmartImportPlatformGroup {
  platformSlug: string;
  platformName: string;
  platformCatalogId: number;
  existingPlatformId?: number | null;
  isNewPlatform: boolean;
  verifiedCount: number;
  duplicateCount: number;
  verifiedBytes: number;
  items: SmartImportScanItem[];
}

interface SmartImportScanResult {
  scanId?: string;
  folderPath: string;
  totalFilesScanned: number;
  verifiedCount: number;
  duplicateCount: number;
  unverifiedCount: number;
  platforms: SmartImportPlatformGroup[];
  unverifiedItems: SmartImportScanItem[];
}

interface SmartImportExecuteResult {
  importedCount: number;
  skippedDuplicateCount: number;
  skippedUnverifiedCount: number;
  failedCount: number;
  platformsProvisionedCount: number;
  affectedPlatformIds: number[];
  errors: string[];
}

interface SmartImportJobStatus {
  jobId: string;
  commandId: number;
  folderPath: string;
  rootFolderPath?: string;
  mode: SmartImportMode | string | number;
  autoAddMissingPlatforms: boolean;
  dryRun: boolean;
  scanId?: string;
  state: NormalizedJobState | string | number;
  startedAtUtc: string;
  completedAtUtc?: string | null;
  totalDiscoveredFiles: number;
  processedCount: number;
  verifiedCount: number;
  importedCount: number;
  skippedDuplicateCount: number;
  skippedUnverifiedCount: number;
  failedCount: number;
  platformsProvisionedCount: number;
  currentFile?: string | null;
  message?: string | null;
  affectedPlatformIds: number[];
  errors: string[];
  scanResult?: SmartImportScanResult | null;
  executeResult?: SmartImportExecuteResult | null;
}

interface SmartImportStartJobRequest {
  folderPath: string;
  rootFolderPath: string;
  mode: SmartImportMode;
  autoAddMissingPlatforms: boolean;
  dryRun: boolean;
  scanId?: string;
}

const JOB_LIST_QUERY_KEY = ['/import/smart/jobs'] as const;

function normalizeJobState(
  raw: SmartImportJobStatus['state']
): NormalizedJobState {
  if (typeof raw === 'number') {
    switch (raw) {
      case 1:
        return 'scanning';
      case 2:
        return 'importing';
      case 3:
        return 'completed';
      case 4:
        return 'cancelled';
      case 5:
        return 'failed';
      default:
        return 'queued';
    }
  }

  const lower = String(raw ?? 'queued').toLowerCase();

  if (
    lower === 'scanning' ||
    lower === 'importing' ||
    lower === 'completed' ||
    lower === 'cancelled' ||
    lower === 'failed'
  ) {
    return lower;
  }

  return 'queued';
}

function isJobActive(job: SmartImportJobStatus): boolean {
  const state = normalizeJobState(job.state);
  return state === 'queued' || state === 'scanning' || state === 'importing';
}

function hasActiveJob(
  jobs: readonly SmartImportJobStatus[] | undefined
): boolean {
  return Boolean(jobs && jobs.some(isJobActive));
}

function formatModeLabel(mode: SmartImportJobStatus['mode']): string {
  if (mode === 1 || String(mode).toLowerCase() === 'copy') {
    return 'Copy';
  }

  if (mode === 2 || String(mode).toLowerCase() === 'adoptinplace') {
    return 'Adopt In-Place';
  }

  return 'Move';
}

function getJobAlertKind(state: NormalizedJobState, failedCount: number) {
  if (state === 'failed') {
    return kinds.DANGER;
  }

  if (state === 'cancelled' || failedCount > 0) {
    return kinds.WARNING;
  }

  return kinds.SUCCESS;
}

function formatStateLabel(state: NormalizedJobState, dryRun: boolean): string {
  switch (state) {
    case 'queued':
      return dryRun ? 'Preview Queued' : 'Import Queued';
    case 'scanning':
      return dryRun ? 'Scanning Preview' : 'Scanning & Verifying';
    case 'importing':
      return 'Importing';
    case 'completed':
      return dryRun ? 'Preview Complete' : 'Import Complete';
    case 'cancelled':
      return 'Cancelled';
    case 'failed':
      return 'Failed';
    default:
      return state;
  }
}

interface BoundButtonProps<T> {
  value: T;
  kind?: React.ComponentProps<typeof Button>['kind'];
  isDisabled?: boolean;
  onPressValue: (value: T) => void;
  children: React.ReactNode;
}

function BoundButton<T>({
  value,
  kind,
  isDisabled,
  onPressValue,
  children,
}: BoundButtonProps<T>) {
  const handlePress = useCallback(() => {
    onPressValue(value);
  }, [onPressValue, value]);

  return (
    <Button kind={kind} isDisabled={isDisabled} onPress={handlePress}>
      {children}
    </Button>
  );
}

interface BoundSpinnerButtonProps<T> {
  value: T;
  kind?: React.ComponentProps<typeof SpinnerButton>['kind'];
  isSpinning: boolean;
  isDisabled?: boolean;
  onPressValue: (value: T) => void;
  children: React.ReactNode;
}

function BoundSpinnerButton<T>({
  value,
  kind,
  isSpinning,
  isDisabled,
  onPressValue,
  children,
}: BoundSpinnerButtonProps<T>) {
  const handlePress = useCallback(() => {
    onPressValue(value);
  }, [onPressValue, value]);

  return (
    <SpinnerButton
      kind={kind}
      isSpinning={isSpinning}
      isDisabled={isDisabled}
      onPress={handlePress}
    >
      {children}
    </SpinnerButton>
  );
}

function getApiHeaders() {
  return {
    'X-Api-Key': window.Controllarr.apiKey,
    'X-Controllarr-Client': 'Controllarr',
  };
}

function ImportPlatform() {
  const { rootFolderId: sourceFolderIdString = '' } = useParams<{
    rootFolderId: string;
  }>();
  const sourceFolderId = Number(sourceFolderIdString);
  const hasSourceFolderId =
    Number.isFinite(sourceFolderId) && sourceFolderId > 0;
  const isWindows = useIsWindows();
  const queryClient = useQueryClient();

  const { data: importFolders } = useImportFolders();

  const {
    isFetching: rootFolderFetching,
    isFetched: rootFolderFetched,
    error: rootFolderError,
    data: detailedRootFolder,
  } = useRootFolder(sourceFolderId, false, hasSourceFolderId);

  const {
    isFetching: importFolderFetching,
    isFetched: importFolderFetched,
    error: importFolderError,
    data: detailedImportFolder,
  } = useImportFolder(
    sourceFolderId,
    false,
    hasSourceFolderId && Boolean(rootFolderError)
  );

  const { data: rootFolders = [] } = useRootFolders();

  const resolvedSourceFolder = useMemo(() => {
    if (!hasSourceFolderId) {
      return undefined;
    }

    return (
      detailedRootFolder ??
      rootFolders.find((r) => r.id === sourceFolderId) ??
      detailedImportFolder ??
      importFolders.find((r) => r.id === sourceFolderId)
    );
  }, [
    detailedImportFolder,
    detailedRootFolder,
    hasSourceFolderId,
    importFolders,
    rootFolders,
    sourceFolderId,
  ]);

  const isLoading =
    hasSourceFolderId &&
    !resolvedSourceFolder &&
    ((rootFolderFetching && !rootFolderFetched) ||
      (Boolean(rootFolderError) &&
        importFolderFetching &&
        !importFolderFetched));
  const isReady =
    !hasSourceFolderId ||
    Boolean(resolvedSourceFolder) ||
    (rootFolderFetched && (!rootFolderError || importFolderFetched));
  const loadError =
    hasSourceFolderId &&
    !resolvedSourceFolder &&
    Boolean(rootFolderError) &&
    !importFolderFetching
      ? importFolderError ?? rootFolderError
      : null;

  const initialFolderPath = resolvedSourceFolder?.path ?? '';

  const [scanFolderPath, setScanFolderPath] = useState('');
  const hasUserEditedPathRef = useRef(false);
  const previousRouteIdRef = useRef(sourceFolderIdString);
  const [importMode, setImportMode] = useState<SmartImportMode>('Move');
  const [selectedRootFolder, setSelectedRootFolder] = useState<string>('');
  const [autoAddMissing, setAutoAddMissing] = useState(true);
  const [expandedSlug, setExpandedSlug] = useState<string | null>(null);
  const [expandedErrorsJobId, setExpandedErrorsJobId] = useState<string | null>(
    null
  );
  const invalidatedJobsRef = useRef<Set<string>>(new Set());

  useEffect(() => {
    if (previousRouteIdRef.current !== sourceFolderIdString) {
      previousRouteIdRef.current = sourceFolderIdString;
      hasUserEditedPathRef.current = false;
      setScanFolderPath('');
      setSelectedRootFolder('');
      setExpandedSlug(null);
    }
  }, [sourceFolderIdString]);

  useEffect(() => {
    if (initialFolderPath && !hasUserEditedPathRef.current) {
      setScanFolderPath(initialFolderPath);
    }
  }, [initialFolderPath]);

  useEffect(() => {
    if (!selectedRootFolder) {
      const matchedRoot = hasSourceFolderId
        ? detailedRootFolder ?? rootFolders.find((r) => r.id === sourceFolderId)
        : undefined;

      if (matchedRoot?.path) {
        setSelectedRootFolder(matchedRoot.path);
      } else if (rootFolders.length > 0) {
        setSelectedRootFolder(rootFolders[0].path);
      }
    }
  }, [
    detailedRootFolder,
    hasSourceFolderId,
    rootFolders,
    selectedRootFolder,
    sourceFolderId,
  ]);

  const { data: jobs = [] } = useApiQuery<SmartImportJobStatus[]>({
    path: '/import/smart/jobs',
    queryOptions: {
      refetchInterval: (query) =>
        hasActiveJob(query.state.data) ? 1000 : false,
    },
  });

  // Invalidate platform cache once per finished non-dry-run job without rescanning the source folder.
  useEffect(() => {
    let shouldInvalidate = false;

    for (const job of jobs) {
      if (!job.dryRun) {
        const state = normalizeJobState(job.state);

        if (
          (state === 'completed' || state === 'cancelled') &&
          !invalidatedJobsRef.current.has(job.jobId)
        ) {
          invalidatedJobsRef.current.add(job.jobId);
          shouldInvalidate = true;
        }
      }
    }

    if (shouldInvalidate) {
      queryClient.invalidateQueries({ queryKey: ['/platform'] });
    }
  }, [jobs, queryClient]);

  const {
    mutate: startJob,
    isPending: isStartingJob,
    error: startJobError,
  } = useApiMutation<SmartImportJobStatus, SmartImportStartJobRequest>({
    path: '/import/smart/jobs',
    method: 'POST',
    mutationOptions: {
      onSuccess: (createdJob) => {
        queryClient.setQueryData<SmartImportJobStatus[]>(
          JOB_LIST_QUERY_KEY,
          (old = []) => {
            const filtered = old.filter((j) => j.jobId !== createdJob.jobId);
            return [createdJob, ...filtered];
          }
        );
        queryClient.invalidateQueries({ queryKey: JOB_LIST_QUERY_KEY });
      },
    },
  });

  const { mutate: cancelJob, isPending: isCancellingJob } = useMutation<
    SmartImportJobStatus,
    ApiError,
    string
  >({
    mutationFn: async (jobId) =>
      fetchJson<SmartImportJobStatus, void>({
        path: getQueryPath(
          `/import/smart/jobs/${encodeURIComponent(jobId)}/cancel`
        ),
        method: 'POST',
        headers: getApiHeaders(),
      }),
    onSuccess: (updatedJob) => {
      queryClient.setQueryData<SmartImportJobStatus[]>(
        JOB_LIST_QUERY_KEY,
        (old = []) =>
          old.map((j) => (j.jobId === updatedJob.jobId ? updatedJob : j))
      );
      queryClient.invalidateQueries({ queryKey: JOB_LIST_QUERY_KEY });
    },
  });

  const { mutate: dismissJob, isPending: isDismissingJob } = useMutation<
    void,
    ApiError,
    string
  >({
    mutationFn: async (jobId) => {
      await fetchJson<void, void>({
        path: getQueryPath(`/import/smart/jobs/${encodeURIComponent(jobId)}`),
        method: 'DELETE',
        headers: getApiHeaders(),
      });
    },
    onSuccess: (_data, jobId) => {
      queryClient.setQueryData<SmartImportJobStatus[]>(
        JOB_LIST_QUERY_KEY,
        (old = []) => old.filter((j) => j.jobId !== jobId)
      );
      queryClient.invalidateQueries({ queryKey: JOB_LIST_QUERY_KEY });
    },
  });

  const handleScanFolderChange = useCallback(
    ({ value }: InputChanged<string>) => {
      hasUserEditedPathRef.current = true;
      setScanFolderPath(value ?? '');
      setExpandedSlug(null);
    },
    []
  );

  const handleSelectSavedFolder = useCallback((folderPath: string) => {
    hasUserEditedPathRef.current = true;
    setScanFolderPath(folderPath);
    setExpandedSlug(null);
  }, []);

  const handleStartScanAndImport = useCallback(() => {
    const trimmedPath = scanFolderPath.trim();

    if (!trimmedPath) {
      return;
    }

    startJob({
      folderPath: trimmedPath,
      rootFolderPath: selectedRootFolder,
      mode: importMode,
      autoAddMissingPlatforms: autoAddMissing,
      dryRun: false,
    });
  }, [
    scanFolderPath,
    selectedRootFolder,
    importMode,
    autoAddMissing,
    startJob,
  ]);

  const handleStartPreview = useCallback(() => {
    const trimmedPath = scanFolderPath.trim();

    if (!trimmedPath) {
      return;
    }

    startJob({
      folderPath: trimmedPath,
      rootFolderPath: selectedRootFolder,
      mode: importMode,
      autoAddMissingPlatforms: autoAddMissing,
      dryRun: true,
    });
  }, [
    scanFolderPath,
    selectedRootFolder,
    importMode,
    autoAddMissing,
    startJob,
  ]);

  const handleImportModeChange = useCallback(
    (e: React.ChangeEvent<HTMLSelectElement>) => {
      setImportMode(e.target.value as SmartImportMode);
    },
    []
  );

  const handleSelectedRootFolderChange = useCallback(
    (e: React.ChangeEvent<HTMLSelectElement>) => {
      setSelectedRootFolder(e.target.value);
    },
    []
  );

  const handleAutoAddMissingChange = useCallback(
    (e: React.ChangeEvent<HTMLInputElement>) => {
      setAutoAddMissing(e.target.checked);
    },
    []
  );

  const handleImportFromPreview = useCallback(
    (previewJob: SmartImportJobStatus) => {
      startJob({
        folderPath: previewJob.folderPath,
        rootFolderPath: selectedRootFolder || previewJob.rootFolderPath || '',
        mode: importMode,
        autoAddMissingPlatforms: autoAddMissing,
        dryRun: false,
        scanId: previewJob.scanId || previewJob.scanResult?.scanId,
      });
    },
    [selectedRootFolder, importMode, autoAddMissing, startJob]
  );

  const trimmedScanPath = scanFolderPath.trim();
  const folderPlaceholder = isWindows ? 'C:\\staging\\roms' : '/staging/roms';
  const latestJob = jobs[0] ?? null;

  return (
    <PageContent title={translate('ImportPlatform')}>
      <PageContentBody>
        <div className={styles.content}>
          <PageHeading
            scope="Hash-First Smart Import"
            title={
              trimmedScanPath ? trimmedScanPath : translate('ImportPlatform')
            }
          />

          {isLoading ? <LoadingIndicator /> : null}

          {!isLoading && !!loadError ? (
            <Alert kind={kinds.DANGER}>
              Failed to load import source folder
            </Alert>
          ) : null}

          {startJobError ? (
            <Alert kind={kinds.DANGER}>
              Failed to start background library import job.
            </Alert>
          ) : null}

          {!loadError && isReady ? (
            <div
              style={{
                display: 'grid',
                gap: 12,
                marginBottom: 16,
                padding: 12,
                borderRadius: 6,
                background: 'rgba(255,255,255,0.03)',
              }}
            >
              <div style={{ display: 'grid', gap: 6 }}>
                <FormLabel>Base Folder to Scan</FormLabel>
                <PathInput
                  name="scanFolderPath"
                  value={scanFolderPath}
                  placeholder={folderPlaceholder}
                  includeFiles={false}
                  onChange={handleScanFolderChange}
                />
                {importFolders.length > 0 ? (
                  <div
                    style={{
                      display: 'flex',
                      flexWrap: 'wrap',
                      gap: 8,
                      alignItems: 'center',
                      fontSize: 12,
                    }}
                  >
                    <span style={{ opacity: 0.75 }}>Saved source folders:</span>
                    {importFolders.map((folder) => (
                      <BoundButton
                        key={folder.id}
                        value={folder.path}
                        kind={
                          trimmedScanPath === folder.path
                            ? kinds.PRIMARY
                            : kinds.DEFAULT
                        }
                        isDisabled={isStartingJob}
                        onPressValue={handleSelectSavedFolder}
                      >
                        {folder.path}
                      </BoundButton>
                    ))}
                  </div>
                ) : null}
              </div>

              <div
                style={{
                  display: 'flex',
                  flexWrap: 'wrap',
                  gap: 12,
                  alignItems: 'center',
                }}
              >
                <label>
                  <span style={{ marginRight: 6 }}>Mode:</span>
                  <select
                    value={importMode}
                    disabled={isStartingJob}
                    onChange={handleImportModeChange}
                  >
                    <option value="Move">Move to Library</option>
                    <option value="Copy">Copy to Library</option>
                    <option value="AdoptInPlace">Adopt In-Place</option>
                  </select>
                </label>

                {rootFolders.length > 0 ? (
                  <label>
                    <span style={{ marginRight: 6 }}>Target Root:</span>
                    <select
                      value={selectedRootFolder}
                      disabled={isStartingJob}
                      onChange={handleSelectedRootFolderChange}
                    >
                      {rootFolders.map((rf) => (
                        <option key={rf.id} value={rf.path}>
                          {rf.path}
                        </option>
                      ))}
                    </select>
                  </label>
                ) : null}

                <label
                  style={{ display: 'flex', alignItems: 'center', gap: 6 }}
                >
                  <input
                    type="checkbox"
                    checked={autoAddMissing}
                    disabled={isStartingJob}
                    onChange={handleAutoAddMissingChange}
                  />
                  <span>Auto-add missing platforms</span>
                </label>

                <SpinnerButton
                  kind={kinds.PRIMARY}
                  isSpinning={isStartingJob}
                  isDisabled={!trimmedScanPath}
                  onPress={handleStartScanAndImport}
                >
                  <Icon name={icons.ADD} />
                  Scan &amp; Import
                </SpinnerButton>

                <SpinnerButton
                  kind={kinds.DEFAULT}
                  isSpinning={isStartingJob}
                  isDisabled={!trimmedScanPath}
                  onPress={handleStartPreview}
                >
                  <Icon name={icons.REFRESH} />
                  Preview Only
                </SpinnerButton>
              </div>
            </div>
          ) : null}

          {!loadError && isReady && !latestJob ? (
            <Alert kind={kinds.INFO}>
              Select or browse for the base folder you want to scan, then click{' '}
              <strong>Scan &amp; Import</strong> to hash and import verified
              ROMs in the background (you can leave this page immediately). Use{' '}
              <strong>Preview Only</strong> to inspect a cached dry-run report
              before importing.
            </Alert>
          ) : null}

          {jobs.length > 0 ? (
            <div style={{ display: 'grid', gap: 12 }}>
              {jobs.map((job) => {
                const state = normalizeJobState(job.state);
                const active = isJobActive(job);
                const total = Math.max(
                  job.totalDiscoveredFiles,
                  job.processedCount
                );
                const pct =
                  total > 0
                    ? Math.min(
                        100,
                        Math.round((job.processedCount / total) * 100)
                      )
                    : 0;
                const scanResult = job.scanResult;
                const errorsExpanded = expandedErrorsJobId === job.jobId;

                return (
                  <div
                    key={job.jobId}
                    style={{
                      padding: 12,
                      borderRadius: 6,
                      border: '1px solid rgba(255,255,255,0.12)',
                      background: 'rgba(255,255,255,0.02)',
                      display: 'grid',
                      gap: 10,
                    }}
                  >
                    <div
                      style={{
                        display: 'flex',
                        justifyContent: 'space-between',
                        alignItems: 'flex-start',
                        gap: 12,
                        flexWrap: 'wrap',
                      }}
                    >
                      <div style={{ display: 'grid', gap: 4 }}>
                        <div>
                          <strong>{formatStateLabel(state, job.dryRun)}</strong>{' '}
                          <span style={{ fontSize: 12, opacity: 0.75 }}>
                            ({formatModeLabel(job.mode)}) — {job.folderPath}
                          </span>
                        </div>
                        {active ? (
                          <div style={{ fontSize: 12, opacity: 0.8 }}>
                            Running in the background — you can leave this page
                            at any time and games will appear in your library as
                            they are imported.
                          </div>
                        ) : null}
                      </div>

                      <div
                        style={{
                          display: 'flex',
                          gap: 8,
                          alignItems: 'center',
                        }}
                      >
                        {active ? (
                          <BoundSpinnerButton
                            value={job.jobId}
                            kind={kinds.DANGER}
                            isSpinning={isCancellingJob}
                            onPressValue={cancelJob}
                          >
                            Cancel
                          </BoundSpinnerButton>
                        ) : (
                          <BoundButton
                            value={job.jobId}
                            kind={kinds.DEFAULT}
                            isDisabled={isDismissingJob}
                            onPressValue={dismissJob}
                          >
                            Dismiss
                          </BoundButton>
                        )}
                      </div>
                    </div>

                    {active ? (
                      <div style={{ display: 'grid', gap: 6 }}>
                        <div
                          style={{
                            height: 8,
                            borderRadius: 4,
                            background: 'rgba(255,255,255,0.1)',
                            overflow: 'hidden',
                          }}
                        >
                          <div
                            style={{
                              width: `${pct}%`,
                              height: '100%',
                              background: 'var(--primaryColor, #35c5f4)',
                              transition: 'width 0.25s ease',
                            }}
                          />
                        </div>
                        <div style={{ fontSize: 12, opacity: 0.85 }}>
                          {job.processedCount} / {total > 0 ? total : '?'}{' '}
                          processed ({pct}%) —{' '}
                          {job.dryRun
                            ? `${job.verifiedCount} verified`
                            : `${job.importedCount} imported`}
                          , {job.skippedDuplicateCount} duplicate(s),{' '}
                          {job.skippedUnverifiedCount} unverified
                          {job.failedCount > 0
                            ? `, ${job.failedCount} failed`
                            : ''}
                        </div>
                        {job.currentFile ? (
                          <div style={{ fontSize: 12, opacity: 0.7 }}>
                            Current: {job.currentFile}
                          </div>
                        ) : null}
                      </div>
                    ) : null}

                    {!active && !job.dryRun ? (
                      <Alert kind={getJobAlertKind(state, job.failedCount)}>
                        {job.message ||
                          `Imported ${job.importedCount} verified ROM(s). Skipped ${job.skippedDuplicateCount} duplicate(s) and ${job.skippedUnverifiedCount} unverified file(s).`}
                        {job.platformsProvisionedCount > 0
                          ? ` Added ${job.platformsProvisionedCount} new platform(s).`
                          : ''}
                        {job.failedCount > 0
                          ? ` ${job.failedCount} failed.`
                          : ''}
                      </Alert>
                    ) : null}

                    {job.errors && job.errors.length > 0 ? (
                      <div style={{ fontSize: 12 }}>
                        <BoundButton
                          value={errorsExpanded ? null : job.jobId}
                          kind={kinds.DEFAULT}
                          onPressValue={setExpandedErrorsJobId}
                        >
                          {errorsExpanded
                            ? 'Hide Errors'
                            : `Show Errors (${job.errors.length})`}
                        </BoundButton>
                        {errorsExpanded ? (
                          <div
                            style={{ marginTop: 8, display: 'grid', gap: 4 }}
                          >
                            {job.errors.slice(0, 50).map((err, idx) => (
                              <div
                                key={`${job.jobId}-err-${idx}`}
                                style={{ opacity: 0.85 }}
                              >
                                {err}
                              </div>
                            ))}
                            {job.errors.length > 50 ? (
                              <div style={{ opacity: 0.7 }}>
                                ...and {job.errors.length - 50} more error(s)
                              </div>
                            ) : null}
                          </div>
                        ) : null}
                      </div>
                    ) : null}

                    {!active && job.dryRun && scanResult ? (
                      <div style={{ display: 'grid', gap: 10 }}>
                        <Alert kind={kinds.INFO}>
                          Scanned{' '}
                          <strong>{scanResult.totalFilesScanned}</strong>{' '}
                          file(s): <strong>{scanResult.verifiedCount}</strong>{' '}
                          verified, <strong>{scanResult.duplicateCount}</strong>{' '}
                          duplicate(s) skipped,{' '}
                          <strong>{scanResult.unverifiedCount}</strong>{' '}
                          unverified (left untouched).
                        </Alert>

                        {scanResult.verifiedCount > 0 ? (
                          <div>
                            <BoundSpinnerButton
                              value={job}
                              kind={kinds.PRIMARY}
                              isSpinning={isStartingJob}
                              onPressValue={handleImportFromPreview}
                            >
                              <Icon name={icons.ADD} />
                              {`Import ${scanResult.verifiedCount} Verified ROM(s)`}
                            </BoundSpinnerButton>
                          </div>
                        ) : null}

                        {scanResult.platforms.length > 0 ? (
                          <div style={{ display: 'grid', gap: 10 }}>
                            {scanResult.platforms.map((group) => {
                              const isExpanded =
                                expandedSlug ===
                                `${job.jobId}:${group.platformSlug}`;
                              return (
                                <div
                                  key={group.platformSlug}
                                  style={{
                                    padding: 12,
                                    borderRadius: 6,
                                    border: '1px solid rgba(255,255,255,0.1)',
                                    background: 'rgba(255,255,255,0.02)',
                                  }}
                                >
                                  <div
                                    style={{
                                      display: 'flex',
                                      justifyContent: 'space-between',
                                      alignItems: 'center',
                                      gap: 12,
                                    }}
                                  >
                                    <div>
                                      <strong>{group.platformName}</strong>{' '}
                                      {group.isNewPlatform ? (
                                        <span
                                          style={{ fontSize: 12, opacity: 0.8 }}
                                        >
                                          (New Platform — will auto-add)
                                        </span>
                                      ) : (
                                        <span
                                          style={{ fontSize: 12, opacity: 0.7 }}
                                        >
                                          (In Library)
                                        </span>
                                      )}
                                      <div
                                        style={{
                                          fontSize: 12,
                                          opacity: 0.8,
                                          marginTop: 4,
                                        }}
                                      >
                                        {group.verifiedCount} verified (
                                        {formatBytes(group.verifiedBytes)})
                                        {group.duplicateCount > 0
                                          ? ` • ${group.duplicateCount} duplicate(s) skipped`
                                          : ''}
                                      </div>
                                    </div>

                                    <BoundButton
                                      value={
                                        isExpanded
                                          ? null
                                          : `${job.jobId}:${group.platformSlug}`
                                      }
                                      kind={kinds.DEFAULT}
                                      onPressValue={setExpandedSlug}
                                    >
                                      {isExpanded
                                        ? 'Hide Files'
                                        : `Show Files (${group.items.length})`}
                                    </BoundButton>
                                  </div>

                                  {isExpanded ? (
                                    <div
                                      style={{ marginTop: 10, fontSize: 12 }}
                                    >
                                      {group.items.slice(0, 50).map((item) => (
                                        <div
                                          key={item.filePath}
                                          style={{
                                            padding: '4px 0',
                                            borderTop:
                                              '1px solid rgba(255,255,255,0.06)',
                                          }}
                                        >
                                          <strong>{item.fileName}</strong> →{' '}
                                          {item.regionFolder} / {item.gameName}{' '}
                                          ({item.reason})
                                        </div>
                                      ))}
                                      {group.items.length > 50 ? (
                                        <div
                                          style={{
                                            paddingTop: 6,
                                            opacity: 0.7,
                                          }}
                                        >
                                          ...and {group.items.length - 50} more
                                          file(s)
                                        </div>
                                      ) : null}
                                    </div>
                                  ) : null}
                                </div>
                              );
                            })}
                          </div>
                        ) : null}
                      </div>
                    ) : null}
                  </div>
                );
              })}
            </div>
          ) : null}
        </div>
      </PageContentBody>
    </PageContent>
  );
}

export default ImportPlatform;
