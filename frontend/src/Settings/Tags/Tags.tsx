import React from 'react';
import Alert from 'Components/Alert';
import PageSectionContent from 'Components/Page/PageSectionContent';
import settingsCardStyles from 'Components/SettingsCard/SettingsCard.module.css';
import { kinds } from 'Helpers/Props';
import { useDownloadClients } from 'Settings/DownloadClients/DownloadClients/useDownloadClients';
import { useIndexers } from 'Settings/Indexers/useIndexers';
import { useConnections } from 'Settings/Notifications/useConnections';
import useTagDetails from 'Tags/useTagDetails';
import useTags, { useSortedTagList } from 'Tags/useTags';
import translate from 'Utilities/String/translate';
import Tag from './Tag';

function Tags() {
  const { isFetching, isFetched, error } = useTags();
  const items = useSortedTagList();
  const {
    isFetching: isDetailsFetching,
    isFetched: isDetailsFetched,
    error: detailsError,
  } = useTagDetails();

  useConnections();
  useIndexers();
  useDownloadClients();

  if (!items.length) {
    return (
      <Alert kind={kinds.INFO}>{translate('NoTagsHaveBeenAddedYet')}</Alert>
    );
  }

  return (
    <PageSectionContent
      errorMessage={translate('TagsLoadError')}
      error={error || detailsError}
      isFetching={isFetching || isDetailsFetching}
      isPopulated={isFetched && isDetailsFetched}
    >
      <div className={settingsCardStyles.grid}>
        {items.map((item) => {
          return <Tag key={item.id} {...item} />;
        })}
      </div>
    </PageSectionContent>
  );
}

export default Tags;
