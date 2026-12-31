import React, { useCallback, useEffect, useMemo, useState } from 'react';
import QueueDetailsProvider from 'Activity/Queue/Details/QueueDetailsProvider';
import { SelectProvider, useSelect } from 'App/Select/SelectContext';
import CommandNames from 'Commands/CommandNames';
import { useCommandExecuting, useExecuteCommand } from 'Commands/useCommands';
import Alert from 'Components/Alert';
import SelectInput, { SelectInputOption } from 'Components/Form/SelectInput';
import TextInput from 'Components/Form/TextInput';
import Button from 'Components/Link/Button';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import FilterMenu from 'Components/Menu/FilterMenu';
import ConfirmModal from 'Components/Modal/ConfirmModal';
import PageContent from 'Components/Page/PageContent';
import PageContentBody from 'Components/Page/PageContentBody';
import PageHeading from 'Components/Page/PageHeading';
import PageMessage from 'Components/Page/PageMessage';
import { OverflowDivider } from 'Components/Page/Toolbar/Overflow';
import PageToolbar from 'Components/Page/Toolbar/PageToolbar';
import PageToolbarSeparator from 'Components/Page/Toolbar/PageToolbarSeparator';
import PageToolbarSpacer from 'Components/Page/Toolbar/PageToolbarSpacer';
import ToolbarItem from 'Components/Page/Toolbar/ToolbarItem';
import Table from 'Components/Table/Table';
import TableBody from 'Components/Table/TableBody';
import TableOptionsModal from 'Components/Table/TableOptions/TableOptionsModal';
import TablePager from 'Components/Table/TablePager';
import { Filter } from 'Filters/Filter';
import { useCustomFiltersList } from 'Filters/useCustomFilters';
import Game from 'Game/Game';
import { useToggleGamesMonitored } from 'Game/useGame';
import { align, icons, kinds, sizes } from 'Helpers/Props';
import { SortDirection } from 'Helpers/Props/sortDirections';
import InteractiveImportModal from 'InteractiveImport/InteractiveImportModal';
import usePlatform from 'Platform/usePlatform';
import { CheckInputChanged, InputChanged } from 'typings/inputs';
import { TableOptionsChangePayload } from 'typings/Table';
import getFilterValue from 'Utilities/Filter/getFilterValue';
import selectUniqueIds from 'Utilities/Object/selectUniqueIds';
import {
  registerPagePopulator,
  unregisterPagePopulator,
} from 'Utilities/pagePopulator';
import translate from 'Utilities/String/translate';
import toWantedSearchCommandBody from 'Wanted/toWantedSearchCommandBody';
import MissingFilterModal from './MissingFilterModal';
import {
  setMissingOption,
  setMissingOptions,
  setMissingSort,
  useMissingOptions,
} from './missingOptionsStore';
import MissingRow from './MissingRow';
import useMissing, { FILTERS, useFilters } from './useMissing';
import styles from './Missing.module.css';

function getMonitoredValue(
  filters: Filter[],
  selectedFilterKey: string | number
): boolean {
  return !!getFilterValue(filters, selectedFilterKey, 'monitored', false);
}

interface MissingContentProps {
  filteredRecords: Game[];
  platformOptions: SelectInputOption[];
  selectedPlatformId: string;
  searchQuery: string;
  onPlatformChange: (change: InputChanged<string>) => void;
  onSearchChange: (change: InputChanged<string>) => void;
  onClearInlineFilters: () => void;
}

