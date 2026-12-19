import React, { useCallback, useEffect, useMemo, useState } from 'react';
import { useParams } from 'react-router';
import Alert from 'Components/Alert';
import Icon from 'Components/Icon';
import Button from 'Components/Link/Button';
import SpinnerButton from 'Components/Link/SpinnerButton';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import PageContent from 'Components/Page/PageContent';
import PageContentBody from 'Components/Page/PageContentBody';
import PageHeading from 'Components/Page/PageHeading';
import useApiMutation from 'Helpers/Hooks/useApiMutation';
import { icons, kinds } from 'Helpers/Props';
import useImportFolders, {
  useImportFolder,
} from 'ImportFolder/useImportFolders';
import useRootFolders, { useRootFolder } from 'RootFolder/useRootFolders';
import formatBytes from 'Utilities/Number/formatBytes';
import translate from 'Utilities/String/translate';
import styles from './ImportPlatform.module.css';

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

function ImportPlatform() {
  const { rootFolderId: sourceFolderIdString = '' } = useParams<{
    rootFolderId: string;
  }>();
  const sourceFolderId = parseInt(sourceFolderIdString, 10);

  const {
    isFetching: importFoldersFetching,
    isFetched: importFoldersFetched,
    error: importFoldersError,
    data: importFolders,
  } = useImportFolders();

  const {
    isFetching: importFolderFetching,
    isFetched: importFolderFetched,
    error: importFolderError,
    data: detailedImportFolder,
  } = useImportFolder(sourceFolderId, false);

  const { data: fallbackRootFolder } = useRootFolder(
    sourceFolderId,
    false,
    Boolean(importFolderError)
  );

  const { data: rootFolders = [] } = useRootFolders();

  const isLoading =
    (importFoldersFetching && !importFoldersFetched && !detailedImportFolder) ||
    (importFolderFetching && !importFolderFetched && !detailedImportFolder);
  const isReady =
    importFoldersFetched || importFolderFetched || !!fallbackRootFolder;
  const loadError = importFolderError ?? importFoldersError;

  const path = useMemo(() => {
    const importFolder =
      detailedImportFolder ??
      importFolders.find((r) => r.id === sourceFolderId) ??
      fallbackRootFolder;

    return importFolder?.path ?? '';
  }, [detailedImportFolder, fallbackRootFolder, importFolders, sourceFolderId]);

  const [importMode, setImportMode] = useState<'Move' | 'Copy' | 'AdoptInPlace'>('Move');
  const [selectedRootFolder, setSelectedRootFolder] = useState<string>('');
  const [autoAddMissing, setAutoAddMissing] = useState(true);
  const [scanResult, setScanResult] = useState<SmartImportScanResult | null>(null);
  const [executeResult, setExecuteResult] = useState<SmartImportExecuteResult | null>(null);
  const [expandedSlug, setExpandedSlug] = useState<string | null>(null);

  useEffect(() => {
    if (!selectedRootFolder && rootFolders.length > 0) {
      setSelectedRootFolder(rootFolders[0].path);
    }
  }, [rootFolders, selectedRootFolder]);

  const {
    mutate: runSmartScan,
    isPending: isScanning,
    error: scanError,
  } = useApiMutation<SmartImportScanResult, { folderPath: string }>({
    path: '/import/smart/scan',
    method: 'POST',
    mutationOptions: {
      onSuccess: (data) => {
        setScanResult(data);
        setExecuteResult(null);
      },
    },
  });

  const {
    mutate: runSmartExecute,
    isPending: isImporting,
    error: importError,
  } = useApiMutation<
    SmartImportExecuteResult,
    {
      folderPath: string;
      rootFolderPath: string;
      mode: string;
      autoAddMissingPlatforms: boolean;
    }
  >({
    path: '/import/smart/execute',
    method: 'POST',
    mutationOptions: {
      onSuccess: (data) => {
        setExecuteResult(data);
        if (path) {
          runSmartScan({ folderPath: path });
        }
      },
    },
  });

  useEffect(() => {
    if (isReady && path && !scanResult && !isScanning) {
      runSmartScan({ folderPath: path });
    }
  }, [isReady, path, scanResult, isScanning, runSmartScan]);

  const handleRescan = useCallback(() => {
    if (path) {
      runSmartScan({ folderPath: path });
    }
  }, [path, runSmartScan]);

  const handleImportAll = useCallback(() => {
    if (!path) {
      return;
    }

    runSmartExecute({
      folderPath: path,
      rootFolderPath: selectedRootFolder,
      mode: importMode,
      autoAddMissingPlatforms: autoAddMissing,
    });
  }, [path, selectedRootFolder, importMode, autoAddMissing, runSmartExecute]);

  return (
    <PageContent title={translate('ImportPlatform')}>
      <PageContentBody>
        <div className={styles.content}>
          <PageHeading
            scope="Hash-First Smart Import"
            title={path ? path : translate('ImportPlatform')}
          />

          {isLoading ? <LoadingIndicator /> : null}

          {!isLoading && !!loadError ? (
            <Alert kind={kinds.DANGER}>
              Failed to load import source folder
            </Alert>
          ) : null}

          {!!scanError ? (
            <Alert kind={kinds.DANGER}>
              Failed to scan folder with hash index.
            </Alert>
          ) : null}

          {!!importError ? (
            <Alert kind={kinds.DANGER}>
              Failed to execute hash-first import.
            </Alert>
          ) : null}

          {executeResult ? (
            <div style={{ marginBottom: 16 }}>
              <Alert kind={executeResult.failedCount > 0 ? kinds.WARNING : kinds.SUCCESS}>
                Imported <strong>{executeResult.importedCount}</strong> verified ROM(s)
                {executeResult.platformsProvisionedCount > 0
                  ? ` across ${executeResult.platformsProvisionedCount} newly added platform(s)`
                  : ''}
                . Skipped {executeResult.skippedDuplicateCount} duplicate(s) and{' '}
                {executeResult.skippedUnverifiedCount} unverified file(s).
                {executeResult.failedCount > 0
                  ? ` ${executeResult.failedCount} failed.`
                  : ''}
              </Alert>
            </div>
          ) : null}

          {!loadError && isReady && path ? (
            <div
              style={{
                display: 'flex',
                flexWrap: 'wrap',
                gap: 12,
                alignItems: 'center',
                marginBottom: 16,
                padding: 12,
                borderRadius: 6,
                background: 'rgba(255,255,255,0.03)',
              }}
            >
              <label>
                <span style={{ marginRight: 6 }}>Mode:</span>
                <select
                  value={importMode}
                  disabled={isScanning || isImporting}
                  onChange={(e) =>
                    setImportMode(e.target.value as 'Move' | 'Copy' | 'AdoptInPlace')
                  }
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
                    disabled={isScanning || isImporting}
                    onChange={(e) => setSelectedRootFolder(e.target.value)}
                  >
                    {rootFolders.map((rf) => (
                      <option key={rf.id} value={rf.path}>
                        {rf.path}
                      </option>
                    ))}
                  </select>
                </label>
              ) : null}

              <label style={{ display: 'flex', alignItems: 'center', gap: 6 }}>
                <input
                  type="checkbox"
                  checked={autoAddMissing}
                  disabled={isScanning || isImporting}
                  onChange={(e) => setAutoAddMissing(e.target.checked)}
                />
                <span>Auto-add missing platforms</span>
              </label>

              <SpinnerButton
                kind={kinds.DEFAULT}
                isSpinning={isScanning}
                isDisabled={isImporting}
                onPress={handleRescan}
              >
                <Icon name={icons.REFRESH} />
                {isScanning ? 'Scanning...' : 'Scan with Hash Index'}
              </SpinnerButton>

              {scanResult && scanResult.verifiedCount > 0 ? (
                <SpinnerButton
                  kind={kinds.PRIMARY}
                  isSpinning={isImporting}
                  isDisabled={isScanning}
                  onPress={handleImportAll}
                >
                  <Icon name={icons.ADD} />
                  {isImporting
                    ? 'Importing...'
                    : `Import ${scanResult.verifiedCount} Verified ROM(s)`}
                </SpinnerButton>
              ) : null}
            </div>
          ) : null}

          {isScanning && !scanResult ? <LoadingIndicator /> : null}

          {scanResult ? (
            <div>
              <Alert kind={kinds.INFO}>
                Scanned <strong>{scanResult.totalFilesScanned}</strong> file(s):{' '}
                <strong>{scanResult.verifiedCount}</strong> verified,{' '}
                <strong>{scanResult.duplicateCount}</strong> duplicate(s) skipped,{' '}
                <strong>{scanResult.unverifiedCount}</strong> unverified (left untouched).
              </Alert>

              {scanResult.platforms.length > 0 ? (
                <div style={{ display: 'grid', gap: 10, marginTop: 12 }}>
                  {scanResult.platforms.map((group) => {
                    const isExpanded = expandedSlug === group.platformSlug;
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
                              <span style={{ fontSize: 12, opacity: 0.8 }}>
                                (New Platform — will auto-add)
                              </span>
                            ) : (
                              <span style={{ fontSize: 12, opacity: 0.7 }}>
                                (In Library)
                              </span>
                            )}
                            <div style={{ fontSize: 12, opacity: 0.8, marginTop: 4 }}>
                              {group.verifiedCount} verified ({formatBytes(group.verifiedBytes)})
                              {group.duplicateCount > 0
                                ? ` • ${group.duplicateCount} duplicate(s) skipped`
                                : ''}
                            </div>
                          </div>

                          <Button
                            kind={kinds.DEFAULT}
                            onPress={() =>
                              setExpandedSlug(isExpanded ? null : group.platformSlug)
                            }
                          >
                            {isExpanded ? 'Hide Files' : `Show Files (${group.items.length})`}
                          </Button>
                        </div>

                        {isExpanded ? (
                          <div style={{ marginTop: 10, fontSize: 12 }}>
                            {group.items.slice(0, 50).map((item) => (
                              <div
                                key={item.filePath}
                                style={{
                                  padding: '4px 0',
                                  borderTop: '1px solid rgba(255,255,255,0.06)',
                                }}
                              >
                                <strong>{item.fileName}</strong> → {item.regionFolder} /{' '}
                                {item.gameName} ({item.reason})
                              </div>
                            ))}
                            {group.items.length > 50 ? (
                              <div style={{ paddingTop: 6, opacity: 0.7 }}>
                                ...and {group.items.length - 50} more file(s)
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
      </PageContentBody>
    </PageContent>
  );
}

export default ImportPlatform;
