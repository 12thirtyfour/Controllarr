import useApiQuery from 'Helpers/Hooks/useApiQuery';

export interface GameMediaMetadata {
  gameId: number;
  platformId: number;
  description?: string | null;
  releaseDate?: string | null;
  developer?: string | null;
  publisher?: string | null;
  genre?: string | null;
  players?: string | null;
  rating?: string | null;
  box2dUrl?: string | null;
  box3dUrl?: string | null;
  marqueeUrl?: string | null;
  screenshotUrl?: string | null;
  titleScreenUrl?: string | null;
  videoUrl?: string | null;
  manualUrl?: string | null;
  hasAnyAssets: boolean;
}

export function buildGameAssetUrl(
  relativeAssetUrl?: string | null
): string | undefined {
  if (!relativeAssetUrl) {
    return undefined;
  }

  const urlBase = window.Controllarr?.urlBase ?? '';
  const apiKey = window.Controllarr?.apiKey ?? '';
  const prefixed = relativeAssetUrl.startsWith(urlBase)
    ? relativeAssetUrl
    : `${urlBase}${relativeAssetUrl}`;

  if (!apiKey) {
    return prefixed;
  }

  const separator = prefixed.includes('?') ? '&' : '?';
  return `${prefixed}${separator}apikey=${encodeURIComponent(apiKey)}`;
}

export function useGameMediaMetadata(gameId: number) {
  return useApiQuery<GameMediaMetadata>({
    path: `/gamemetadata/game/${gameId}`,
    queryOptions: {
      enabled: gameId > 0,
      staleTime: 60_000,
    },
  });
}
