import { maxBy } from 'lodash';
import CommandNames from 'Commands/CommandNames';
import { useCommandExecuting } from 'Commands/useCommands';
import { Season } from 'Platform/Platform';
import { useSingleSeries } from 'Platform/usePlatform';

export function usePlatformIndexItem(seriesId: number) {
  const series = useSingleSeries(seriesId);

  const isRefreshingSeries = useCommandExecuting(CommandNames.RefreshPlatform, {
    seriesIds: [seriesId],
  });

  const isSearchingSeries = useCommandExecuting(CommandNames.PlatformSearch, {
    seriesId,
  });

  const latestSeason: Season | undefined = maxBy(
    series?.seasons || [],
    (season) => season.seasonNumber
  );

  return {
    series,
    latestSeason,
    isRefreshingSeries,
    isSearchingSeries,
  };
}

export default usePlatformIndexItem;
