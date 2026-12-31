import classNames from 'classnames';
import { cloneDeep, without } from 'lodash';
import React, { useCallback, useEffect, useMemo, useState } from 'react';
import { SelectProvider, useSelect } from 'App/Select/SelectContext';
import CommandNames from 'Commands/CommandNames';
import { useExecuteCommand } from 'Commands/useCommands';
import SelectInput, { SelectInputOption } from 'Components/Form/SelectInput';
import Icon from 'Components/Icon';
import Button from 'Components/Link/Button';
import SpinnerButton from 'Components/Link/SpinnerButton';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import Menu from 'Components/Menu/Menu';
import MenuButton from 'Components/Menu/MenuButton';
import MenuContent from 'Components/Menu/MenuContent';
import SelectedMenuItem from 'Components/Menu/SelectedMenuItem';
import ConfirmModal from 'Components/Modal/ConfirmModal';
import ModalBody from 'Components/Modal/ModalBody';
import ModalContent from 'Components/Modal/ModalContent';
import ModalFooter from 'Components/Modal/ModalFooter';
import ModalHeader from 'Components/Modal/ModalHeader';
import Column from 'Components/Table/Column';
import Table from 'Components/Table/Table';
import TableBody from 'Components/Table/TableBody';
import usePrevious from 'Helpers/Hooks/usePrevious';
import { align, icons, kinds, scrollDirections } from 'Helpers/Props';
import { SortDirection } from 'Helpers/Props/sortDirections';
import SelectGameModal from 'InteractiveImport/Game/SelectGameModal';
import { SelectedGame } from 'InteractiveImport/Game/SelectGameModalContent';
import ImportMode from 'InteractiveImport/ImportMode';
import SelectIndexerFlagsModal from 'InteractiveImport/IndexerFlags/SelectIndexerFlagsModal';
import InteractiveImport, {
  InteractiveImportCommandOptions,
} from 'InteractiveImport/InteractiveImport';
import {
  setInteractiveImportOption,
  setInteractiveImportSort,
  useInteractiveImportOptions,
} from 'InteractiveImport/interactiveImportOptionsStore';
import SelectLanguageModal from 'InteractiveImport/Language/SelectLanguageModal';
import SelectPlatformModal from 'InteractiveImport/Platform/SelectPlatformModal';
import SelectRegionModal from 'InteractiveImport/Region/SelectRegionModal';
import ReleaseType from 'InteractiveImport/ReleaseType';
import SelectReleaseTypeModal from 'InteractiveImport/ReleaseType/SelectReleaseTypeModal';
import useInteractiveImport, {
  useReprocessInteractiveImportItems,
  useUpdateInteractiveImportItem,
  useUpdateInteractiveImportItems,
} from 'InteractiveImport/useInteractiveImport';
import Language from 'Language/Language';
import Series from 'Platform/Platform';
import { RomFile } from 'RomFile/RomFile';
import { useDeleteRomFiles, useUpdateRomFiles } from 'RomFile/useRomFiles';
import { SortCallback } from 'typings/callbacks';
import { CheckInputChanged } from 'typings/inputs';
import getErrorMessage from 'Utilities/Object/getErrorMessage';
import translate from 'Utilities/String/translate';
import InteractiveImportRow from './InteractiveImportRow';
import {
  areCompanionDiscFiles,
  COLUMNS,
  filterExistingFilesStore,
  importModeOptions,
  isSameRomFile,
  OnSelectedChangeCallback,
  SelectType,
} from './interactiveImportUtils';
import styles from './InteractiveImportModalContent.module.css';

export interface InteractiveImportModalContentProps {
  downloadIds?: string[];
  platformId?: number;
  regionNumber?: number;
  showSeries?: boolean;
  allowSeriesChange?: boolean;
  showDelete?: boolean;
  showImportMode?: boolean;
  showFilterExistingFiles?: boolean;
  title?: string;
  folder?: string;
  sortKey?: string;
  sortDirection?: string;
  initialSortKey?: string;
  initialSortDirection?: string;
  modalTitle: string;
  onModalClose(): void;
}

