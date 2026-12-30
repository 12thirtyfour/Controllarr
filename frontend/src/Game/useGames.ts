import { keepPreviousData } from '@tanstack/react-query';
import { useEffect, useMemo } from 'react';
import useApiQuery from 'Helpers/Hooks/useApiQuery';
import clientSideFilterAndSort from 'Utilities/Filter/clientSideFilterAndSort';
import Game from './Game';
import { useGameOptions } from './gameOptionsStore';
import { setGameQueryKey } from './useGame';

const DEFAULT_EPISODES: Game[] = [];

interface SeriesGames {
  platformId: number;
}

interface SeasonGames {
  platformId: number | undefined;
  regionNumber: number | undefined;
  isSelection: boolean;
}

interface GameIds {
  gameIds: number[];
}

interface RomFileId {
  romFileId: number;
}

export type GameFilter = SeriesGames | SeasonGames | GameIds | RomFileId;

const useGames = (params: GameFilter) => {
  const setQueryKey = !('isSelection' in params);

  const { isPlaceholderData, queryKey, ...result } = useApiQuery<Game[]>({
    path: '/game',
    queryParams:
      'isSelection' in params
        ? {
            platformId: params.platformId,
            regionNumber: params.regionNumber,
          }
        : { ...params },
    queryOptions: {
      enabled:
        ('platformId' in params && params.platformId !== undefined) ||
        ('gameIds' in params && params.gameIds?.length > 0) ||
        ('romFileId' in params && params.romFileId !== undefined),
      placeholderData: 'gameIds' in params ? keepPreviousData : undefined,
    },
  });

  useEffect(() => {
    if (setQueryKey && !isPlaceholderData) {
      setGameQueryKey('games', queryKey);
    }
  }, [setQueryKey, isPlaceholderData, queryKey]);

  return {
    ...result,
    queryKey,
    data: result.data ?? DEFAULT_EPISODES,
  };
};

export default useGames;

export const useRegionGames = (platformId: number, regionNumber: number) => {
  const { data, ...result } = useGames({ platformId });
  const { sortKey, sortDirection } = useGameOptions();

  const seasonGames = useMemo(() => {
    const { data: seasonGames } = clientSideFilterAndSort(
      data.filter((game) => game.regionNumber === regionNumber),
      {
        sortKey,
        sortDirection,
      }
    );

    return seasonGames;
  }, [data, regionNumber, sortKey, sortDirection]);

  return {
    ...result,
    data: seasonGames,
  };
};
