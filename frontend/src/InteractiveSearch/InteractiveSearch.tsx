import { throttle } from 'lodash';
import React, {
  RefObject,
  useCallback,
  useEffect,
  useLayoutEffect,
  useMemo,
  useRef,
  useState,
} from 'react';
import { ListChildComponentProps, VariableSizeList } from 'react-window';
import Alert from 'Components/Alert';
import TextInput from 'Components/Form/TextInput';
import Icon from 'Components/Icon';
import Button from 'Components/Link/Button';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import FilterMenu from 'Components/Menu/FilterMenu';
import PageMenuButton from 'Components/Menu/PageMenuButton';
import TableOptionsModal from 'Components/Table/TableOptions/TableOptionsModal';
import { useCustomFiltersList } from 'Filters/useCustomFilters';
import useMeasure from 'Helpers/Hooks/useMeasure';
import { align, icons, kinds } from 'Helpers/Props';
import { SortDirection } from 'Helpers/Props/sortDirections';
import { InputChanged } from 'typings/inputs';
import { TableOptionsChangePayload } from 'typings/Table';
import getErrorMessage from 'Utilities/Object/getErrorMessage';
import translate from 'Utilities/String/translate';
import InteractiveSearchFilterModal from './InteractiveSearchFilterModal';
import InteractiveSearchPayload from './InteractiveSearchPayload';
import InteractiveSearchRow from './InteractiveSearchRow';
import InteractiveSearchTableHeader from './InteractiveSearchTableHeader';
import InteractiveSearchType from './InteractiveSearchType';
import {
  setReleaseOption,
  setReleaseOptions,
  useReleaseOptions,
} from './releaseOptionsStore';
import useReleases, { FILTERS, Release, setReleaseSort } from './useReleases';
import styles from './InteractiveSearch.module.css';

const ESTIMATED_ROW_HEIGHT = 35;

interface RowItemData {
  items: Release[];
  searchPayload: InteractiveSearchPayload;
  setRowHeight: (index: number, height: number) => void;
}

function Row({ index, style, data }: ListChildComponentProps<RowItemData>) {
  const { items, searchPayload, setRowHeight } = data;

  if (index >= items.length) {
    return null;
  }

  const item = items[index];

  return (
    <InteractiveSearchRow
      key={`${item.release.indexerId}-${item.release.guid}`}
      index={index}
      style={style}
      setRowHeight={setRowHeight}
      {...item}
      searchPayload={searchPayload}
    />
  );
}

interface InteractiveSearchProps {
  type: InteractiveSearchType;
  searchPayload: InteractiveSearchPayload;
  scrollerRef: RefObject<HTMLDivElement>;
}

