import { Image } from 'Platform/Platform';

export const DISC_BASED_PLATFORM_SLUGS = new Set([
  'ps1',
  'ps2',
  'ps3',
  'ps4',
  'ps5',
  'psp',
  'segacd',
  'saturn',
  'dreamcast',
  'gamecube',
  'wii',
  'wiiu',
  'tgcd',
  'jaguarcd',
  'xbox',
  'xbox360',
  'xboxone',
  'xboxseriesx',
  '3do',
  'neogeocd',
  'cdi',
  'pcfx',
  'cd32',
  'pippin',
]);

export function isDiscBasedPlatform(
  titleSlug?: string,
  title?: string
): boolean {
  const normalizedSlug = (titleSlug ?? '').trim().toLowerCase();

  if (DISC_BASED_PLATFORM_SLUGS.has(normalizedSlug)) {
    return true;
  }

  const normalizedTitle = (title ?? '').trim().toLowerCase();

  return (
    normalizedTitle.includes('playstation') ||
    normalizedTitle.includes('saturn') ||
    normalizedTitle.includes('dreamcast') ||
    normalizedTitle.includes('gamecube') ||
    normalizedTitle === 'wii' ||
    normalizedTitle.includes('nintendo wii') ||
    normalizedTitle.includes('xbox') ||
    normalizedTitle.includes('3do') ||
    normalizedTitle.includes('sega cd') ||
    normalizedTitle.includes('mega cd') ||
    normalizedTitle.includes('mega-cd') ||
    normalizedTitle.includes('pc engine cd') ||
    normalizedTitle.includes('turbografx-cd') ||
    normalizedTitle.includes('jaguar cd') ||
    normalizedTitle.includes('neo geo cd') ||
    normalizedTitle.includes('cd-i') ||
    normalizedTitle.includes('pc-fx')
  );
}

export function normalizeContentUrl(url?: string) {
  if (!url) {
    return undefined;
  }

  const urlBase = window.Controllarr?.urlBase || '';

  if (url.startsWith('/Content/Images/')) {
    return `${urlBase}${url}`;
  }

  return url;
}

export function getFanartUrl(images: Image[]) {
  return images.find((image) => image.coverType === 'fanart')?.url;
}

export function getConsoleArtUrl(images: Image[], titleSlug?: string) {
  const poster =
    images.find((image) => image.coverType === 'poster') ??
    images.find((image) => image.coverType === 'banner');

  if (poster?.url && poster.url.includes('/Content/Images/Consoles/')) {
    return poster.url;
  }

  if (
    poster?.remoteUrl &&
    poster.remoteUrl.startsWith('/Content/Images/Consoles/')
  ) {
    return normalizeContentUrl(poster.remoteUrl);
  }

  if (titleSlug) {
    return normalizeContentUrl(
      `/Content/Images/Consoles/${titleSlug.toLowerCase()}.png`
    );
  }

  return poster?.url || poster?.remoteUrl;
}

export function getRunningYears(year: number) {
  if (year === 0) {
    return null;
  }

  return String(year);
}

export interface ExpandedState {
  allExpanded: boolean;
  allCollapsed: boolean;
  seasons: Record<number, boolean>;
}
