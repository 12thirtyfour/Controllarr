import React, { PropsWithChildren } from 'react';
import QueueDetailsProvider from 'Activity/Queue/Details/QueueDetailsProvider';
import { RomFileContext } from 'RomFile/RomFileProvider';
import useRomFiles from 'RomFile/useRomFiles';

function PlatformDetailsProvider({
  platformId,
  children,
}: PropsWithChildren<{ platformId: number }>) {
  const { data } = useRomFiles({ platformId });

  return (
    <QueueDetailsProvider platformId={platformId}>
      <RomFileContext.Provider value={data}>{children}</RomFileContext.Provider>
    </QueueDetailsProvider>
  );
}

export default PlatformDetailsProvider;
