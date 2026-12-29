import { useMemo } from 'react';
import usePlatform from 'Platform/usePlatform';

function useExistingPlatform(catalogId: number | undefined) {
  const { data: series = [] } = usePlatform();

  return useMemo(() => {
    if (catalogId == null) {
      return false;
    }

    return series.some((s) => s.catalogId === catalogId);
  }, [catalogId, series]);
}

export default useExistingPlatform;
