import React, { useCallback, useEffect, useMemo, useState } from 'react';
import Alert from 'Components/Alert';
import SelectInput, { SelectInputOption } from 'Components/Form/SelectInput';
import TextInput from 'Components/Form/TextInput';
import Button from 'Components/Link/Button';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import FilterMenu from 'Components/Menu/FilterMenu';
import PageContent from 'Components/Page/PageContent';
import PageContentBody from 'Components/Page/PageContentBody';
import PageHeading from 'Components/Page/PageHeading';
import PageMessage from 'Components/Page/PageMessage';
import PageToolbar from 'Components/Page/Toolbar/PageToolbar';
import PageToolbarSpacer from 'Components/Page/Toolbar/PageToolbarSpacer';
import ToolbarItem from 'Components/Page/Toolbar/ToolbarItem';
import Table from 'Components/Table/Table';
import TableBody from 'Components/Table/TableBody';
import TableOptionsModal from 'Components/Table/TableOptions/TableOptionsModal';
import TablePager from 'Components/Table/TablePager';
import { useCustomFiltersList } from 'Filters/useCustomFilters';
import useGames from 'Game/useGames';
import { align, icons, kinds, sizes } from 'Helpers/Props';
import { SortDirection } from 'Helpers/Props/sortDirections';
import usePlatform from 'Platform/usePlatform';
import HistoryItem from 'typings/History';
import { InputChanged } from 'typings/inputs';
import { TableOptionsChangePayload } from 'typings/Table';
import selectUniqueIds from 'Utilities/Object/selectUniqueIds';
import {
  registerPagePopulator,
  unregisterPagePopulator,
} from 'Utilities/pagePopulator';
import translate from 'Utilities/String/translate';
import HistoryFilterModal from './HistoryFilterModal';
import {
  setHistoryOption,
  setHistoryOptions,
  setHistorySort,
  useHistoryOptions,
} from './historyOptionsStore';
import HistoryRow from './HistoryRow';
import useHistory, { useFilters } from './useHistory';
import styles from './History.module.css';

