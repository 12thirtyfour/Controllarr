import { useQueryClient } from '@tanstack/react-query';
import { GameEntity, getQueryKey } from 'Game/useGame';
import useApiMutation from 'Helpers/Hooks/useApiMutation';
import useApiQuery from 'Helpers/Hooks/useApiQuery';
import { RomFile } from './RomFile';

const DEFAULT_ROM_FILES: RomFile[] = [];

interface PlatformRomFiles {
  platformId: number;
}

interface RomFileIds {
  romFileIds: number[];
}

export type RomFileFilter = PlatformRomFiles | RomFileIds;

const useRomFiles = (params: RomFileFilter) => {
  const result = useApiQuery<RomFile[]>({
    path: '/romfile',
    queryParams: { ...params },
    queryOptions: {
      enabled:
        ('platformId' in params && params.platformId !== undefined) ||
        ('romFileIds' in params && params.romFileIds.length > 0),
    },
  });

  return {
    ...result,
    data: result.data ?? DEFAULT_ROM_FILES,
    hasRomFiles: !!result.data?.length,
  };
};

export default useRomFiles;

export const useDeleteRomFile = (id: number, gameEntity: GameEntity) => {
  const queryClient = useQueryClient();

  const { mutate, error, isPending } = useApiMutation<unknown, void>({
    path: `/romfile/${id}`,
    method: 'DELETE',
    mutationOptions: {
      onSuccess: () => {
        queryClient.invalidateQueries({ queryKey: ['/romfile'] });
        queryClient.invalidateQueries({
          queryKey: [getQueryKey(gameEntity)],
        });
      },
    },
  });

  return {
    deleteRomFile: mutate,
    isDeleting: isPending,
    deleteError: error,
  };
};

export const useDeleteRomFiles = () => {
  const queryClient = useQueryClient();

  const { mutate, error, isPending } = useApiMutation<unknown, RomFileIds>({
    path: '/romfile/bulk',
    method: 'DELETE',
    mutationOptions: {
      onSuccess: () => {
        queryClient.invalidateQueries({ queryKey: ['/romfile'] });
        queryClient.invalidateQueries({ queryKey: ['/game'] });
      },
    },
  });

  return {
    deleteRomFiles: mutate,
    isDeleting: isPending,
    deleteError: error,
  };
};

export const useUpdateRomFiles = () => {
  const queryClient = useQueryClient();

  const { mutate, isPending, error } = useApiMutation<
    unknown,
    Partial<RomFile>[]
  >({
    path: '/romfile/bulk',
    method: 'PUT',
    mutationOptions: {
      onSuccess: () => {
        queryClient.invalidateQueries({ queryKey: ['/romfile'] });
      },
    },
  });

  return {
    updateRomFiles: mutate,
    isUpdating: isPending,
    updateError: error,
  };
};
