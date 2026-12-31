import classNames from 'classnames';
import React, { useCallback, useEffect, useMemo, useState } from 'react';
import CommandNames from 'Commands/CommandNames';
import { useExecuteCommand } from 'Commands/useCommands';
import Alert from 'Components/Alert';
import Label from 'Components/Label';
import Button from 'Components/Link/Button';
import SpinnerButton from 'Components/Link/SpinnerButton';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import Modal from 'Components/Modal/Modal';
import ModalBody from 'Components/Modal/ModalBody';
import ModalContent from 'Components/Modal/ModalContent';
import ModalFooter from 'Components/Modal/ModalFooter';
import ModalHeader from 'Components/Modal/ModalHeader';
import useApiMutation from 'Helpers/Hooks/useApiMutation';
import useApiQuery from 'Helpers/Hooks/useApiQuery';
import { kinds, sizes } from 'Helpers/Props';
import { usePlatformIndex } from 'Platform/usePlatform';
import formatBytes from 'Utilities/Number/formatBytes';
import styles from './LibraryTriageDrawer.module.css';

export type LibraryTriageCategory =
  | 'Unverified'
  | 'Duplicate'
  | 'Misfiled'
  | 'Corrupt'
  | 'CompressionMismatch'
  | 'unverified'
  | 'duplicate'
  | 'misfiled'
  | 'corrupt'
  | 'compressionmismatch'
  | number;

export interface LibraryTriageItem {
  filePath: string;
  relativePath: string;
  fileName: string;
  size: number;
  category: LibraryTriageCategory;
  reason: string;
  crc32?: string | null;
  sha1?: string | null;
  chdSha1?: string | null;
  isIgnored: boolean;
  duplicateOfRomFileId?: number | null;
  duplicateOfRelativePath?: string | null;
  suggestedPlatformId?: number | null;
  suggestedPlatformName?: string | null;
  suggestedPlatformSlug?: string | null;
  suggestedPlatformCatalogId?: number | null;
  suggestedGameName?: string | null;
  romFileId?: number | null;
}

export interface LibraryTriageScanResult {
  platformId: number;
  platformTitle: string;
  platformSlug: string;
  platformPath: string;
  totalUnmappedCount: number;
  duplicateCount: number;
  misfiledCount: number;
  unverifiedCount: number;
  corruptCount: number;
  compressionMismatchCount?: number;
  ignoredCount: number;
  reclaimableBytes: number;
  items: LibraryTriageItem[];
}

export interface LibraryTriageActionResult {
  processedCount: number;
  skippedCount: number;
  failedCount: number;
  bytesReclaimed: number;
  errors: string[];
}

type CategoryKey =
  | 'all'
  | 'Misfiled'
  | 'Duplicate'
  | 'Unverified'
  | 'Corrupt'
  | 'CompressionMismatch'
  | 'Ignored';

function normalizeCategory(
  category: LibraryTriageCategory
): 'Misfiled' | 'Duplicate' | 'Unverified' | 'Corrupt' | 'CompressionMismatch' {
  const normalized =
    typeof category === 'string' ? category.trim().toLowerCase() : category;

  if (normalized === 1 || normalized === 'duplicate') {
    return 'Duplicate';
  }

  if (normalized === 2 || normalized === 'misfiled') {
    return 'Misfiled';
  }

  if (normalized === 3 || normalized === 'corrupt') {
    return 'Corrupt';
  }

  if (normalized === 4 || normalized === 'compressionmismatch') {
    return 'CompressionMismatch';
  }

  return 'Unverified';
}

function getCategoryBadgeKind(
  category:
    | 'Misfiled'
    | 'Duplicate'
    | 'Unverified'
    | 'Corrupt'
    | 'CompressionMismatch'
) {
  switch (category) {
    case 'Misfiled':
    case 'CompressionMismatch':
      return kinds.INFO;
    case 'Duplicate':
      return kinds.WARNING;
    case 'Corrupt':
      return kinds.DANGER;
    default:
      return kinds.DEFAULT;
  }
}