interface InteractiveImportModalContentInnerProps
  extends InteractiveImportModalContentProps {
  filteredItems: InteractiveImport[];
  searchQuery: string;
  platformFilter: string;
  rejectedOrUnmatchedOnly: boolean;
  onSearchQueryChange: (value: string) => void;
  onPlatformFilterChange: (value: string) => void;
  onToggleRejectedOrUnmatchedOnly: () => void;
  onResetFilters: () => void;
}

function InteractiveImportModalContentInner(
  props: InteractiveImportModalContentInnerProps
) {
  const {
    downloadIds,
    platformId,
    regionNumber,
    allowSeriesChange = true,
    showSeries = true,
    showFilterExistingFiles = false,
    showDelete = false,
    showImportMode = true,
    title,
    folder,
    initialSortKey,
    initialSortDirection,
    modalTitle,
    onModalClose,
    filteredItems,
    searchQuery,
    platformFilter,
    rejectedOrUnmatchedOnly,
    onSearchQueryChange,
    onPlatformFilterChange,
    onToggleRejectedOrUnmatchedOnly,
    onResetFilters,
  } = props;

  const filterExistingFiles = filterExistingFilesStore((state) => state);
  const [reprocessingItems, setReprocessingItems] = useState<Set<number>>(
    new Set()
  );

  const {
    isFetching,
    isFetched: isPopulated,
    error,
    data,
    originalItems,
  } = useInteractiveImport({
    downloadIds,
    platformId,
    regionNumber,
    folder,
    filterExistingFiles,
  });

  const { sortKey, sortDirection, importMode } = useInteractiveImportOptions();

  const { updateInteractiveImportItem } = useUpdateInteractiveImportItem();
  const { updateInteractiveImportItems } = useUpdateInteractiveImportItems();

  const { reprocessInteractiveImportItems, isReprocessing } =
    useReprocessInteractiveImportItems();

  const wasReprocessing = usePrevious(isReprocessing);

  const items = data;

  const { isDeleting, deleteRomFiles, deleteError } = useDeleteRomFiles();

  const { updateRomFiles } = useUpdateRomFiles();

  const [invalidRowsSelected, setInvalidRowsSelected] = useState<number[]>([]);
  const [withoutRomFileIdRowsSelected, setWithoutRomFileIdRowsSelected] =
    useState<number[]>([]);
  const [selectModalOpen, setSelectModalOpen] = useState<SelectType | null>(
    null
  );
  const [isConfirmDeleteModalOpen, setIsConfirmDeleteModalOpen] =
    useState(false);
  const [interactiveImportErrorMessage, setInteractiveImportErrorMessage] =
    useState<string | null>(null);
  const previousIsDeleting = usePrevious(isDeleting);
  const executeCommand = useExecuteCommand();

  const {
    allSelected,
    allUnselected,
    selectAll,
    unselectAll,
    toggleSelected,
    useSelectedIds,
  } = useSelect<InteractiveImport>();

  const columns: Column[] = useMemo(() => {
    const result: Column[] = cloneDeep(COLUMNS);

    if (!showSeries) {
      const platformColumn = result.find((c) => c.name === 'platform');

      if (platformColumn) {
        platformColumn.isVisible = false;
      }
    }

    const showIndexerFlags = items.some((item) => item.indexerFlags);

    if (!showIndexerFlags) {
      const indexerFlagsColumn = result.find((c) => c.name === 'indexerFlags');

      if (indexerFlagsColumn) {
        indexerFlagsColumn.isVisible = false;
      }
    }

    return result;
  }, [showSeries, items]);

  const selectedIds = useSelectedIds();

  const bulkSelectOptions = useMemo(() => {
    const { seasonSelectDisabled, gameSelectDisabled } = items.reduce(
      (acc, item) => {
        if (!selectedIds.includes(item.id)) {
          return acc;
        }

        const lastSelectedSeason = acc.lastSelectedSeason;

        acc.seasonSelectDisabled ||= !item.series;
        acc.gameSelectDisabled ||=
          item.regionNumber === undefined ||
          (lastSelectedSeason >= 0 && item.regionNumber !== lastSelectedSeason);
        acc.lastSelectedSeason = item.regionNumber ?? -1;

        return acc;
      },
      {
        seasonSelectDisabled: false,
        gameSelectDisabled: false,
        lastSelectedSeason: -1,
      }
    );

    const options: SelectInputOption[] = [
      {
        key: 'select',
        value: translate('SelectDropdown'),
        disabled: true,
      },
      {
        key: 'region',
        value: translate('SelectRegion'),
        disabled: seasonSelectDisabled,
      },
      {
        key: 'game',
        value: translate('SelectGames'),
        disabled: gameSelectDisabled,
      },
      {
        key: 'language',
        value: translate('SelectLanguage'),
      },
      {
        key: 'indexerFlags',
        value: translate('SelectIndexerFlags'),
      },
      {
        key: 'releaseType',
        value: translate('SelectReleaseType'),
      },
    ];

    if (allowSeriesChange) {
      options.splice(1, 0, {
        key: 'platform',
        value: translate('SelectPlatform'),
      });
    }

    return options;
  }, [allowSeriesChange, items, selectedIds]);

  useEffect(
    () => {
      if (initialSortKey) {
        const sortDirection: SortDirection =
          (initialSortDirection as SortDirection) || 'ascending';

        setInteractiveImportSort({
          sortKey: initialSortKey,
          sortDirection,
        });
      }
    },
    // eslint-disable-next-line react-hooks/exhaustive-deps
    []
  );

  useEffect(() => {
    if (!isDeleting && previousIsDeleting && !deleteError) {
      onModalClose();
    }
  }, [previousIsDeleting, isDeleting, deleteError, onModalClose]);

  const handleSelectAllChange = useCallback(
    ({ value }: CheckInputChanged) => {
      if (value) {
        selectAll();
      } else {
        unselectAll();
      }
    },
    [selectAll, unselectAll]
  );

  const handleSelectedChange = useCallback<OnSelectedChangeCallback>(
    ({ id, value, hasRomFileId, shiftKey = false }) => {
      toggleSelected({
        id,
        isSelected: value,
        shiftKey,
      });

      setWithoutRomFileIdRowsSelected(
        hasRomFileId || !value
          ? without(withoutRomFileIdRowsSelected, id as number)
          : [...withoutRomFileIdRowsSelected, id as number]
      );
    },
    [
      withoutRomFileIdRowsSelected,
      setWithoutRomFileIdRowsSelected,
      toggleSelected,
    ]
  );

  const handleValidRowChange = useCallback(
    (id: number, isValid: boolean) => {
      if (isValid && invalidRowsSelected.includes(id)) {
        setInvalidRowsSelected(without(invalidRowsSelected, id));
      } else if (!isValid && !invalidRowsSelected.includes(id)) {
        setInvalidRowsSelected([...invalidRowsSelected, id]);
      }
    },
    [invalidRowsSelected, setInvalidRowsSelected]
  );

  const handleDeleteSelectedPress = useCallback(() => {
    setIsConfirmDeleteModalOpen(true);
  }, [setIsConfirmDeleteModalOpen]);

  const handleConfirmDelete = useCallback(() => {
    setIsConfirmDeleteModalOpen(false);

    const romFileIds = items.reduce((acc: number[], item) => {
      if (selectedIds.indexOf(item.id) > -1 && item.romFileId) {
        acc.push(item.romFileId);
      }

      return acc;
    }, []);

    deleteRomFiles({ romFileIds });
  }, [items, selectedIds, setIsConfirmDeleteModalOpen, deleteRomFiles]);

  const handleConfirmDeleteModalClose = useCallback(() => {
    setIsConfirmDeleteModalOpen(false);
  }, [setIsConfirmDeleteModalOpen]);

  const handleImportSelectedPress = useCallback(() => {
    const finalImportMode =
      downloadIds || !showImportMode ? 'auto' : importMode;

    const existingFiles: Partial<RomFile>[] = [];
    const files: InteractiveImportCommandOptions[] = [];

    if (finalImportMode === 'chooseImportMode') {
      setInteractiveImportErrorMessage(
        translate('InteractiveImportNoImportMode')
      );

      return;
    }

    const selectedPathsByGameId = new Map<number, string[]>();
    let hasDuplicateGames = false;

    for (const item of items) {
      const isSelected = selectedIds.indexOf(item.id) > -1;

      if (isSelected) {
        const {
          downloadId,
          series,
          regionNumber,
          games,
          releaseGroup,
          quality,
          languages,
          indexerFlags,
          romFileId,
          releaseType,
        } = item;

        if (!series) {
          setInteractiveImportErrorMessage(
            translate('InteractiveImportNoPlatform')
          );
          return;
        }

        if (isNaN(regionNumber)) {
          setInteractiveImportErrorMessage(
            translate('InteractiveImportNoRegion')
          );
          return;
        }

        if (!games || !games.length) {
          setInteractiveImportErrorMessage(
            translate('InteractiveImportNoGame')
          );
          return;
        }

        if (!languages) {
          setInteractiveImportErrorMessage(
            translate('InteractiveImportNoLanguage')
          );
          return;
        }

        for (const game of games) {
          const existingPaths = selectedPathsByGameId.get(game.id) ?? [];
          selectedPathsByGameId.set(game.id, [...existingPaths, item.path]);
        }

        const originalItem = romFileId
          ? originalItems.find((i) => i.id === item.id)
          : undefined;

        if (romFileId && isSameRomFile(item, originalItem)) {
          existingFiles.push({
            id: romFileId,
            releaseGroup,
            quality,
            languages,
            indexerFlags,
            releaseType,
          });
        } else {
          files.push({
            path: item.path,
            folderName: item.folderName,
            platformId: series.id,
            gameIds: games.map((e) => e.id),
            releaseGroup,
            quality,
            languages,
            indexerFlags,
            releaseType,
            downloadId,
            romFileId,
          });
        }
      }
    }

    for (const paths of selectedPathsByGameId.values()) {
      if (paths.length > 1 && !areCompanionDiscFiles(paths)) {
        hasDuplicateGames = true;
        break;
      }
    }

    if (hasDuplicateGames) {
      setInteractiveImportErrorMessage(
        translate('InteractiveImportDuplicateGames')
      );

      return;
    }

    setInteractiveImportErrorMessage(null);

    let shouldClose = false;

    if (existingFiles.length) {
      updateRomFiles(existingFiles);

      shouldClose = true;
    }

    if (files.length) {
      executeCommand({
        name: CommandNames.ManualImport,
        files,
        importMode: finalImportMode,
        priority: 'high',
      });

      shouldClose = true;
    }

    if (shouldClose) {
      onModalClose();
    }
  }, [
    downloadIds,
    showImportMode,
    importMode,
    items,
    originalItems,
    selectedIds,
    onModalClose,
    executeCommand,
    updateRomFiles,
  ]);

  const handleSetInteractiveImportMode = useCallback(
    ({ importMode }: { importMode: ImportMode }) => {
      setInteractiveImportOption('importMode', importMode);
    },
    []
  );

  const handleSortPress = useCallback<SortCallback>(
    (sortKey, sortDirection) => {
      setInteractiveImportSort({ sortKey, sortDirection });
    },
    []
  );

  const handleFilterExistingFilesChange = useCallback(
    (value: string | undefined) => {
      const filter = value !== 'all';
      filterExistingFilesStore.setState(filter);
    },
    []
  );

  const handleImportModeChange = useCallback<
    ({ value }: { value: ImportMode }) => void
  >(
    ({ value }) => {
      handleSetInteractiveImportMode({ importMode: value });
    },
    [handleSetInteractiveImportMode]
  );

  const handleSelectModalSelect = useCallback<
    ({ value }: { value: SelectType }) => void
  >(
    ({ value }) => {
      setSelectModalOpen(value);
    },
    [setSelectModalOpen]
  );

  const handleSelectModalClose = useCallback(() => {
    setSelectModalOpen(null);
  }, [setSelectModalOpen]);

  const handleReprocessItems = useCallback(
    (ids: number[]) => {
      setReprocessingItems((prev) => {
        const newSet = new Set(prev);

        ids.forEach((id) => newSet.add(id));

        return newSet;
      });

      reprocessInteractiveImportItems(ids);
    },
    [reprocessInteractiveImportItems]
  );

  const handleSeriesSelect = useCallback(
    (series: Series) => {
      const updates = {
        series,
        regionNumber: undefined,
        games: [],
      };

      updateInteractiveImportItems(selectedIds, updates);

      handleReprocessItems(selectedIds);
      setSelectModalOpen(null);
    },
    [
      selectedIds,
      updateInteractiveImportItems,
      setSelectModalOpen,
      handleReprocessItems,
    ]
  );

  const handleSeasonSelect = useCallback(
    (regionNumber: number) => {
      const updates = {
        regionNumber,
        games: [],
      };

      updateInteractiveImportItems(selectedIds, updates);
      handleReprocessItems(selectedIds);

      setSelectModalOpen(null);
    },
    [
      selectedIds,
      setSelectModalOpen,
      updateInteractiveImportItems,
      handleReprocessItems,
    ]
  );

  const handleGamesSelect = useCallback(
    (selectedGames: SelectedGame[]) => {
      selectedGames.forEach(({ id, games }) => {
        updateInteractiveImportItem(id, { games });
      });

      const selectedIds = selectedGames.map(({ id }) => id);
      handleReprocessItems(selectedIds);
      setSelectModalOpen(null);
    },
    [updateInteractiveImportItem, setSelectModalOpen, handleReprocessItems]
  );

  const handleLanguagesSelect = useCallback(
    (newLanguages: Language[]) => {
      updateInteractiveImportItems(selectedIds, { languages: newLanguages });

      handleReprocessItems(selectedIds);
      setSelectModalOpen(null);
    },
    [
      selectedIds,
      updateInteractiveImportItems,
      setSelectModalOpen,
      handleReprocessItems,
    ]
  );

  const handleIndexerFlagsSelect = useCallback(
    (indexerFlags: number) => {
      updateInteractiveImportItems(selectedIds, { indexerFlags });

      handleReprocessItems(selectedIds);
      setSelectModalOpen(null);
    },
    [
      selectedIds,
      updateInteractiveImportItems,
      setSelectModalOpen,
      handleReprocessItems,
    ]
  );

  const handleReleaseTypeSelect = useCallback(
    (releaseType: string) => {
      updateInteractiveImportItems(selectedIds, {
        releaseType: releaseType as ReleaseType,
      });

      handleReprocessItems(selectedIds);
      setSelectModalOpen(null);
    },
    [
      selectedIds,
      updateInteractiveImportItems,
      setSelectModalOpen,
      handleReprocessItems,
    ]
  );

  const platformFilterOptions = useMemo(() => {
    const platformMap = new Map<number, string>();
    let hasUnmatchedPlatform = false;

    items.forEach((item) => {
      if (item.series) {
        platformMap.set(item.series.id, item.series.title);
      } else {
        hasUnmatchedPlatform = true;
      }
    });

    const sortedPlatforms = Array.from(platformMap.entries()).sort((a, b) =>
      a[1].localeCompare(b[1])
    );

    const options: { key: string; value: string }[] = [
      { key: 'all', value: 'All Platforms' },
      ...sortedPlatforms.map(([id, title]) => ({
        key: String(id),
        value: title,
      })),
    ];

    if (hasUnmatchedPlatform) {
      options.push({ key: 'unmatched', value: 'Unmatched Platform' });
    }

    return options;
  }, [items]);

  const hasActiveFilters =
    Boolean(searchQuery.trim()) ||
    platformFilter !== 'all' ||
    rejectedOrUnmatchedOnly;

  const handleSearchInputChange = useCallback(
    (e: React.ChangeEvent<HTMLInputElement>) => {
      onSearchQueryChange(e.target.value);
    },
    [onSearchQueryChange]
  );

  const handleClearSearch = useCallback(() => {
    onSearchQueryChange('');
  }, [onSearchQueryChange]);

  const handlePlatformSelectChange = useCallback(
    (e: React.ChangeEvent<HTMLSelectElement>) => {
      onPlatformFilterChange(e.target.value);
    },
    [onPlatformFilterChange]
  );

  const orderedSelectedIds = items.reduce((acc: number[], file) => {
    if (selectedIds.includes(file.id)) {
      acc.push(file.id);
    }

    return acc;
  }, []);

  const selectedItem = selectedIds.length
    ? items.find((file) => file.id === selectedIds[0])
    : null;

  const errorMessage = getErrorMessage(
    error,
    translate('InteractiveImportLoadError')
  );

  useEffect(() => {
    if (!isReprocessing && wasReprocessing) {
      setReprocessingItems(new Set());
    }
  }, [isReprocessing, wasReprocessing]);

  return (
    <ModalContent onModalClose={onModalClose}>
      <ModalHeader>
        {modalTitle} - {title || folder}
      </ModalHeader>

      <ModalBody scrollDirection={scrollDirections.BOTH}>
        {showFilterExistingFiles ? (
          <div className={styles.filterContainer}>
            <Menu alignMenu={align.RIGHT}>
              <MenuButton>
                <Icon name={icons.FILTER} size={22} />

                <div className={styles.filterText}>
                  {filterExistingFiles
                    ? translate('UnmappedFilesOnly')
                    : translate('AllFiles')}
                </div>
              </MenuButton>

              <MenuContent>
                <SelectedMenuItem
                  name="all"
                  isSelected={!filterExistingFiles}
                  onPress={handleFilterExistingFilesChange}
                >
                  {translate('AllFiles')}
                </SelectedMenuItem>

                <SelectedMenuItem
                  name="new"
                  isSelected={filterExistingFiles}
                  onPress={handleFilterExistingFilesChange}
                >
                  {translate('UnmappedFilesOnly')}
                </SelectedMenuItem>
              </MenuContent>
            </Menu>
          </div>
        ) : null}

        {isFetching ? <LoadingIndicator /> : null}

        {error ? <div>{errorMessage}</div> : null}

        {isPopulated && !!items.length && !isFetching ? (
          <div className={styles.quickFilterToolbar}>
            <div className={styles.searchInputWrapper}>
              <Icon
                className={styles.searchIcon}
                name={icons.SEARCH}
                size={13}
              />
              <input
                type="text"
                className={styles.searchInput}
                placeholder="Filter files, platforms, or games..."
                aria-label="Filter import files"
                value={searchQuery}
                onChange={handleSearchInputChange}
              />
              {searchQuery ? (
                <button
                  type="button"
                  className={styles.searchClearButton}
                  title="Clear search"
                  aria-label="Clear search"
                  onClick={handleClearSearch}
                >
                  <Icon name={icons.CLOSE} size={12} />
                </button>
              ) : null}
            </div>

            {platformFilterOptions.length > 1 ? (
              <select
                className={styles.platformFilterSelect}
                aria-label="Filter by platform"
                value={platformFilter}
                onChange={handlePlatformSelectChange}
              >
                {platformFilterOptions.map((opt) => (
                  <option key={opt.key} value={opt.key}>
                    {opt.value}
                  </option>
                ))}
              </select>
            ) : null}

            <button
              type="button"
              className={classNames(
                styles.filterTogglePill,
                rejectedOrUnmatchedOnly && styles.filterTogglePillActive
              )}
              aria-pressed={rejectedOrUnmatchedOnly}
              onClick={onToggleRejectedOrUnmatchedOnly}
            >
              Rejected / Unmatched Only
            </button>

            {hasActiveFilters ? (
              <span className={styles.filterCount}>
                Showing {filteredItems.length} of {items.length}
              </span>
            ) : null}
          </div>
        ) : null}

        {isPopulated &&
        !!items.length &&
        !isFetching &&
        filteredItems.length ? (
          <Table
            columns={columns}
            horizontalScroll={true}
            selectAll={true}
            allSelected={allSelected}
            allUnselected={allUnselected}
            sortKey={sortKey}
            sortDirection={sortDirection}
            onSortPress={handleSortPress}
            onSelectAllChange={handleSelectAllChange}
          >
            <TableBody>
              {filteredItems.map((item) => {
                return (
                  <InteractiveImportRow
                    key={item.id}
                    {...item}
                    allowSeriesChange={allowSeriesChange}
                    columns={columns}
                    modalTitle={modalTitle}
                    isReprocessing={reprocessingItems.has(item.id)}
                    onReprocessItems={handleReprocessItems}
                    onSelectedChange={handleSelectedChange}
                    onValidRowChange={handleValidRowChange}
                  />
                );
              })}
            </TableBody>
          </Table>
        ) : null}

        {isPopulated &&
        !!items.length &&
        !isFetching &&
        !filteredItems.length ? (
          <div className={styles.emptyFilterState}>
            <span>No files match the current filters.</span>
            <Button size="small" onPress={onResetFilters}>
              Clear Filters
            </Button>
          </div>
        ) : null}

        {isPopulated && !items.length && !isFetching
          ? translate('InteractiveImportNoFilesFound')
          : null}
      </ModalBody>

      <ModalFooter className={styles.footer}>
        <div className={styles.leftButtons}>
          {showDelete ? (
            <SpinnerButton
              className={styles.deleteButton}
              kind={kinds.DANGER}
              isSpinning={isDeleting}
              isDisabled={
                !selectedIds.length || !!withoutRomFileIdRowsSelected.length
              }
              onPress={handleDeleteSelectedPress}
            >
              {translate('Delete')}
            </SpinnerButton>
          ) : null}

          {!downloadIds && showImportMode ? (
            <SelectInput
              className={styles.importMode}
              name="importMode"
              value={importMode}
              values={importModeOptions}
              onChange={handleImportModeChange}
            />
          ) : null}

          <SelectInput
            className={styles.bulkSelect}
            name="select"
            value="select"
            values={bulkSelectOptions}
            isDisabled={!selectedIds.length}
            onChange={handleSelectModalSelect}
          />
        </div>

        <div className={styles.rightButtons}>
          {interactiveImportErrorMessage ? (
            <span className={styles.errorMessage}>
              {interactiveImportErrorMessage}
            </span>
          ) : null}

          <Button onPress={onModalClose}>Cancel</Button>

          <Button
            kind={kinds.SUCCESS}
            isDisabled={!selectedIds.length || !!invalidRowsSelected.length}
            onPress={handleImportSelectedPress}
          >
            {folder ? translate('Apply') : translate('Import')}
          </Button>
        </div>
      </ModalFooter>

      <SelectPlatformModal
        isOpen={selectModalOpen === 'platform'}
        modalTitle={modalTitle}
        onSeriesSelect={handleSeriesSelect}
        onModalClose={handleSelectModalClose}
      />

      <SelectRegionModal
        isOpen={selectModalOpen === 'region'}
        platformId={selectedItem?.series?.id}
        modalTitle={modalTitle}
        onSeasonSelect={handleSeasonSelect}
        onModalClose={handleSelectModalClose}
      />

      <SelectGameModal
        isOpen={selectModalOpen === 'game'}
        selectedIds={orderedSelectedIds}
        platformId={selectedItem?.series?.id}
        regionNumber={selectedItem?.regionNumber}
        modalTitle={modalTitle}
        onGamesSelect={handleGamesSelect}
        onModalClose={handleSelectModalClose}
      />

      <SelectLanguageModal
        isOpen={selectModalOpen === 'language'}
        languageIds={[0]}
        modalTitle={modalTitle}
        onLanguagesSelect={handleLanguagesSelect}
        onModalClose={handleSelectModalClose}
      />

      <SelectIndexerFlagsModal
        isOpen={selectModalOpen === 'indexerFlags'}
        indexerFlags={0}
        modalTitle={modalTitle}
        onIndexerFlagsSelect={handleIndexerFlagsSelect}
        onModalClose={handleSelectModalClose}
      />

      <SelectReleaseTypeModal
        isOpen={selectModalOpen === 'releaseType'}
        releaseType="unknown"
        modalTitle={modalTitle}
        onReleaseTypeSelect={handleReleaseTypeSelect}
        onModalClose={handleSelectModalClose}
      />

      <ConfirmModal
        isOpen={isConfirmDeleteModalOpen}
        kind={kinds.DANGER}
        title={translate('DeleteSelectedRomFiles')}
        message={translate('DeleteSelectedRomFilesHelpText')}
        confirmLabel={translate('Delete')}
        onConfirm={handleConfirmDelete}
        onCancel={handleConfirmDeleteModalClose}
      />
    </ModalContent>
  );
}

