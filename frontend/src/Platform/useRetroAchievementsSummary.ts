import { useMemo } from 'react';
import useApiQuery from 'Helpers/Hooks/useApiQuery';

interface RetroAchievementsGameProgress {
  gameTitle: string;
  consoleName: string;
  earnedAchievements: number;
  totalAchievements: number;
  isMastered: boolean;
}

export interface PlatformRetroAchievementsMastery {
  earned: number;
  total: number;
  masteredGames: number;
  totalGames: number;
  percent: number;
}

function normalizeConsoleKey(value?: string) {
  return (value ?? '').toLowerCase().replace(/[^a-z0-9]/g, '');
}

const SLUG_TO_RA_ALIASES: Record<string, string[]> = {
  nes: ['nes', 'nintendoentertainmentsystem', 'famicom'],
  snes: ['snes', 'supernintendo', 'supernintendoentertainmentsystem'],
  n64: ['n64', 'nintendo64'],
  gb: ['gb', 'gameboy'],
  gbc: ['gbc', 'gameboycolor'],
  gba: ['gba', 'gameboyadvance'],
  nds: ['nds', 'nintendods'],
  gc: ['gc', 'gamecube', 'nintendogamecube'],
  genesis: ['genesis', 'megadrive', 'segagenesis'],
  sms: ['sms', 'mastersystem', 'segamastersystem'],
  segacd: ['segacd', 'megacd'],
  ps1: ['ps1', 'psx', 'playstation'],
  ps2: ['ps2', 'playstation2'],
  psp: ['psp', 'playstationportable'],
  tg16: ['tg16', 'pcengine', 'turbografx16'],
};

export function usePlatformRetroAchievementsMastery(
  title?: string,
  titleSlug?: string
): PlatformRetroAchievementsMastery | null {
  const { data } = useApiQuery<RetroAchievementsGameProgress[]>({
    path: '/retroachievements/library',
    queryOptions: {
      staleTime: 5 * 60 * 1000,
      retry: false,
    },
  });

  return useMemo(() => {
    if (!data || data.length === 0) {
      return null;
    }

    const candidates = new Set<string>([
      normalizeConsoleKey(title),
      normalizeConsoleKey(titleSlug),
      ...(SLUG_TO_RA_ALIASES[(titleSlug ?? '').toLowerCase()] ?? []),
    ]);
    candidates.delete('');

    if (candidates.size === 0) {
      return null;
    }

    let earned = 0;
    let total = 0;
    let masteredGames = 0;
    let totalGames = 0;

    for (const item of data) {
      const consoleKey = normalizeConsoleKey(item.consoleName);
      if (!consoleKey || !candidates.has(consoleKey)) {
        continue;
      }

      totalGames++;
      earned += item.earnedAchievements || 0;
      total += item.totalAchievements || 0;
      if (item.isMastered) {
        masteredGames++;
      }
    }

    if (totalGames === 0 || total === 0) {
      return null;
    }

    return {
      earned,
      total,
      masteredGames,
      totalGames,
      percent: Math.round((earned / total) * 100),
    };
  }, [data, title, titleSlug]);
}