export interface LibraryTriageDrawerProps {
  isOpen: boolean;
  platformId: number;
  platformTitle: string;
  onModalClose: () => void;
}

interface TriageItemActionsProps {
  item: LibraryTriageItem;
  isBusy: boolean;
  selectedTargetId: number;
  otherPlatforms: Array<{ id: number; title: string }>;
  onMoveTargetChange: (e: React.ChangeEvent<HTMLSelectElement>) => void;
  onMoveSingle: (item: LibraryTriageItem, targetPlatformId?: number) => void;
  onAddAndMove: (
    payload: { targetPlatformSlug: string; filePaths: string[] },
    options: { onSuccess: (res: LibraryTriageActionResult) => void }
  ) => void;
  onActionComplete: (prefix: string, res: LibraryTriageActionResult) => void;
  onIgnoreSingle: (filePath: string, ignored: boolean) => void;
  onDeleteSingle: (filePath: string) => void;
}

function TriageItemActions({
  item,
  isBusy,
  selectedTargetId,
  otherPlatforms,
  onMoveTargetChange,
  onMoveSingle,
  onAddAndMove,
  onActionComplete,
  onIgnoreSingle,
  onDeleteSingle,
}: TriageItemActionsProps) {
  const handleMoveSuggestedPress = useCallback(() => {
    onMoveSingle(item, item.suggestedPlatformId ?? undefined);
  }, [item, onMoveSingle]);

  const handleAddAndMovePress = useCallback(() => {
    onAddAndMove(
      {
        targetPlatformSlug: item.suggestedPlatformSlug ?? '',
        filePaths: [item.filePath],
      },
      {
        onSuccess: (res) =>
          onActionComplete(
            `Added ${
              item.suggestedPlatformName ?? item.suggestedPlatformSlug
            } & moved file`,
            res
          ),
      }
    );
  }, [item, onActionComplete, onAddAndMove]);

  const handleMoveSelectedPress = useCallback(() => {
    onMoveSingle(item, selectedTargetId);
  }, [item, onMoveSingle, selectedTargetId]);

  const handleIgnorePress = useCallback(() => {
    onIgnoreSingle(item.filePath, !item.isIgnored);
  }, [item.filePath, item.isIgnored, onIgnoreSingle]);

  const handleDeletePress = useCallback(() => {
    onDeleteSingle(item.filePath);
  }, [item.filePath, onDeleteSingle]);

  return (
    <div className={styles.itemActions}>
      {item.suggestedPlatformId ? (
        <Button
          kind={kinds.PRIMARY}
          size={sizes.SMALL}
          isDisabled={isBusy}
          onPress={handleMoveSuggestedPress}
        >
          Move to {item.suggestedPlatformName}
        </Button>
      ) : null}

      {!item.suggestedPlatformId && item.suggestedPlatformSlug ? (
        <Button
          kind={kinds.PRIMARY}
          size={sizes.SMALL}
          isDisabled={isBusy}
          onPress={handleAddAndMovePress}
        >
          Add {item.suggestedPlatformName ?? item.suggestedPlatformSlug} &amp;
          Move
        </Button>
      ) : null}

      {!item.suggestedPlatformId && !item.suggestedPlatformSlug ? (
        <>
          <select
            className={styles.moveSelect}
            value={selectedTargetId || ''}
            data-file-path={item.filePath}
            onChange={onMoveTargetChange}
          >
            <option value="">Move to platform...</option>
            {otherPlatforms.map((p) => (
              <option key={p.id} value={p.id}>
                {p.title}
              </option>
            ))}
          </select>

          {selectedTargetId > 0 ? (
            <Button
              kind={kinds.DEFAULT}
              size={sizes.SMALL}
              isDisabled={isBusy}
              onPress={handleMoveSelectedPress}
            >
              Move
            </Button>
          ) : null}
        </>
      ) : null}

      <Button
        kind={kinds.DEFAULT}
        size={sizes.SMALL}
        isDisabled={isBusy}
        onPress={handleIgnorePress}
      >
        {item.isIgnored ? 'Unignore' : 'Ignore'}
      </Button>

      <Button
        kind={kinds.DANGER}
        size={sizes.SMALL}
        isDisabled={isBusy}
        onPress={handleDeletePress}
      >
        Delete
      </Button>
    </div>
  );
}

