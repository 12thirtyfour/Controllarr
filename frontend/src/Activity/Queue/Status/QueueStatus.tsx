import React from 'react';
import PageSidebarStatus from 'Components/Page/Sidebar/PageSidebarStatus';
import translate from 'Utilities/String/translate';
import useQueueStatus from './useQueueStatus';

function QueueStatus() {
  const { errors, warnings, count } = useQueueStatus();

  const countLabel =
    count === 1 ? translate('QueueItem') : translate('QueueItems', { count });

  let title = countLabel;

  if (errors) {
    title = `${countLabel} — errors detected`;
  } else if (warnings) {
    title = `${countLabel} — warnings / manual import required`;
  }

  return (
    <PageSidebarStatus
      aria-label={countLabel}
      title={title}
      count={count}
      errors={errors}
      warnings={warnings}
    />
  );
}

export default QueueStatus;
