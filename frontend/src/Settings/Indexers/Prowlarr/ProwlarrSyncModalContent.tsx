import { useQueryClient } from '@tanstack/react-query';
import React, { useCallback, useEffect, useRef, useState } from 'react';
import Alert from 'Components/Alert';
import FormInput from 'Components/Form/FormInput';
import FormLabel from 'Components/Form/FormLabel';
import FormRow from 'Components/Form/FormRow';
import Button from 'Components/Link/Button';
import SpinnerButton from 'Components/Link/SpinnerButton';
import ModalBody from 'Components/Modal/ModalBody';
import ModalContent from 'Components/Modal/ModalContent';
import ModalFooter from 'Components/Modal/ModalFooter';
import ModalHeader from 'Components/Modal/ModalHeader';
import useApiMutation from 'Helpers/Hooks/useApiMutation';
import useApiQuery from 'Helpers/Hooks/useApiQuery';
import { inputTypes, kinds } from 'Helpers/Props';
import { CheckInputChanged, InputChanged } from 'typings/inputs';
import translate from 'Utilities/String/translate';
import styles from './ProwlarrSyncModal.module.css';

interface ProwlarrSettingsModel {
  url: string;
  apiKey: string;
  syncUsenet: boolean;
  syncTorrent: boolean;
  onlyGameCategories: boolean;
  removeStaleIndexers: boolean;
}

interface ProwlarrConnectionRequestModel {
  url: string;
  apiKey: string;
}

interface ProwlarrTestResultModel {
  success: boolean;
  message: string;
  appName: string;
  version: string;
  indexerCount: number;
}

interface ProwlarrRemoteIndexerModel {
  id: number;
  name: string;
  protocol: string;
  enable: boolean;
  supportsRss: boolean;
  supportsSearch: boolean;
  priority: number;
  hasConsoleCategories: boolean;
  consoleCategories: number[];
  alreadySynced: boolean;
  syncedIndexerId?: number | null;
}

interface ProwlarrSyncRequestModel extends ProwlarrSettingsModel {
  selectedIndexerIds: number[];
}

interface ProwlarrSyncResultModel {
  success: boolean;
  message: string;
  addedCount: number;
  updatedCount: number;
  removedCount: number;
  skippedCount: number;
  warnings: string[];
}

interface ProwlarrSyncModalContentProps {
  onModalClose: () => void;
}