function InteractiveSearch({
  type,
  searchPayload,
  scrollerRef,
}: InteractiveSearchProps) {
  const customFilters = useCustomFiltersList('releases');
  const { columns } = useReleaseOptions();

  const [filter, setFilter] = useState('');
  const [isTableOptionsModalOpen, setIsTableOptionsModalOpen] = useState(false);
  const [hideRejected, setHideRejected] = useState(false);
  const [approvedOnly, setApprovedOnly] = useState(false);
  const [compressedDiscOnly, setCompressedDiscOnly] = useState(false);
  const [packFilter, setPackFilter] = useState<'all' | 'packs' | 'singles'>(
    'all'
  );

  const {
    isFetching,
    isFetched,
    error,
    data,
    totalItems,
    selectedFilterKey,
    sortKey,
    sortDirection,
  } = useReleases(searchPayload, { filter });

  const pillCounts = useMemo(() => {
    let nonRejected = 0;
    let approved = 0;
    let compressedDisc = 0;
    let packs = 0;
    let singles = 0;

    for (const item of data) {
      if (!item.decision.rejected) {
        nonRejected++;
      }

      if (item.decision.approved) {
        approved++;
      }

      const formatOrTitle = `${item.format ?? ''} ${item.release.title ?? ''}`;

      if (/\b(chd|rvz)\b/i.test(formatOrTitle)) {
        compressedDisc++;
      }

      if (item.parsedInfo.fullSeason) {
        packs++;
      } else {
        singles++;
      }
    }

    return { nonRejected, approved, compressedDisc, packs, singles };
  }, [data]);

  const filteredData = useMemo(() => {
    if (
      !hideRejected &&
      !approvedOnly &&
      !compressedDiscOnly &&
      packFilter === 'all'
    ) {
      return data;
    }

    return data.filter((item) => {
      if (hideRejected && item.decision.rejected) {
        return false;
      }

      if (approvedOnly && !item.decision.approved) {
        return false;
      }

      if (compressedDiscOnly) {
        const formatOrTitle = `${item.format ?? ''} ${
          item.release.title ?? ''
        }`;

        if (!/\b(chd|rvz)\b/i.test(formatOrTitle)) {
          return false;
        }
      }

      if (packFilter === 'packs' && !item.parsedInfo.fullSeason) {
        return false;
      }

      if (packFilter === 'singles' && item.parsedInfo.fullSeason) {
        return false;
      }

      return true;
    });
  }, [data, hideRejected, approvedOnly, compressedDiscOnly, packFilter]);

  const hasActivePills =
    hideRejected || approvedOnly || compressedDiscOnly || packFilter !== 'all';

  const clearQuickPills = useCallback(() => {
    setHideRejected(false);
    setApprovedOnly(false);
    setCompressedDiscOnly(false);
    setPackFilter('all');
  }, []);

  const listRef = useRef<VariableSizeList<RowItemData>>(null);
  const listOuterRef = useRef<HTMLDivElement>(null);
  const rowHeights = useRef<number[]>([]);
  const [measureRef, bounds] = useMeasure();
  const [viewportHeight, setViewportHeight] = useState(0);

  const setRowHeight = useCallback((index: number, height: number) => {
    if (rowHeights.current[index] === height) {
      return;
    }

    rowHeights.current[index] = height;
    listRef.current?.resetAfterIndex(index);
  }, []);

  const getRowHeight = useCallback((index: number) => {
    return rowHeights.current[index] ?? ESTIMATED_ROW_HEIGHT;
  }, []);

  useLayoutEffect(() => {
    listRef.current?.resetAfterIndex(0);
  }, [filteredData]);

  useEffect(() => {
    const scroller = scrollerRef.current;

    if (!scroller) {
      return;
    }

    const updateHeight = () => setViewportHeight(scroller.clientHeight);

    updateHeight();

    const observer = new ResizeObserver(updateHeight);
    observer.observe(scroller);

    return () => observer.disconnect();
  }, [scrollerRef]);

  useEffect(() => {
    const scroller = scrollerRef.current;

    if (!scroller) {
      return;
    }

    const handleScroll = throttle(() => {
      const outer = listOuterRef.current;

      if (!outer) {
        return;
      }

      const scrolled =
        scroller.getBoundingClientRect().top -
        outer.getBoundingClientRect().top;

      listRef.current?.scrollTo(Math.max(0, scrolled));
    }, 10);

    scroller.addEventListener('scroll', handleScroll);

    return () => {
      handleScroll.cancel();
      scroller.removeEventListener('scroll', handleScroll);
    };
  }, [scrollerRef]);

  const itemData = useMemo<RowItemData>(
    () => ({ items: filteredData, searchPayload, setRowHeight }),
    [filteredData, searchPayload, setRowHeight]
  );

  const onFilterChange = useCallback(({ value }: InputChanged<string>) => {
    setFilter(value);
  }, []);

  const handleFilterSelect = useCallback(
    (selectedFilterKey: string | number) => {
      if (type === 'game') {
        setReleaseOption('gameSelectedFilterKey', selectedFilterKey);
      } else {
        setReleaseOption('seasonSelectedFilterKey', selectedFilterKey);
      }
    },
    [type]
  );

  const handleSortPress = useCallback(
    (sortKey: string, sortDirection?: SortDirection) => {
      setReleaseSort(sortKey, sortDirection);
    },
    []
  );

  const handleTableOptionsChange = useCallback(
    (payload: TableOptionsChangePayload) => {
      setReleaseOptions(payload);
    },
    []
  );

  const handleTableOptionsOpen = useCallback(() => {
    setIsTableOptionsModalOpen(true);
  }, []);

  const handleTableOptionsClose = useCallback(() => {
    setIsTableOptionsModalOpen(false);
  }, []);

  const handleToggleHideRejected = useCallback(() => {
    setHideRejected((v) => !v);
  }, []);

  const handleToggleApprovedOnly = useCallback(() => {
    setApprovedOnly((v) => !v);
  }, []);

  const handleToggleCompressedDiscOnly = useCallback(() => {
    setCompressedDiscOnly((v) => !v);
  }, []);

  const handleTogglePackFilterPacks = useCallback(() => {
    setPackFilter((v) => (v === 'packs' ? 'all' : 'packs'));
  }, []);

  const handleTogglePackFilterSingles = useCallback(() => {
    setPackFilter((v) => (v === 'singles' ? 'all' : 'singles'));
  }, []);

  const errorMessage = getErrorMessage(error);

  return (
    <div>
      <div className={styles.filterRow}>
        <div className={styles.filterInput}>
          <TextInput
            name="releaseFilter"
            value={filter}
            placeholder={translate('FilterReleasesPlaceholder')}
            onChange={onFilterChange}
          />
        </div>

        <Button size="small" onPress={handleTableOptionsOpen}>
          <Icon name={icons.TABLE} /> {translate('Options')}
        </Button>

        <FilterMenu
          alignMenu={align.RIGHT}
          selectedFilterKey={selectedFilterKey}
          filters={FILTERS}
          customFilters={customFilters}
          buttonComponent={PageMenuButton}
          filterModalConnectorComponent={InteractiveSearchFilterModal}
          filterModalConnectorComponentProps={{ type, searchPayload }}
          onFilterSelect={handleFilterSelect}
        />
      </div>

      <TableOptionsModal
        isOpen={isTableOptionsModalOpen}
        columns={columns}
        canModifyColumns={true}
        onTableOptionChange={handleTableOptionsChange}
        onModalClose={handleTableOptionsClose}
      />

      {!isFetching && totalItems > 0 ? (
        <div className={styles.quickFiltersBar}>
          <button
            type="button"
            className={`${styles.quickFilterPill} ${
              hideRejected ? styles.quickFilterPillActive : ''
            }`}
            onClick={handleToggleHideRejected}
          >
            Hide Rejected ({pillCounts.nonRejected})
          </button>

          <button
            type="button"
            className={`${styles.quickFilterPill} ${
              approvedOnly ? styles.quickFilterPillActive : ''
            }`}
            onClick={handleToggleApprovedOnly}
          >
            Approved ({pillCounts.approved})
          </button>

          {pillCounts.compressedDisc > 0 || compressedDiscOnly ? (
            <button
              type="button"
              className={`${styles.quickFilterPill} ${
                compressedDiscOnly ? styles.quickFilterPillActive : ''
              }`}
              onClick={handleToggleCompressedDiscOnly}
            >
              CHD / RVZ ({pillCounts.compressedDisc})
            </button>
          ) : null}

          <button
            type="button"
            className={`${styles.quickFilterPill} ${
              packFilter === 'packs' ? styles.quickFilterPillActive : ''
            }`}
            onClick={handleTogglePackFilterPacks}
          >
            Collections ({pillCounts.packs})
          </button>

          <button
            type="button"
            className={`${styles.quickFilterPill} ${
              packFilter === 'singles' ? styles.quickFilterPillActive : ''
            }`}
            onClick={handleTogglePackFilterSingles}
          >
            Single Games ({pillCounts.singles})
          </button>

          {hasActivePills ? (
            <>
              <button
                type="button"
                className={styles.clearQuickFiltersButton}
                onClick={clearQuickPills}
              >
                Clear filters
              </button>
              <span className={styles.quickFilterCount}>
                Showing {filteredData.length} of {data.length}
              </span>
            </>
          ) : null}
        </div>
      ) : null}

      {isFetching ? <LoadingIndicator /> : null}

      {!isFetching && error ? (
        <div>
          {errorMessage ? (
            <>
              {translate('InteractiveSearchResultsPlatformFailedErrorMessage', {
                message:
                  errorMessage.charAt(0).toLowerCase() + errorMessage.slice(1),
              })}
            </>
          ) : (
            translate('GameSearchResultsLoadError')
          )}
        </div>
      ) : null}

      {!isFetching && isFetched && !totalItems ? (
        <Alert kind={kinds.INFO}>{translate('NoResultsFound')}</Alert>
      ) : null}

      {!!totalItems && !isFetching && !filteredData.length ? (
        <Alert kind={kinds.WARNING}>
          {translate('AllResultsAreHiddenByTheAppliedFilter')}
        </Alert>
      ) : null}

      {!isFetching && !!filteredData.length ? (
        <div className={styles.tableContainer}>
          <div ref={measureRef} className={styles.table}>
            <InteractiveSearchTableHeader
              columns={columns}
              sortKey={sortKey}
              sortDirection={sortDirection}
              onSortPress={handleSortPress}
            />

            <VariableSizeList<RowItemData>
              ref={listRef}
              outerRef={listOuterRef}
              style={{ width: '100%', height: '100%', overflow: 'visible' }}
              width={bounds.width}
              height={viewportHeight}
              itemCount={filteredData.length}
              itemSize={getRowHeight}
              estimatedItemSize={ESTIMATED_ROW_HEIGHT}
              itemData={itemData}
              overscanCount={20}
            >
              {Row}
            </VariableSizeList>
          </div>
        </div>
      ) : null}

      {!isFetching &&
      totalItems !== filteredData.length &&
      !!filteredData.length ? (
        <div className={styles.filteredMessage}>
          {translate('SomeResultsAreHiddenByTheAppliedFilter')}
        </div>
      ) : null}
    </div>
  );
}

export default InteractiveSearch;