function MissingContent({
  filteredRecords,
  platformOptions,
  selectedPlatformId,
  searchQuery,
  onPlatformChange,
  onSearchChange,
  onClearInlineFilters,
}: MissingContentProps) {
  const executeCommand = useExecuteCommand();

  const {
    records,
    totalPages,
    totalRecords,
    error,
    isFetching,
    isLoading,
    page,
    goToPage,
    refetch,
    filters: activeFilters,
  } = useMissing();

  const hasInlineFilters = Boolean(selectedPlatformId || searchQuery.trim());

  const { columns, pageSize, sortKey, sortDirection, selectedFilterKey } =
    useMissingOptions();

  const filters = useFilters();
  const customFilters = useCustomFiltersList('wanted.missing');

  const isSearchingForAllGames = useCommandExecuting(
    CommandNames.MissingGameSearch
  );
  const isSearchingForSelectedGames = useCommandExecuting(
    CommandNames.GameSearch
  );

  const {
    allSelected,
    allUnselected,
    anySelected,
    getSelectedIds,
    selectAll,
    unselectAll,
  } = useSelect<Game>();

  const [isConfirmSearchAllModalOpen, setIsConfirmSearchAllModalOpen] =
    useState(false);

  const [isInteractiveImportModalOpen, setIsInteractiveImportModalOpen] =
    useState(false);

  const { toggleGamesMonitored, isToggling } = useToggleGamesMonitored([
    '/wanted/missing',
  ]);

  const isShowingMonitored = getMonitoredValue(FILTERS, selectedFilterKey);
  const isSearchingForGames =
    isSearchingForAllGames || isSearchingForSelectedGames;

  const gameIds = useMemo(() => {
    return selectUniqueIds<Game, number>(filteredRecords, 'id');
  }, [filteredRecords]);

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

  const handleSearchSelectedPress = useCallback(() => {
    executeCommand(
      {
        name: CommandNames.GameSearch,
        gameIds: getSelectedIds(),
      },
      () => {
        refetch();
      }
    );
  }, [getSelectedIds, executeCommand, refetch]);

  const handleSearchAllPress = useCallback(() => {
    setIsConfirmSearchAllModalOpen(true);
  }, []);

  const handleConfirmSearchAllMissingModalClose = useCallback(() => {
    setIsConfirmSearchAllModalOpen(false);
  }, []);

  const handleSearchAllMissingConfirmed = useCallback(() => {
    executeCommand(
      toWantedSearchCommandBody(CommandNames.MissingGameSearch, activeFilters),
      () => {
        refetch();
      }
    );

    setIsConfirmSearchAllModalOpen(false);
  }, [activeFilters, executeCommand, refetch]);

  const handleToggleSelectedPress = useCallback(() => {
    toggleGamesMonitored({
      gameIds: getSelectedIds(),
      monitored: !isShowingMonitored,
    });
  }, [isShowingMonitored, getSelectedIds, toggleGamesMonitored]);

  const handleInteractiveImportPress = useCallback(() => {
    setIsInteractiveImportModalOpen(true);
  }, []);

  const handleInteractiveImportModalClose = useCallback(() => {
    setIsInteractiveImportModalOpen(false);
  }, []);

  const handleFilterSelect = useCallback((filterKey: number | string) => {
    setMissingOption('selectedFilterKey', filterKey);
  }, []);

  const handleSortPress = useCallback(
    (sortKey: string, sortDirection?: SortDirection) => {
      setMissingSort({
        sortKey,
        sortDirection,
      });
    },
    []
  );

  const handleTableOptionChange = useCallback(
    (payload: TableOptionsChangePayload) => {
      setMissingOptions(payload);

      if (payload.pageSize) {
        goToPage(1);
      }
    },
    [goToPage]
  );

  const [isTableOptionsModalOpen, setIsTableOptionsModalOpen] = useState(false);

  const handleTableOptionsPress = useCallback(() => {
    setIsTableOptionsModalOpen(true);
  }, []);

  const handleTableOptionsModalClose = useCallback(() => {
    setIsTableOptionsModalOpen(false);
  }, []);

  useEffect(() => {
    const repopulate = () => {
      refetch();
    };

    registerPagePopulator(repopulate, [
      'seriesUpdated',
      'romFileUpdated',
      'romFileDeleted',
    ]);

    return () => {
      unregisterPagePopulator(repopulate);
    };
  }, [refetch]);

  return (
    <QueueDetailsProvider gameIds={gameIds}>
      <PageContent title={translate('Missing')}>
        <PageToolbar>
          <ToolbarItem
            id="search"
            priority={1}
            groupId="left-a"
            label={
              anySelected ? translate('SearchSelected') : translate('SearchAll')
            }
            iconName={icons.SEARCH}
            isDisabled={isSearchingForGames}
            isSpinning={isSearchingForGames}
            onPress={
              anySelected ? handleSearchSelectedPress : handleSearchAllPress
            }
          />

          <OverflowDivider groupId="left-a">
            <PageToolbarSeparator />
          </OverflowDivider>

          <ToolbarItem
            id="toggle-monitored"
            priority={1}
            groupId="left-b"
            label={
              isShowingMonitored
                ? translate('UnmonitorSelected')
                : translate('MonitorSelected')
            }
            iconName={icons.MONITORED}
            isDisabled={!anySelected}
            isSpinning={isToggling}
            onPress={handleToggleSelectedPress}
          />

          <OverflowDivider groupId="left-b">
            <PageToolbarSeparator />
          </OverflowDivider>

          <ToolbarItem
            id="manual-import"
            priority={1}
            groupId="left-c"
            label={translate('ManualImport')}
            iconName={icons.INTERACTIVE}
            onPress={handleInteractiveImportPress}
          />

          <PageToolbarSpacer />

          <ToolbarItem
            id="options"
            priority={2}
            groupId="right"
            label={translate('Options')}
            iconName={icons.TABLE}
            onPress={handleTableOptionsPress}
          />

          <ToolbarItem id="filter" pinned={true}>
            <FilterMenu
              alignMenu={align.RIGHT}
              selectedFilterKey={selectedFilterKey}
              filters={filters}
              customFilters={customFilters}
              filterModalConnectorComponent={MissingFilterModal}
              onFilterSelect={handleFilterSelect}
            />
          </ToolbarItem>
        </PageToolbar>

        <PageContentBody>
          <PageHeading
            scope={translate('Wanted')}
            title={translate('Missing')}
          />

          {isFetching && isLoading ? <LoadingIndicator /> : null}

          {!isFetching && error ? (
            <Alert kind={kinds.DANGER}>{translate('MissingLoadError')}</Alert>
          ) : null}

          {!isLoading && !error && (records.length > 0 || hasInlineFilters) ? (
            <div className={styles.filterBar}>
              <div className={styles.searchWrapper}>
                <TextInput
                  name="missingSearch"
                  value={searchQuery}
                  placeholder="Filter missing games by title..."
                  onChange={onSearchChange}
                />
              </div>

              <div className={styles.platformSelectWrapper}>
                <SelectInput<string>
                  name="missingPlatformFilter"
                  value={selectedPlatformId}
                  values={platformOptions}
                  onChange={onPlatformChange}
                />
              </div>

              {hasInlineFilters ? (
                <>
                  <Button
                    kind={kinds.DEFAULT}
                    size={sizes.SMALL}
                    onPress={onClearInlineFilters}
                  >
                    {translate('Clear')}
                  </Button>
                  <span className={styles.filterMeta}>
                    {`Showing ${filteredRecords.length} of ${records.length}`}
                  </span>
                </>
              ) : null}
            </div>
          ) : null}

          {!isLoading && !error && !records.length ? (
            <PageMessage>{translate('MissingNoItems')}</PageMessage>
          ) : null}

          {!isLoading &&
          !error &&
          records.length > 0 &&
          !filteredRecords.length ? (
            <PageMessage>
              No missing games match the current filter.
            </PageMessage>
          ) : null}

          {!isLoading && !error && !!filteredRecords.length ? (
            <div>
              <Table
                selectAll={true}
                allSelected={allSelected}
                allUnselected={allUnselected}
                columns={columns}
                pageSize={pageSize}
                sortKey={sortKey}
                sortDirection={sortDirection}
                onTableOptionChange={handleTableOptionChange}
                onSelectAllChange={handleSelectAllChange}
                onSortPress={handleSortPress}
              >
                <TableBody>
                  {filteredRecords.map((item) => {
                    return (
                      <MissingRow key={item.id} columns={columns} {...item} />
                    );
                  })}
                </TableBody>
              </Table>

              <TablePager
                page={page}
                totalPages={totalPages}
                totalRecords={totalRecords}
                isFetching={isFetching}
                onPageSelect={goToPage}
              />

              <ConfirmModal
                isOpen={isConfirmSearchAllModalOpen}
                kind={kinds.DANGER}
                title={translate('SearchForAllMissingGames')}
                message={
                  <div>
                    <div>
                      {translate('SearchForAllMissingGamesConfirmationCount', {
                        totalRecords,
                      })}
                    </div>
                    <div>{translate('MassSearchCancelWarning')}</div>
                  </div>
                }
                confirmLabel={translate('Search')}
                onConfirm={handleSearchAllMissingConfirmed}
                onCancel={handleConfirmSearchAllMissingModalClose}
              />
            </div>
          ) : null}
        </PageContentBody>

        <InteractiveImportModal
          isOpen={isInteractiveImportModalOpen}
          onModalClose={handleInteractiveImportModalClose}
        />

        <TableOptionsModal
          isOpen={isTableOptionsModalOpen}
          columns={columns}
          pageSize={pageSize}
          onTableOptionChange={handleTableOptionChange}
          onModalClose={handleTableOptionsModalClose}
        />
      </PageContent>
    </QueueDetailsProvider>
  );
}

