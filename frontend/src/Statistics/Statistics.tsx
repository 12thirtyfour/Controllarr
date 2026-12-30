import React, { useCallback, useMemo } from 'react';
import Alert from 'Components/Alert';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import FilterMenu from 'Components/Menu/FilterMenu';
import PageContent from 'Components/Page/PageContent';
import PageContentBody from 'Components/Page/PageContentBody';
import PageHeading from 'Components/Page/PageHeading';
import PageToolbar from 'Components/Page/Toolbar/PageToolbar';
import PageToolbarSpacer from 'Components/Page/Toolbar/PageToolbarSpacer';
import ToolbarItem from 'Components/Page/Toolbar/ToolbarItem';
import { useCustomFiltersList } from 'Filters/useCustomFilters';
import { align, kinds } from 'Helpers/Props';
import usePlatform from 'Platform/usePlatform';
import formatBytes from 'Utilities/Number/formatBytes';
import roundNumber from 'Utilities/Number/roundNumber';
import translate from 'Utilities/String/translate';
import BarChart, { BarChartItem } from './Charts/BarChart';
import DoughnutChart, { DoughnutChartItem } from './Charts/DoughnutChart';
import StatisticsFilterModal from './StatisticsFilterModal';
import {
  setStatisticsOption,
  useStatisticsOption,
} from './statisticsOptionsStore';
import StatisticsSummary, { SummaryItem } from './StatisticsSummary';
import useChartColors from './useChartColors';
import useStatistics, { FILTERS } from './useStatistics';
import styles from './Statistics.module.css';

