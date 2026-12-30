import { maxBy } from 'lodash';
import CommandNames from 'Commands/CommandNames';
import { useCommandExecuting } from 'Commands/useCommands';
import { Season } from 'Platform/Platform';
import { useSingleSeries } from 'Platform/usePlatform';

export function usePlatformIndexItem(platformId: number) {
  const series = useSingleSeries(platformId);

  const isRefreshingSeries = useCommandExecuting(CommandNames.RefreshPlatform, {
    platformIds: [platformId],
  });

  const isSearchingSeries = useCommandExecuting(CommandNames.PlatformSearch, {
    platformId,
  });

  const latestSeason: Season | undefined = maxBy(
    series?.seasons || [],
    (season) => season.regionNumber
  );

  return {
    series,
    latestSeason,
    isRefreshingSeries,
    isSearchingSeries,
  };
}

export default usePlatformIndexItem;