function History() {
  const [selectedPlatformId, setSelectedPlatformId] = useState('');
  const [searchQuery, setSearchQuery] = useState('');

  const parsedPlatformId = selectedPlatformId
    ? Number(selectedPlatformId)
    : undefined;

  const {
    records,
    totalPages,
    totalRecords,
    error,
    isFetching,
    isFetched,
    isLoading,
    page,
    goToPage,
    refetch,
  } = useHistory(parsedPlatformId);

  const { columns, pageSize, sortKey, sortDirection, selectedFilterKey } =
    useHistoryOptions();

  const { data: platforms = [], seriesMap } = usePlatform();

  const gameIds = useMemo(() => {
    return selectUniqueIds<HistoryItem, number>(records, 'gameId');
  }, [records]);

  const {
    data: games = [],
    isFetching: isGamesFetching,
    isFetched: isGamesFetched,
    error: gamesError,
  } = useGames({ gameIds });

  const gameMap = useMemo(() => {
    return new Map(games.map((game) => [game.id, game]));
  }, [games]);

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
    const normalizedQuery = searchQuery.trim().toLowerCase();

    if (!normalizedQuery) {
      return records;
    }

    return records.filter((item) => {
      const sourceMatch = item.sourceTitle
        ?.toLowerCase()
        .includes(normalizedQuery);
      const gameTitle = gameMap.get(item.gameId)?.title?.toLowerCase() ?? '';
      const platformTitle =
        seriesMap.get(item.platformId)?.title?.toLowerCase() ?? '';
      const eventMatch = item.eventType
        ?.toLowerCase()
        .includes(normalizedQuery);
      const indexer =
        'indexer' in item.data && item.data.indexer
          ? item.data.indexer.toLowerCase()
          : '';
      let rawDownloadClient = '';

      if ('downloadClientName' in item.data && item.data.downloadClientName) {
        rawDownloadClient = item.data.downloadClientName;
      } else if ('downloadClient' in item.data && item.data.downloadClient) {
        rawDownloadClient = item.data.downloadClient;
      }

      const downloadClient = rawDownloadClient.toLowerCase();

      return (
        sourceMatch ||
        gameTitle.includes(normalizedQuery) ||
        platformTitle.includes(normalizedQuery) ||
        eventMatch ||
        indexer.includes(normalizedQuery) ||
        downloadClient.includes(normalizedQuery)
      );
    });
  }, [records, searchQuery, gameMap, seriesMap]);

  const hasInlineFilters = Boolean(selectedPlatformId || searchQuery.trim());

  const handlePlatformChange = useCallback(
    ({ value }: InputChanged<string>) => {
      setSelectedPlatformId(String(value ?? ''));
      goToPage(1);
    },
    [goToPage]
  );

  const handleSearchChange = useCallback(({ value }: InputChanged<string>) => {
    setSearchQuery(String(value ?? ''));
  }, []);

  const handleClearInlineFilters = useCallback(() => {
    setSelectedPlatformId('');
    setSearchQuery('');
    goToPage(1);
  }, [goToPage]);

  const filters = useFilters();

  const customFilters = useCustomFiltersList('history');

  const isFetchingAny = isLoading || isGamesFetching;
  const isAllPopulated = isFetched && (isGamesFetched || !records.length);
  const hasError = error || gamesError;

  const handleFilterSelect = useCallback(
    (selectedFilterKey: string | number) => {
      setHistoryOption('selectedFilterKey', selectedFilterKey);
    },
    []
  );

  const handleSortPress = useCallback(
    (sortKey: string, sortDirection?: SortDirection) => {
      setHistorySort({
        sortKey,
        sortDirection,
      });
    },
    []
  );

  const handleTableOptionChange = useCallback(
    (payload: TableOptionsChangePayload) => {
      setHistoryOptions(payload);

      if (payload.pageSize) {
        goToPage(1);
      }
    },
    [goToPage]
  );

  const handleRefreshPress = useCallback(() => {
    goToPage(1);
    refetch();
  }, [goToPage, refetch]);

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

    registerPagePopulator(repopulate);

    return () => {
      unregisterPagePopulator(repopulate);
    };
  }, [refetch]);

  return (
    <PageContent title={translate('History')}>
      <PageToolbar>
        <ToolbarItem
          id="refresh"
          priority={1}
          groupId="left"
          label={translate('Refresh')}
          iconName={icons.REFRESH}
          isSpinning={isFetching}
          onPress={handleRefreshPress}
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
            filterModalConnectorComponent={HistoryFilterModal}
            onFilterSelect={handleFilterSelect}
          />
        </ToolbarItem>
      </PageToolbar>

      <PageContentBody>
        <PageHeading
          scope={translate('Activity')}
          title={translate('History')}
        />

        {isFetchingAny && !isAllPopulated ? <LoadingIndicator /> : null}

        {!isFetchingAny && hasError ? (
          <Alert kind={kinds.DANGER}>{translate('HistoryLoadError')}</Alert>
        ) : null}

        {isFetched && !hasError && (records.length > 0 || hasInlineFilters) ? (
          <div className={styles.filterBar}>
            <div className={styles.searchWrapper}>
              <TextInput
                name="historySearch"
                value={searchQuery}
                placeholder="Filter history by game, release, or indexer..."
                onChange={handleSearchChange}
              />
            </div>

            <div className={styles.platformSelectWrapper}>
              <SelectInput<string>
                name="historyPlatformFilter"
                value={selectedPlatformId}
                values={platformOptions}
                onChange={handlePlatformChange}
              />
            </div>

            {hasInlineFilters ? (
              <>
                <Button
                  kind={kinds.DEFAULT}
                  size={sizes.SMALL}
                  onPress={handleClearInlineFilters}
                >
                  {translate('Clear')}
                </Button>
                {searchQuery.trim() ? (
                  <span className={styles.filterMeta}>
                    {`Showing ${filteredRecords.length} of ${records.length}`}
                  </span>
                ) : null}
              </>
            ) : null}
          </div>
        ) : null}

        {
          // If history isPopulated and it's empty show no history found and don't
          // wait for the games to populate because they are never coming.

          isFetched && !hasError && !records.length ? (
            <PageMessage>{translate('NoHistoryFound')}</PageMessage>
          ) : null
        }

        {isAllPopulated &&
        !hasError &&
        records.length > 0 &&
        !filteredRecords.length ? (
          <PageMessage>
            No history entries match the current search.
          </PageMessage>
        ) : null}

        {isAllPopulated && !hasError && filteredRecords.length ? (
          <div>
            <Table
              columns={columns}
              pageSize={pageSize}
              sortKey={sortKey}
              sortDirection={sortDirection}
              onTableOptionChange={handleTableOptionChange}
              onSortPress={handleSortPress}
            >
              <TableBody>
                {filteredRecords.map((item) => {
                  return (
                    <HistoryRow key={item.id} columns={columns} {...item} />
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
          </div>
        ) : null}
      </PageContentBody>

      <TableOptionsModal
        isOpen={isTableOptionsModalOpen}
        columns={columns}
        pageSize={pageSize}
        onTableOptionChange={handleTableOptionChange}
        onModalClose={handleTableOptionsModalClose}
      />
    </PageContent>
  );
}

export default History;