function Statistics() {
  const selectedFilterKey = useStatisticsOption('selectedFilterKey');
  const customFilters = useCustomFiltersList('statistics');
  const colors = useChartColors();

  const { data, isLoading, error } = useStatistics();
  const { data: platforms } = usePlatform();

  const handleFilterSelect = useCallback((key: string | number) => {
    setStatisticsOption('selectedFilterKey', key);
  }, []);

  const summaryItems = useMemo<SummaryItem[]>(() => {
    if (!data) {
      return [];
    }

    const downloadedPercent = data.totalGameCount
      ? roundNumber((data.downloadedGameCount / data.totalGameCount) * 100)
      : 0;

    const wantedGameCount = data.downloadedGameCount + data.missingGameCount;
    const completedPercent = wantedGameCount
      ? roundNumber((data.downloadedGameCount / wantedGameCount) * 100)
      : 0;

    const averageSizePerGame = data.totalGameCount
      ? data.sizeOnDisk / data.totalGameCount
      : 0;

    return [
      {
        label: translate('Platforms'),
        value: (data.platformCount ?? 0).toLocaleString(),
        secondary: `${(
          data.monitoredPlatformCount ?? 0
        ).toLocaleString()} ${translate('Monitored')} · ${(
          data.completedPlatformCount ?? 0
        ).toLocaleString()} ${translate('Completed')}`,
      },
      {
        label: translate('Regions'),
        value: (data.regionCount ?? 0).toLocaleString(),
        secondary: `${(
          data.completedRegionCount ?? 0
        ).toLocaleString()} ${translate('Completed')}`,
      },
      {
        label: translate('TotalGames'),
        value: (data.totalGameCount ?? 0).toLocaleString(),
        secondary: `${(
          data.monitoredGameCount ?? 0
        ).toLocaleString()} ${translate('Monitored')}`,
      },
      {
        label: translate('RomFiles'),
        value: (data.romFileCount ?? 0).toLocaleString(),
        secondary: `${downloadedPercent}% ${translate('Downloaded')}`,
      },
      {
        label: translate('MissingGames'),
        value: (data.missingGameCount ?? 0).toLocaleString(),
        secondary: `${completedPercent}% ${translate('Completed')}`,
      },
      {
        label: translate('SizeOnDisk'),
        value: formatBytes(data.sizeOnDisk),
        secondary: `${formatBytes(averageSizePerGame)} ${translate(
          'AverageSizePerGame'
        )}`,
      },
    ];
  }, [data]);

  const platformCompletionItems = useMemo<DoughnutChartItem[]>(() => {
    if (!data) {
      return [];
    }

    const inProgress = Math.max(
      0,
      data.monitoredPlatformCount - data.completedPlatformCount
    );
    const unmonitored = Math.max(
      0,
      data.platformCount - data.monitoredPlatformCount
    );

    return [
      {
        label: translate('Completed'),
        value: data.completedPlatformCount,
        color: colors.successColor,
      },
      {
        label: translate('InProgress'),
        value: inProgress,
        color: colors.bar,
      },
      {
        label: translate('Unmonitored'),
        value: unmonitored,
        color: colors.grayColor,
      },
    ];
  }, [colors, data]);

  const gameItems = useMemo<DoughnutChartItem[]>(() => {
    if (!data) {
      return [];
    }

    const otherCount = Math.max(
      0,
      data.totalGameCount - data.downloadedGameCount - data.missingGameCount
    );

    return [
      {
        label: translate('Downloaded'),
        value: data.downloadedGameCount,
        color: colors.successColor,
      },
      {
        label: translate('Missing'),
        value: data.missingGameCount,
        color: colors.dangerColor,
      },
      {
        label: translate('Unmonitored'),
        value: otherCount,
        color: colors.grayColor,
      },
    ];
  }, [colors, data]);

  const topPlatformsBySize = useMemo<BarChartItem[]>(() => {
    return [...platforms]
      .filter((p) => (p.statistics?.sizeOnDisk ?? 0) > 0)
      .sort(
        (a, b) =>
          (b.statistics?.sizeOnDisk ?? 0) - (a.statistics?.sizeOnDisk ?? 0)
      )
      .slice(0, 10)
      .map((p) => ({
        label: p.title,
        value: p.statistics?.sizeOnDisk ?? 0,
        tooltipLines: [
          `${translate('SizeOnDisk')}: ${formatBytes(
            p.statistics?.sizeOnDisk ?? 0
          )}`,
          `${translate('RomFiles')}: ${(
            p.statistics?.romFileCount ?? 0
          ).toLocaleString()}`,
          `${translate('Completed')}: ${roundNumber(
            p.statistics?.percentOfGames ?? 0
          )}%`,
        ],
      }));
  }, [platforms]);

  const topPlatformsByRoms = useMemo<BarChartItem[]>(() => {
    return [...platforms]
      .filter((p) => (p.statistics?.romFileCount ?? 0) > 0)
      .sort(
        (a, b) =>
          (b.statistics?.romFileCount ?? 0) - (a.statistics?.romFileCount ?? 0)
      )
      .slice(0, 10)
      .map((p) => ({
        label: p.title,
        value: p.statistics?.romFileCount ?? 0,
        tooltipLines: [
          `${translate('RomFiles')}: ${(
            p.statistics?.romFileCount ?? 0
          ).toLocaleString()}`,
          `${translate('SizeOnDisk')}: ${formatBytes(
            p.statistics?.sizeOnDisk ?? 0
          )}`,
        ],
      }));
  }, [platforms]);

  const tagItems = useMemo<BarChartItem[]>(() => {
    if (!data) {
      return [];
    }

    return data.tagStatistics.map((tag) => {
      return {
        label: tag.label,
        value: tag.platformCount ?? 0,
        tooltipLines: [
          `${translate('RomFiles')}: ${(
            tag.romFileCount ?? 0
          ).toLocaleString()}`,
          `${translate('SizeOnDisk')}: ${formatBytes(tag.sizeOnDisk ?? 0)}`,
        ],
      };
    });
  }, [data]);

  return (
    <PageContent title={translate('Statistics')}>
      <PageToolbar>
        <PageToolbarSpacer />

        <ToolbarItem id="filter" pinned={true}>
          <FilterMenu
            alignMenu={align.RIGHT}
            selectedFilterKey={selectedFilterKey}
            filters={FILTERS}
            customFilters={customFilters}
            filterModalConnectorComponent={StatisticsFilterModal}
            onFilterSelect={handleFilterSelect}
          />
        </ToolbarItem>
      </PageToolbar>

      <PageContentBody>
        <PageHeading
          scope={translate('Platforms')}
          title={translate('Statistics')}
        />

        {isLoading ? <LoadingIndicator /> : null}

        {!isLoading && error ? (
          <Alert kind={kinds.DANGER}>{translate('StatisticsLoadError')}</Alert>
        ) : null}

        {!isLoading && !error && data ? (
          <div className={styles.chartsContainer}>
            <StatisticsSummary items={summaryItems} />

            <div className={styles.charts}>
              <DoughnutChart
                title={translate('Platforms')}
                items={platformCompletionItems}
              />

              <DoughnutChart title={translate('Games')} items={gameItems} />
            </div>

            <div className={styles.charts}>
              {topPlatformsBySize.length ? (
                <BarChart
                  title="Top Platforms by Size"
                  items={topPlatformsBySize}
                />
              ) : null}

              {topPlatformsByRoms.length ? (
                <BarChart
                  title="Top Platforms by ROM Files"
                  items={topPlatformsByRoms}
                />
              ) : null}

              {tagItems.length ? (
                <BarChart title={translate('PlatformTags')} items={tagItems} />
              ) : null}
            </div>
          </div>
        ) : null}
      </PageContentBody>
    </PageContent>
  );
}

export default Statistics;