function InteractiveImportModalContent(
  props: InteractiveImportModalContentProps
) {
  const filterExistingFiles = filterExistingFilesStore((state) => state);
  const [searchQuery, setSearchQuery] = useState('');
  const [platformFilter, setPlatformFilter] = useState<string>('all');
  const [rejectedOrUnmatchedOnly, setRejectedOrUnmatchedOnly] = useState(false);

  const { downloadIds, platformId, regionNumber, folder } = props;
  const { data } = useInteractiveImport({
    downloadIds,
    platformId,
    regionNumber,
    folder,
    filterExistingFiles,
  });

  const filteredItems = useMemo(() => {
    const needle = searchQuery.trim().toLowerCase();

    return data.filter((item) => {
      if (rejectedOrUnmatchedOnly) {
        const isRejectedOrUnmatched =
          item.rejections.length > 0 ||
          !item.series ||
          !item.games ||
          item.games.length === 0;

        if (!isRejectedOrUnmatched) {
          return false;
        }
      }

      if (platformFilter !== 'all') {
        if (platformFilter === 'unmatched') {
          if (item.series) {
            return false;
          }
        } else if (String(item.series?.id ?? '') !== platformFilter) {
          return false;
        }
      }

      if (needle) {
        const gamesText = (item.games ?? []).map((g) => g.title).join(' ');
        const haystack = `${item.relativePath ?? ''} ${item.name ?? ''} ${
          item.series?.title ?? ''
        } ${gamesText}`.toLowerCase();

        if (!haystack.includes(needle)) {
          return false;
        }
      }

      return true;
    });
  }, [data, searchQuery, platformFilter, rejectedOrUnmatchedOnly]);

  const handleToggleRejectedOrUnmatchedOnly = useCallback(() => {
    setRejectedOrUnmatchedOnly((prev) => !prev);
  }, []);

  const handleResetFilters = useCallback(() => {
    setSearchQuery('');
    setPlatformFilter('all');
    setRejectedOrUnmatchedOnly(false);
  }, []);

  return (
    <SelectProvider<InteractiveImport> items={filteredItems}>
      <InteractiveImportModalContentInner
        {...props}
        filteredItems={filteredItems}
        searchQuery={searchQuery}
        platformFilter={platformFilter}
        rejectedOrUnmatchedOnly={rejectedOrUnmatchedOnly}
        onSearchQueryChange={setSearchQuery}
        onPlatformFilterChange={setPlatformFilter}
        onToggleRejectedOrUnmatchedOnly={handleToggleRejectedOrUnmatchedOnly}
        onResetFilters={handleResetFilters}
      />
    </SelectProvider>
  );
}

export default InteractiveImportModalContent;
