import React from 'react';
import IconButton from 'Components/Link/IconButton';
import { icons } from 'Helpers/Props';
import translate from 'Utilities/String/translate';

interface HealthItemLinkProps {
  source: string;
}

function HealthItemLink(props: HealthItemLinkProps) {
  const { source } = props;

  switch (source) {
    case 'IndexerRssCheck':
    case 'IndexerSearchCheck':
    case 'IndexerStatusCheck':
    case 'IndexerJackettAllCheck':
    case 'IndexerLongTermStatusCheck':
    case 'IndexerDownloadClientCheck':
      return (
        <IconButton
          name={icons.SETTINGS}
          title={translate('Settings')}
          aria-label={translate('Settings')}
          to="/settings/indexers"
        />
      );
    case 'DownloadClientCheck':
    case 'DownloadClientStatusCheck':
    case 'ImportMechanismCheck':
    case 'RemotePathMappingCheck':
    case 'DownloadClientRootFolderCheck':
    case 'DownloadClientRemovesCompletedDownloadsCheck':
    case 'DownloadClientSortingCheck':
      return (
        <IconButton
          name={icons.SETTINGS}
          title={translate('Settings')}
          aria-label={translate('Settings')}
          to="/settings/downloadclients"
        />
      );
    case 'NotificationStatusCheck':
      return (
        <IconButton
          name={icons.SETTINGS}
          title={translate('Settings')}
          aria-label={translate('Settings')}
          to="/settings/connect"
        />
      );
    case 'RootFolderCheck':
    case 'RecyclingBinCheck':
      return (
        <IconButton
          name={icons.SETTINGS}
          title={translate('Settings')}
          aria-label={translate('Settings')}
          to="/settings/mediamanagement"
        />
      );
    case 'ProxyCheck':
    case 'OidcConfigurationCheck':
      return (
        <IconButton
          name={icons.SETTINGS}
          title={translate('Settings')}
          aria-label={translate('Settings')}
          to="/settings/general"
        />
      );
    case 'LibraryIntegrityCheck':
    case 'LibraryTriageCheck':
    case 'RemovedPlatformCheck':
      return (
        <IconButton
          name={icons.FOLDER}
          title={translate('Platforms')}
          aria-label={translate('Platforms')}
          to="/platforms"
        />
      );
    case 'UpdateCheck':
      return (
        <IconButton
          name={icons.UPDATE}
          title={translate('Updates')}
          aria-label={translate('Updates')}
          to="/system/updates"
        />
      );
    default:
      return null;
  }
}

export default HealthItemLink;