function LibraryTriageDrawer({
  isOpen,
  platformId,
  platformTitle,
  onModalClose,
}: LibraryTriageDrawerProps) {
  const [includeIgnored, setIncludeIgnored] = useState(false);
  const [activeTab, setActiveTab] = useState<CategoryKey>('all');
  const [searchQuery, setSearchQuery] = useState('');
  const [selectedPaths, setSelectedPaths] = useState<string[]>([]);
  const [moveTargets, setMoveTargets] = useState<Record<string, number>>({});
  const [actionBanner, setActionBanner] = useState<string | null>(null);
  const executeCommand = useExecuteCommand();

  const { data: allPlatforms = [] } = usePlatformIndex();

  const otherPlatforms = useMemo(() => {
    return allPlatforms
      .filter((p) => p.id !== platformId)
      .sort((a, b) => a.title.localeCompare(b.title));
  }, [allPlatforms, platformId]);

  const {
    data: scanResult,
    isFetching,
    error,
    refetch,
  } = useApiQuery<LibraryTriageScanResult>({
    path: `/platforms/${platformId}/triage?includeIgnored=${includeIgnored}`,
    queryOptions: {
      enabled: isOpen && platformId > 0,
    },
  });

  const { mutate: moveFiles, isPending: isMoving } = useApiMutation<
    LibraryTriageActionResult,
    { targetPlatformId: number; filePaths: string[] }
  >({
    path: `/platforms/${platformId}/triage/move`,
    method: 'POST',
  });

  const { mutate: autoMoveMisfiled, isPending: isAutoMoving } = useApiMutation<
    LibraryTriageActionResult,
    { filePaths?: string[] }
  >({
    path: `/platforms/${platformId}/triage/move-misfiled`,
    method: 'POST',
  });

  const { mutate: addAndMoveFiles, isPending: isAddingAndMoving } =
    useApiMutation<
      LibraryTriageActionResult,
      { targetPlatformSlug: string; filePaths: string[] }
    >({
      path: `/platforms/${platformId}/triage/add-and-move`,
      method: 'POST',
    });

  const { mutate: deleteFiles, isPending: isDeleting } = useApiMutation<
    LibraryTriageActionResult,
    { filePaths: string[] }
  >({
    path: `/platforms/${platformId}/triage/delete`,
    method: 'POST',
  });

  const { mutate: setIgnored, isPending: isIgnoring } = useApiMutation<
    LibraryTriageActionResult,
    { filePaths: string[]; ignored: boolean }
  >({
    path: `/platforms/${platformId}/triage/ignore`,
    method: 'POST',
  });

  useEffect(() => {
    if (!isOpen) {
      setSelectedPaths([]);
      setActionBanner(null);
    }
  }, [isOpen]);

  const filteredItems = useMemo(() => {
    const items = scanResult?.items ?? [];
    const needle = searchQuery.trim().toLowerCase();

    return items.filter((item) => {
      const cat = normalizeCategory(item.category);

      if (activeTab === 'Ignored') {
        if (!item.isIgnored) {
          return false;
        }
      } else if (activeTab !== 'all' && cat !== activeTab) {
        return false;
      }

      if (needle) {
        const hay = `${item.relativePath} ${item.reason} ${item.crc32 ?? ''} ${
          item.sha1 ?? ''
        } ${item.chdSha1 ?? ''}`.toLowerCase();

        if (!hay.includes(needle)) {
          return false;
        }
      }

      return true;
    });
  }, [scanResult?.items, activeTab, searchQuery]);

  const isBusy =
    isFetching ||
    isMoving ||
    isAutoMoving ||
    isAddingAndMoving ||
    isDeleting ||
    isIgnoring;

  const handleToggleSelectAll = useCallback(() => {
    const visiblePaths = filteredItems.map((i) => i.filePath);
    const allSelected =
      visiblePaths.length > 0 &&
      visiblePaths.every((p) => selectedPaths.includes(p));

    if (allSelected) {
      setSelectedPaths((prev) => prev.filter((p) => !visiblePaths.includes(p)));
    } else {
      setSelectedPaths((prev) =>
        Array.from(new Set([...prev, ...visiblePaths]))
      );
    }
  }, [filteredItems, selectedPaths]);

  const handleToggleItem = useCallback((filePath: string) => {
    setSelectedPaths((prev) =>
      prev.includes(filePath)
        ? prev.filter((p) => p !== filePath)
        : [...prev, filePath]
    );
  }, []);

  const handleActionComplete = useCallback(
    (verb: string, res: LibraryTriageActionResult) => {
      const reclaimed =
        res.bytesReclaimed > 0
          ? ` (${formatBytes(res.bytesReclaimed)} reclaimed)`
          : '';
      const errNote =
        res.errors.length > 0 ? ` • Errors: ${res.errors[0]}` : '';
      setActionBanner(
        `${verb}: ${res.processedCount} processed, ${res.skippedCount} skipped, ${res.failedCount} failed${reclaimed}${errNote}.`
      );
      setSelectedPaths([]);
      refetch();
    },
    [refetch]
  );

  const handleMoveAllMisfiled = useCallback(() => {
    autoMoveMisfiled(
      {},
      {
        onSuccess: (res) => handleActionComplete('Moved misfiled ROMs', res),
      }
    );
  }, [autoMoveMisfiled, handleActionComplete]);

  const handleDeleteAllDuplicates = useCallback(() => {
    const dupPaths = (scanResult?.items ?? [])
      .filter(
        (i) => normalizeCategory(i.category) === 'Duplicate' && !i.isIgnored
      )
      .map((i) => i.filePath);

    if (dupPaths.length === 0) {
      return;
    }

    deleteFiles(
      { filePaths: dupPaths },
      {
        onSuccess: (res) => handleActionComplete('Deleted duplicates', res),
      }
    );
  }, [scanResult?.items, deleteFiles, handleActionComplete]);

  const handleDeleteSelected = useCallback(() => {
    if (selectedPaths.length === 0) {
      return;
    }

    deleteFiles(
      { filePaths: selectedPaths },
      {
        onSuccess: (res) => handleActionComplete('Deleted selected files', res),
      }
    );
  }, [selectedPaths, deleteFiles, handleActionComplete]);

  const handleIgnoreSelected = useCallback(
    (ignored: boolean) => {
      if (selectedPaths.length === 0) {
        return;
      }

      setIgnored(
        { filePaths: selectedPaths, ignored },
        {
          onSuccess: (res) =>
            handleActionComplete(
              ignored ? 'Ignored files' : 'Unignored files',
              res
            ),
        }
      );
    },
    [selectedPaths, setIgnored, handleActionComplete]
  );

  const handleMoveSingle = useCallback(
    (item: LibraryTriageItem, explicitTargetId?: number) => {
      const targetId =
        explicitTargetId ??
        moveTargets[item.filePath] ??
        item.suggestedPlatformId ??
        0;

      if (!targetId) {
        return;
      }

      moveFiles(
        { targetPlatformId: targetId, filePaths: [item.filePath] },
        {
          onSuccess: (res) => handleActionComplete('Moved file', res),
        }
      );
    },
    [moveTargets, moveFiles, handleActionComplete]
  );

  const handleDeleteSingle = useCallback(
    (filePath: string) => {
      deleteFiles(
        { filePaths: [filePath] },
        {
          onSuccess: (res) => handleActionComplete('Deleted file', res),
        }
      );
    },
    [deleteFiles, handleActionComplete]
  );

  const handleIgnoreSingle = useCallback(
    (filePath: string, ignored: boolean) => {
      setIgnored(
        { filePaths: [filePath], ignored },
        {
          onSuccess: (res) =>
            handleActionComplete(
              ignored ? 'Ignored file' : 'Unignored file',
              res
            ),
        }
      );
    },
    [setIgnored, handleActionComplete]
  );

  const handleConvertAllCompression = useCallback(() => {
    executeCommand({
      name: CommandNames.ConvertPlatformCompression,
      platformId,
    });
    setActionBanner(
      'Queued background compression/decompression conversion for mismatched library files.'
    );
  }, [executeCommand, platformId]);

  const handleRescan = useCallback(async () => {
    const result = await refetch();
    const unmappedCount = result.data?.totalUnmappedCount ?? 0;
    setActionBanner(
      `Rescan complete: ${unmappedCount} unmapped file${
        unmappedCount === 1 ? '' : 's'
      } found.`
    );
  }, [refetch]);

  const handleTabButtonClick = useCallback(
    (e: React.MouseEvent<HTMLButtonElement>) => {
      const key = e.currentTarget.dataset.tab as CategoryKey | undefined;

      if (key) {
        if (key === 'Ignored' && !includeIgnored) {
          setIncludeIgnored(true);
        }

        setActiveTab(key);
      }
    },
    [includeIgnored]
  );

  const handleSearchQueryChange = useCallback(
    (e: React.ChangeEvent<HTMLInputElement>) => {
      setSearchQuery(e.target.value);
    },
    []
  );

  const handleIncludeIgnoredChange = useCallback(
    (e: React.ChangeEvent<HTMLInputElement>) => {
      setIncludeIgnored(e.target.checked);
    },
    []
  );

  const handleIgnoreSelectedPress = useCallback(() => {
    handleIgnoreSelected(true);
  }, [handleIgnoreSelected]);

  const handleItemCheckboxChange = useCallback(
    (e: React.ChangeEvent<HTMLInputElement>) => {
      const filePath = e.currentTarget.dataset.filePath;

      if (filePath) {
        handleToggleItem(filePath);
      }
    },
    [handleToggleItem]
  );

  const handleItemMoveTargetChange = useCallback(
    (e: React.ChangeEvent<HTMLSelectElement>) => {
      const filePath = e.currentTarget.dataset.filePath;

      if (filePath) {
        const nextId = Number(e.target.value);
        setMoveTargets((prev) => ({
          ...prev,
          [filePath]: nextId,
        }));
      }
    },
    []
  );

  const allVisibleSelected =
    filteredItems.length > 0 &&
    filteredItems.every((i) => selectedPaths.includes(i.filePath));

  return (
    <Modal isOpen={isOpen} size={sizes.EXTRA_LARGE} onModalClose={onModalClose}>
      {isOpen ? (
        <ModalContent onModalClose={onModalClose}>
          <ModalHeader>Library Triage — {platformTitle}</ModalHeader>

          <ModalBody>
            {actionBanner ? (
              <Alert kind={kinds.INFO}>{actionBanner}</Alert>
            ) : null}

            {error ? (
              <Alert kind={kinds.DANGER}>
                Failed to scan unmapped files for {platformTitle}.
              </Alert>
            ) : null}

            {scanResult ? (
              <>
                <div className={styles.summaryBar}>
                  <div className={styles.summaryCard}>
                    <div className={styles.summaryValue}>
                      {scanResult.totalUnmappedCount}
                    </div>
                    <div className={styles.summaryLabel}>Unmapped Files</div>
                  </div>
                  <div className={styles.summaryCard}>
                    <div className={styles.summaryValue}>
                      {scanResult.misfiledCount}
                    </div>
                    <div className={styles.summaryLabel}>Misfiled</div>
                  </div>
                  <div className={styles.summaryCard}>
                    <div className={styles.summaryValue}>
                      {scanResult.duplicateCount}
                    </div>
                    <div className={styles.summaryLabel}>
                      Duplicates ({formatBytes(scanResult.reclaimableBytes)})
                    </div>
                  </div>
                  <div className={styles.summaryCard}>
                    <div className={styles.summaryValue}>
                      {scanResult.unverifiedCount + scanResult.corruptCount}
                    </div>
                    <div className={styles.summaryLabel}>
                      Unverified / Corrupt
                    </div>
                  </div>
                  <div className={styles.summaryCard}>
                    <div className={styles.summaryValue}>
                      {scanResult.ignoredCount}
                    </div>
                    <div className={styles.summaryLabel}>Ignored</div>
                  </div>
                </div>

                <div className={styles.controlsRow}>
                  <div className={styles.tabs}>
                    {(
                      [
                        ['all', `All (${scanResult.totalUnmappedCount})`],
                        ['Misfiled', `Misfiled (${scanResult.misfiledCount})`],
                        [
                          'Duplicate',
                          `Duplicates (${scanResult.duplicateCount})`,
                        ],
                        [
                          'Unverified',
                          `Unverified (${scanResult.unverifiedCount})`,
                        ],
                        ['Corrupt', `Corrupt (${scanResult.corruptCount})`],
                        ...(scanResult.compressionMismatchCount
                          ? [
                              [
                                'CompressionMismatch',
                                `Compression (${scanResult.compressionMismatchCount})`,
                              ] as [CategoryKey, string],
                            ]
                          : []),
                        ['Ignored', `Ignored (${scanResult.ignoredCount})`],
                      ] as [CategoryKey, string][]
                    ).map(([key, label]) => (
                      <button
                        key={key}
                        type="button"
                        className={classNames(
                          styles.tabButton,
                          activeTab === key && styles.tabButtonActive
                        )}
                        data-tab={key}
                        onClick={handleTabButtonClick}
                      >
                        {label}
                      </button>
                    ))}
                  </div>

                  <div className={styles.filterTools}>
                    <input
                      type="text"
                      className={styles.searchInput}
                      placeholder="Filter path, reason, or hash..."
                      value={searchQuery}
                      onChange={handleSearchQueryChange}
                    />

                    <label className={styles.ignoredToggle}>
                      <input
                        type="checkbox"
                        checked={includeIgnored}
                        onChange={handleIncludeIgnoredChange}
                      />
                      Show Ignored
                    </label>
                  </div>
                </div>

                <div className={styles.bulkBar}>
                  <div className={styles.bulkLeft}>
                    <label className={styles.ignoredToggle}>
                      <input
                        type="checkbox"
                        checked={allVisibleSelected}
                        onChange={handleToggleSelectAll}
                      />
                      Select All ({selectedPaths.length} selected)
                    </label>
                  </div>

                  <div className={styles.bulkActions}>
                    {(scanResult.compressionMismatchCount ?? 0) > 0 ? (
                      <Button
                        kind={kinds.PRIMARY}
                        size={sizes.SMALL}
                        isDisabled={isBusy}
                        onPress={handleConvertAllCompression}
                      >
                        Convert All ({scanResult.compressionMismatchCount})
                      </Button>
                    ) : null}

                    {scanResult.misfiledCount > 0 ? (
                      <Button
                        kind={kinds.PRIMARY}
                        size={sizes.SMALL}
                        isDisabled={isBusy}
                        onPress={handleMoveAllMisfiled}
                      >
                        Move All Misfiled ({scanResult.misfiledCount})
                      </Button>
                    ) : null}

                    {scanResult.duplicateCount > 0 ? (
                      <Button
                        kind={kinds.WARNING}
                        size={sizes.SMALL}
                        isDisabled={isBusy}
                        onPress={handleDeleteAllDuplicates}
                      >
                        Delete All Duplicates ({scanResult.duplicateCount})
                      </Button>
                    ) : null}

                    <Button
                      kind={kinds.DANGER}
                      size={sizes.SMALL}
                      isDisabled={isBusy || selectedPaths.length === 0}
                      onPress={handleDeleteSelected}
                    >
                      Delete Selected
                    </Button>

                    <Button
                      kind={kinds.DEFAULT}
                      size={sizes.SMALL}
                      isDisabled={isBusy || selectedPaths.length === 0}
                      onPress={handleIgnoreSelectedPress}
                    >
                      Ignore Selected
                    </Button>
                  </div>
                </div>
              </>
            ) : null}

            {isFetching && !scanResult ? <LoadingIndicator /> : null}

            {!(isFetching && !scanResult) && filteredItems.length === 0 ? (
              <div className={styles.emptyState}>
                No unmapped, duplicate, misfiled, or corrupt ROM files found for
                this filter.
              </div>
            ) : null}

            {!(isFetching && !scanResult) && filteredItems.length > 0 ? (
              <div className={styles.itemList}>
                {filteredItems.map((item) => {
                  const category = normalizeCategory(item.category);
                  const selectedTargetId =
                    moveTargets[item.filePath] ?? item.suggestedPlatformId ?? 0;

                  return (
                    <div key={item.filePath} className={styles.itemRow}>
                      <div className={styles.itemMain}>
                        <input
                          type="checkbox"
                          checked={selectedPaths.includes(item.filePath)}
                          data-file-path={item.filePath}
                          onChange={handleItemCheckboxChange}
                        />

                        <div className={styles.itemInfo}>
                          <div className={styles.itemHeader}>
                            <Label kind={getCategoryBadgeKind(category)}>
                              {category}
                            </Label>
                            {item.isIgnored ? (
                              <Label kind={kinds.DEFAULT}>Ignored</Label>
                            ) : null}
                            <span className={styles.itemPath}>
                              {item.relativePath}
                            </span>
                            <span className={styles.itemSize}>
                              ({formatBytes(item.size)})
                            </span>
                          </div>

                          <div className={styles.itemReason}>{item.reason}</div>

                          <div className={styles.hashRow}>
                            {item.crc32 ? (
                              <span className={styles.hashChip}>
                                CRC32: {item.crc32}
                              </span>
                            ) : null}
                            {item.sha1 ? (
                              <span className={styles.hashChip}>
                                SHA-1: {item.sha1}
                              </span>
                            ) : null}
                            {item.chdSha1 ? (
                              <span className={styles.hashChip}>
                                CHD SHA-1: {item.chdSha1}
                              </span>
                            ) : null}
                          </div>
                        </div>
                      </div>

                      <TriageItemActions
                        item={item}
                        isBusy={isBusy}
                        selectedTargetId={selectedTargetId}
                        otherPlatforms={otherPlatforms}
                        onMoveTargetChange={handleItemMoveTargetChange}
                        onMoveSingle={handleMoveSingle}
                        onAddAndMove={addAndMoveFiles}
                        onActionComplete={handleActionComplete}
                        onIgnoreSingle={handleIgnoreSingle}
                        onDeleteSingle={handleDeleteSingle}
                      />
                    </div>
                  );
                })}
              </div>
            ) : null}
          </ModalBody>

          <ModalFooter>
            <SpinnerButton
              kind={kinds.DEFAULT}
              isSpinning={isFetching}
              isDisabled={isBusy}
              onPress={handleRescan}
            >
              {isFetching ? 'Rescanning...' : 'Rescan'}
            </SpinnerButton>

            <Button onPress={onModalClose}>Close</Button>
          </ModalFooter>
        </ModalContent>
      ) : null}
    </Modal>
  );
}

export default LibraryTriageDrawer;