export default function ProwlarrSyncModalContent({
  onModalClose,
}: ProwlarrSyncModalContentProps) {
  const queryClient = useQueryClient();

  const { data: savedSettings } = useApiQuery<ProwlarrSettingsModel>({
    path: '/prowlarr/settings',
  });

  const [url, setUrl] = useState('http://localhost:9696');
  const [apiKey, setApiKey] = useState('');
  const [syncUsenet, setSyncUsenet] = useState(true);
  const [syncTorrent, setSyncTorrent] = useState(true);
  const [onlyGameCategories, setOnlyGameCategories] = useState(true);
  const [removeStaleIndexers, setRemoveStaleIndexers] = useState(false);
  const [remoteIndexers, setRemoteIndexers] = useState<
    ProwlarrRemoteIndexerModel[]
  >([]);
  const [selectedIds, setSelectedIds] = useState<number[]>([]);
  const [testResult, setTestResult] = useState<ProwlarrTestResultModel | null>(
    null
  );
  const [syncResult, setSyncResult] = useState<ProwlarrSyncResultModel | null>(
    null
  );
  const initializedRef = useRef(false);

  useEffect(() => {
    if (initializedRef.current || !savedSettings) {
      return;
    }

    initializedRef.current = true;
    setUrl(savedSettings.url || 'http://localhost:9696');
    setApiKey(savedSettings.apiKey || '');
    setSyncUsenet(savedSettings.syncUsenet);
    setSyncTorrent(savedSettings.syncTorrent);
    setOnlyGameCategories(savedSettings.onlyGameCategories);
    setRemoveStaleIndexers(savedSettings.removeStaleIndexers);
  }, [savedSettings]);

  const { mutate: loadRemoteIndexers, isPending: isLoadingIndexers } =
    useApiMutation<
      ProwlarrRemoteIndexerModel[],
      ProwlarrConnectionRequestModel
    >({
      path: '/prowlarr/indexers',
      method: 'POST',
      mutationOptions: {
        onSuccess: (items) => {
          setRemoteIndexers(items);
          setSelectedIds(
            items.filter((item) => item.enable).map((item) => item.id)
          );
        },
      },
    });

  const { mutate: testConnection, isPending: isTesting } = useApiMutation<
    ProwlarrTestResultModel,
    ProwlarrConnectionRequestModel
  >({
    path: '/prowlarr/test',
    method: 'POST',
    mutationOptions: {
      onSuccess: (result) => {
        setTestResult(result);

        if (result.success) {
          loadRemoteIndexers({ url: url.trim(), apiKey: apiKey.trim() });
        }
      },
    },
  });

  const { mutate: syncIndexers, isPending: isSyncing } = useApiMutation<
    ProwlarrSyncResultModel,
    ProwlarrSyncRequestModel
  >({
    path: '/prowlarr/sync',
    method: 'POST',
    mutationOptions: {
      onSuccess: (result) => {
        setSyncResult(result);

        if (result.success) {
          queryClient.invalidateQueries({ queryKey: ['/indexer'] });
          loadRemoteIndexers({ url: url.trim(), apiKey: apiKey.trim() });
        }
      },
    },
  });

  const handleTestAndLoad = useCallback(() => {
    setSyncResult(null);
    testConnection({ url: url.trim(), apiKey: apiKey.trim() });
  }, [testConnection, url, apiKey]);

  const handleToggleIndexer = useCallback((id: number) => {
    setSelectedIds((prev) =>
      prev.includes(id) ? prev.filter((item) => item !== id) : [...prev, id]
    );
  }, []);

  const handleUrlChange = useCallback((change: InputChanged<string>) => {
    setUrl(change.value ?? '');
  }, []);

  const handleApiKeyChange = useCallback((change: InputChanged<string>) => {
    setApiKey(change.value ?? '');
  }, []);

  const handleSyncUsenetChange = useCallback((change: CheckInputChanged) => {
    setSyncUsenet(Boolean(change.value));
  }, []);

  const handleSyncTorrentChange = useCallback((change: CheckInputChanged) => {
    setSyncTorrent(Boolean(change.value));
  }, []);

  const handleOnlyGameCategoriesChange = useCallback(
    (change: CheckInputChanged) => {
      setOnlyGameCategories(Boolean(change.value));
    },
    []
  );

  const handleRemoveStaleIndexersChange = useCallback(
    (change: CheckInputChanged) => {
      setRemoveStaleIndexers(Boolean(change.value));
    },
    []
  );

  const handleIndexerCheckboxChange = useCallback(
    (e: React.ChangeEvent<HTMLInputElement>) => {
      const id = Number(e.currentTarget.dataset.indexerId);

      if (Number.isFinite(id)) {
        handleToggleIndexer(id);
      }
    },
    [handleToggleIndexer]
  );

  const handleSync = useCallback(() => {
    setTestResult(null);
    syncIndexers({
      url: url.trim(),
      apiKey: apiKey.trim(),
      syncUsenet,
      syncTorrent,
      onlyGameCategories,
      removeStaleIndexers,
      selectedIndexerIds: remoteIndexers.length > 0 ? selectedIds : [],
    });
  }, [
    syncIndexers,
    url,
    apiKey,
    syncUsenet,
    syncTorrent,
    onlyGameCategories,
    removeStaleIndexers,
    remoteIndexers.length,
    selectedIds,
  ]);

  return (
    <ModalContent onModalClose={onModalClose}>
      <ModalHeader>{translate('ProwlarrIndexerSync')}</ModalHeader>

      <ModalBody>
        <p className={styles.intro}>{translate('ProwlarrIndexerSyncIntro')}</p>

        <FormRow>
          <FormLabel>{translate('ProwlarrUrl')}</FormLabel>
          <FormInput
            type={inputTypes.TEXT}
            name="prowlarrUrl"
            value={url}
            placeholder="http://localhost:9696"
            onChange={handleUrlChange}
          />
        </FormRow>

        <FormRow>
          <FormLabel>{translate('ProwlarrApiKey')}</FormLabel>
          <FormInput
            type={inputTypes.PASSWORD}
            name="prowlarrApiKey"
            value={apiKey}
            placeholder={translate('ProwlarrApiKeyPlaceholder')}
            onChange={handleApiKeyChange}
          />
        </FormRow>

        <FormRow>
          <FormLabel>{translate('ProwlarrSyncUsenet')}</FormLabel>
          <FormInput
            type={inputTypes.CHECK}
            name="syncUsenet"
            value={syncUsenet}
            onChange={handleSyncUsenetChange}
          />
        </FormRow>

        <FormRow>
          <FormLabel>{translate('ProwlarrSyncTorrent')}</FormLabel>
          <FormInput
            type={inputTypes.CHECK}
            name="syncTorrent"
            value={syncTorrent}
            onChange={handleSyncTorrentChange}
          />
        </FormRow>

        <FormRow>
          <FormLabel>{translate('ProwlarrOnlyGameCategories')}</FormLabel>
          <FormInput
            type={inputTypes.CHECK}
            name="onlyGameCategories"
            value={onlyGameCategories}
            onChange={handleOnlyGameCategoriesChange}
          />
        </FormRow>

        <FormRow>
          <FormLabel>{translate('ProwlarrRemoveStaleIndexers')}</FormLabel>
          <FormInput
            type={inputTypes.CHECK}
            name="removeStaleIndexers"
            value={removeStaleIndexers}
            onChange={handleRemoveStaleIndexersChange}
          />
        </FormRow>

        {testResult ? (
          <Alert kind={testResult.success ? kinds.SUCCESS : kinds.DANGER}>
            {testResult.message}
          </Alert>
        ) : null}

        {syncResult ? (
          <Alert kind={syncResult.success ? kinds.SUCCESS : kinds.DANGER}>
            {syncResult.message}
          </Alert>
        ) : null}

        {remoteIndexers.length > 0 ? (
          <div>
            <div className={styles.indexerListHeader}>
              <span>
                {translate('ProwlarrDiscoveredIndexers', {
                  count: remoteIndexers.length,
                })}
              </span>
            </div>
            <div className={styles.indexerList}>
              {remoteIndexers.map((indexer) => {
                const checked = selectedIds.includes(indexer.id);

                return (
                  <label key={indexer.id} className={styles.indexerRow}>
                    <span className={styles.indexerMain}>
                      <input
                        type="checkbox"
                        checked={checked}
                        data-indexer-id={indexer.id}
                        onChange={handleIndexerCheckboxChange}
                      />
                      <span>{indexer.name}</span>
                    </span>
                    <span className={styles.indexerMeta}>
                      <span className={styles.badge}>{indexer.protocol}</span>
                      <span>
                        {indexer.hasConsoleCategories
                          ? translate('ProwlarrConsoleCategoriesCount', {
                              count: indexer.consoleCategories.length,
                            })
                          : translate('ProwlarrDefaultConsoleCategories')}
                      </span>
                      {indexer.alreadySynced ? (
                        <span className={styles.badgeSynced}>
                          {translate('Synced')}
                        </span>
                      ) : null}
                    </span>
                  </label>
                );
              })}
            </div>
          </div>
        ) : null}
      </ModalBody>

      <ModalFooter>
        <div className={styles.footer}>
          <Button kind={kinds.DEFAULT} onPress={onModalClose}>
            {translate('Close')}
          </Button>

          <div className={styles.footerActions}>
            <SpinnerButton
              kind={kinds.DEFAULT}
              isSpinning={isTesting || isLoadingIndexers}
              isDisabled={!url.trim() || !apiKey.trim()}
              onPress={handleTestAndLoad}
            >
              {translate('ProwlarrTestAndLoadIndexers')}
            </SpinnerButton>

            <SpinnerButton
              kind={kinds.PRIMARY}
              isSpinning={isSyncing}
              isDisabled={!url.trim() || !apiKey.trim()}
              onPress={handleSync}
            >
              {translate('ProwlarrSyncIndexers')}
            </SpinnerButton>
          </div>
        </div>
      </ModalFooter>
    </ModalContent>
  );
}
