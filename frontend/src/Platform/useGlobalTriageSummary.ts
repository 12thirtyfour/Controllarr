import useApiQuery from 'Helpers/Hooks/useApiQuery';

export interface LibraryTriagePlatformSummary {
  platformId: number;
  platformTitle: string;
  platformSlug: string;
  totalUnmappedCount: number;
  misfiledCount: number;
  duplicateCount: number;
  corruptCount: number;
  unverifiedCount: number;
  reclaimableBytes: number;
}

export interface LibraryTriageGlobalSummary {
  scannedAtUtc: string;
  scannedPlatforms: number;
  totalUnmappedCount: number;
  misfiledCount: number;
  duplicateCount: number;
  corruptCount: number;
  unverifiedCount: number;
  reclaimableBytes: number;
  platforms: LibraryTriagePlatformSummary[];
}

export default function useGlobalTriageSummary() {
  return useApiQuery<LibraryTriageGlobalSummary>({
    path: '/platforms/triage/summary',
    queryOptions: {
      staleTime: 5 * 60 * 1000,
      retry: false,
    },
  });
}