function Missing() {
  const { records } = useMissing();
  const { data: platforms = [], seriesMap } = usePlatform();
  const [selectedPlatformId, setSelectedPlatformId] = useState('');
  const [searchQuery, setSearchQuery] = useState('');

  const platformOptions = useMemo<SelectInputOption[]>(() => {
    const sorted = [...platforms].sort((a, b) =>
      a.title.localeCompare(b.title)
    );

    return [
      { key: '', value: 'All Platforms' },
      ...sorted.map((platform) => ({
        key: String(platform.id),
        value: platform.title,
      })),
    ];
  }, [platforms]);

  const filteredRecords = useMemo(() => {
    const platformIdNum = selectedPlatformId
      ? Number(selectedPlatformId)
      : null;
    const normalizedQuery = searchQuery.trim().toLowerCase();

    if (!platformIdNum && !normalizedQuery) {
      return records;
    }

    return records.filter((item) => {
      if (platformIdNum && item.platformId !== platformIdNum) {
        return false;
      }

      if (normalizedQuery) {
        const titleMatch = item.title?.toLowerCase().includes(normalizedQuery);
        const platformTitle =
          seriesMap.get(item.platformId)?.title?.toLowerCase() ?? '';
        const platformMatch = platformTitle.includes(normalizedQuery);

        if (!titleMatch && !platformMatch) {
          return false;
        }
      }

      return true;
    });
  }, [records, selectedPlatformId, searchQuery, seriesMap]);

  const handlePlatformChange = useCallback(
    ({ value }: InputChanged<string>) => {
      setSelectedPlatformId(String(value ?? ''));
    },
    []
  );

  const handleSearchChange = useCallback(({ value }: InputChanged<string>) => {
    setSearchQuery(String(value ?? ''));
  }, []);

  const handleClearInlineFilters = useCallback(() => {
    setSelectedPlatformId('');
    setSearchQuery('');
  }, []);

  return (
    <SelectProvider<Game> items={filteredRecords}>
      <MissingContent
        filteredRecords={filteredRecords}
        platformOptions={platformOptions}
        selectedPlatformId={selectedPlatformId}
        searchQuery={searchQuery}
        onPlatformChange={handlePlatformChange}
        onSearchChange={handleSearchChange}
        onClearInlineFilters={handleClearInlineFilters}
      />
    </SelectProvider>
  );
}

export default Missing;
