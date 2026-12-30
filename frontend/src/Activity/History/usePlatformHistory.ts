import useApiQuery from 'Helpers/Hooks/useApiQuery';
import History from 'typings/History';

const DEFAULT_HISTORY: History[] = [];

const usePlatformHistory = (
  platformId: number,
  regionNumber: number | undefined
) => {
  const { data, ...result } = useApiQuery<History[]>({
    path: '/history/series',
    queryParams: {
      platformId,
      regionNumber,
    },
  });

  return {
    data: data ?? DEFAULT_HISTORY,
    ...result,
  };
};

export default usePlatformHistory;
