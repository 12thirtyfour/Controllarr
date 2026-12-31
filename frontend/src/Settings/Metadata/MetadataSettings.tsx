import React, {
  useCallback,
  useEffect,
  useMemo,
  useRef,
  useState,
} from 'react';
import Alert from 'Components/Alert';
import FieldSet from 'Components/FieldSet';
import CheckInput from 'Components/Form/CheckInput';
import Form from 'Components/Form/Form';
import FormInputHelpText from 'Components/Form/FormInputHelpText';
import FormLabel from 'Components/Form/FormLabel';
import FormRow from 'Components/Form/FormRow';
import Button from 'Components/Link/Button';
import PageContentBody from 'Components/Page/PageContentBody';
import PageHeading from 'Components/Page/PageHeading';
import settingsCardStyles from 'Components/SettingsCard/SettingsCard.module.css';
import useApiMutation from 'Helpers/Hooks/useApiMutation';
import useApiQuery from 'Helpers/Hooks/useApiQuery';
import { kinds, sizes } from 'Helpers/Props';
import settingsStyles from 'Settings/Settings.module.css';
import SettingsPage from 'Settings/SettingsPage';
import { InputChanged } from 'typings/inputs';
import translate from 'Utilities/String/translate';
import DatVerificationMatrixSection from './DatVerificationMatrixSection';
import {
  loadLocalMetadataSettings,
  mergeWithDefaults,
  MetadataScraperConfig,
  MetadataScraperTestResult,
  STORAGE_KEY,
  UnifiedMetadataSettings,
} from './MetadataSettingsTypes';
import ScraperEditModal from './ScraperEditModal';
import ScraperSettingsCard from './ScraperSettingsCard';

interface ScraperPriorityControlsProps {
  scraperId: string;
  canMoveUp: boolean;
  canMoveDown: boolean;
  onMoveUp: (scraperId: string) => void;
  onMoveDown: (scraperId: string) => void;
}

function ScraperPriorityControls({
  scraperId,
  canMoveUp,
  canMoveDown,
  onMoveUp,
  onMoveDown,
}: ScraperPriorityControlsProps) {
  const handleMoveUpPress = useCallback(() => {
    onMoveUp(scraperId);
  }, [onMoveUp, scraperId]);

  const handleMoveDownPress = useCallback(() => {
    onMoveDown(scraperId);
  }, [onMoveDown, scraperId]);

  return (
    <div
      style={{
        display: 'flex',
        justifyContent: 'flex-end',
        gap: 4,
      }}
    >
      <Button
        size={sizes.SMALL}
        isDisabled={!canMoveUp}
        onPress={handleMoveUpPress}
      >
        ↑ Higher
      </Button>
      <Button
        size={sizes.SMALL}
        isDisabled={!canMoveDown}
        onPress={handleMoveDownPress}
      >
        ↓ Lower
      </Button>
    </div>
  );
}

function sanitizeSettingsForLocalStorage(
  settings: UnifiedMetadataSettings
): UnifiedMetadataSettings {
  return {
    ...settings,
    scrapers: (settings.scrapers ?? []).map((scraper) => ({
      ...scraper,
      username: '',
      password: '',
      devId: '',
      devPassword: '',
      clientId: '',
      clientSecret: '',
      apiKey: '',
    })),
  };
}

function MetadataSettings() {
  const [settings, setSettings] = useState<UnifiedMetadataSettings>(
    loadLocalMetadataSettings
  );
  const [hasPendingChanges, setHasPendingChanges] = useState(false);
  const hasPendingChangesRef = useRef(false);
  hasPendingChangesRef.current = hasPendingChanges;
  const [savedNotice, setSavedNotice] = useState(false);
  const [editingScraperId, setEditingScraperId] = useState<string | null>(null);
  const [scraperTestResult, setScraperTestResult] =
    useState<MetadataScraperTestResult | null>(null);

  const { data: serverSettings } = useApiQuery<UnifiedMetadataSettings>({
    path: '/gamemetadata/settings',
  });

  useEffect(() => {
    if (serverSettings && !hasPendingChangesRef.current) {
      const merged = mergeWithDefaults(serverSettings);
      setSettings(merged);

      try {
        window.localStorage.setItem(
          STORAGE_KEY,
          JSON.stringify(sanitizeSettingsForLocalStorage(merged))
        );
      } catch {
        // Ignore storage quota errors
      }
    }
  }, [serverSettings]);

  const { mutate: saveToServer } = useApiMutation<
    UnifiedMetadataSettings,
    UnifiedMetadataSettings
  >({
    path: '/gamemetadata/settings',
    method: 'POST',
    mutationOptions: {
      onSuccess: (saved) => {
        const merged = mergeWithDefaults(saved);
        setSettings(merged);

        try {
          window.localStorage.setItem(STORAGE_KEY, JSON.stringify(merged));
        } catch {
          // Ignore storage quota errors
        }

        setHasPendingChanges(false);
        setSavedNotice(true);
      },
    },
  });

  const { mutate: testScraperConnection, isPending: isTestingScraper } =
    useApiMutation<MetadataScraperTestResult, MetadataScraperConfig>({
      path: '/gamemetadata/scrapers/test',
      method: 'POST',
      mutationOptions: {
        onSuccess: (result, testedScraper) => {
          setScraperTestResult(result);

          if (result.quotaSummary) {
            setSettings((prev) => ({
              ...prev,
              scrapers: prev.scrapers.map((s) =>
                s.id === testedScraper.id
                  ? { ...s, quotaSummary: result.quotaSummary }
                  : s
              ),
            }));
          }
        },
        onError: () => {
          setScraperTestResult({
            success: false,
            message: 'Failed to contact server to test scraper connection.',
          });
        },
      },
    });

  const persistSettings = useCallback(
    (nextSettings: UnifiedMetadataSettings) => {
      try {
        window.localStorage.setItem(
          STORAGE_KEY,
          JSON.stringify(sanitizeSettingsForLocalStorage(nextSettings))
        );
      } catch {
        // Ignore storage quota errors
      }

      saveToServer(nextSettings);
    },
    [saveToServer]
  );

  const updateScraperField = useCallback(
    <K extends keyof MetadataScraperConfig>(
      scraperId: string,
      field: K,
      value: MetadataScraperConfig[K]
    ) => {
      setSettings((prev) => ({
        ...prev,
        scrapers: prev.scrapers.map((s) =>
          s.id === scraperId ? { ...s, [field]: value } : s
        ),
      }));
      setHasPendingChanges(true);
      setSavedNotice(false);
    },
    []
  );

  const handleGamelistToggle = useCallback(
    ({ value }: InputChanged<boolean>) => {
      setSettings((prev) => ({
        ...prev,
        generateGamelistXml: Boolean(value),
      }));
      setHasPendingChanges(true);
      setSavedNotice(false);
    },
    []
  );

  const handleSavePress = useCallback(() => {
    persistSettings(settings);
  }, [persistSettings, settings]);

  const handleModalSavePress = useCallback(() => {
    persistSettings(settings);
    setEditingScraperId(null);
    setScraperTestResult(null);
  }, [persistSettings, settings]);

  const handleCloseScraperModal = useCallback(() => {
    setEditingScraperId(null);
    setScraperTestResult(null);
  }, []);

  const handleTestScraperConnection = useCallback(
    (scraper: MetadataScraperConfig) => {
      setScraperTestResult(null);
      testScraperConnection(scraper);
    },
    [testScraperConnection]
  );

  const handleScraperFieldChange = useCallback(
    ({ name, value }: InputChanged) => {
      if (!editingScraperId) {
        return;
      }

      const field = name.slice(
        editingScraperId.length + 1
      ) as keyof MetadataScraperConfig;

      if (field === 'priority') {
        updateScraperField(
          editingScraperId,
          field,
          Math.max(1, Number(value) || 1)
        );
      } else if (
        field === 'username' ||
        field === 'password' ||
        field === 'devId' ||
        field === 'devPassword' ||
        field === 'clientId' ||
        field === 'clientSecret' ||
        field === 'apiKey'
      ) {
        updateScraperField(editingScraperId, field, String(value ?? ''));
      } else {
        updateScraperField(
          editingScraperId,
          field as
            | 'enabled'
            | 'publishingMetadata'
            | 'boxArt2d'
            | 'boxArt3d'
            | 'screenshots'
            | 'titleScreens'
            | 'clearLogos'
            | 'videoPreviews'
            | 'manualsPdf',
          Boolean(value)
        );
      }
    },
    [editingScraperId, updateScraperField]
  );

  const sortedScrapers = useMemo(
    () => [...settings.scrapers].sort((a, b) => a.priority - b.priority),
    [settings.scrapers]
  );

  const handleMoveScraperPriority = useCallback(
    (scraperId: string, direction: -1 | 1) => {
      const idx = sortedScrapers.findIndex((s) => s.id === scraperId);
      const swapIdx = idx + direction;

      if (idx < 0 || swapIdx < 0 || swapIdx >= sortedScrapers.length) {
        return;
      }

      const reordered = [...sortedScrapers];
      const [moved] = reordered.splice(idx, 1);
      reordered.splice(swapIdx, 0, moved);

      reordered.forEach((scraper, index) => {
        if (scraper.priority !== index + 1) {
          updateScraperField(scraper.id, 'priority', index + 1);
        }
      });
    },
    [sortedScrapers, updateScraperField]
  );

  const handleMoveScraperPriorityUp = useCallback(
    (scraperId: string) => {
      handleMoveScraperPriority(scraperId, -1);
    },
    [handleMoveScraperPriority]
  );

  const handleMoveScraperPriorityDown = useCallback(
    (scraperId: string) => {
      handleMoveScraperPriority(scraperId, 1);
    },
    [handleMoveScraperPriority]
  );

  const editingScraper =
    settings.scrapers.find((s) => s.id === editingScraperId) ?? null;

  return (
    <SettingsPage
      title={translate('MetadataSettings')}
      showSave={true}
      hasPendingChanges={hasPendingChanges}
      onSavePress={handleSavePress}
    >
      <PageContentBody>
        <div className={settingsStyles.section}>
          <PageHeading
            scope={translate('Settings')}
            title={translate('Metadata')}
          />

          {savedNotice ? (
            <Alert kind={kinds.SUCCESS}>
              Metadata scrapers, priorities, rate-limit fail-safes, and asset
              preferences saved.
            </Alert>
          ) : null}

          <FieldSet
            legend="Metadata & Artwork Scrapers"
            caption="Click any scraper card below to configure credentials, priority order (1 = highest), API rate-limit fail-safes, and artwork types. Controllarr cascades through enabled scrapers in priority order without overwriting existing files."
          >
            <div className={settingsCardStyles.grid}>
              {sortedScrapers.map((scraper, idx) => (
                <div
                  key={scraper.id}
                  style={{ display: 'flex', flexDirection: 'column', gap: 4 }}
                >
                  <ScraperSettingsCard
                    scraper={scraper}
                    onSelect={setEditingScraperId}
                  />
                  <ScraperPriorityControls
                    scraperId={scraper.id}
                    canMoveUp={idx > 0}
                    canMoveDown={idx < sortedScrapers.length - 1}
                    onMoveUp={handleMoveScraperPriorityUp}
                    onMoveDown={handleMoveScraperPriorityDown}
                  />
                </div>
              ))}
            </div>
          </FieldSet>

          <Form>
            <FieldSet
              legend="Emulation Frontend Manifest & Export Integration"
              caption="Save downloaded artwork and gamelist.xml inside each platform folder (<Platform>/media/<type>/ and <Platform>/gamelist.xml) for seamless SD card and flash-cart export"
            >
              <FormRow size={sizes.MEDIUM}>
                <FormLabel>Generate EmulationStation gamelist.xml</FormLabel>
                <FormInputHelpText text="Write and update gamelist.xml inside each platform folder referencing ./media/box2d, ./media/marquee, ./media/videos, and ./media/manuals for ES-DE, Batocera, Knulli, OnionOS, and RetroBat" />
                <CheckInput
                  name="generateGamelistXml"
                  value={settings.generateGamelistXml}
                  onChange={handleGamelistToggle}
                />
              </FormRow>
            </FieldSet>

            <DatVerificationMatrixSection />
          </Form>

          <ScraperEditModal
            scraper={editingScraper}
            testResult={scraperTestResult}
            isTesting={isTestingScraper}
            onFieldChange={handleScraperFieldChange}
            onTestConnection={handleTestScraperConnection}
            onSavePress={handleModalSavePress}
            onModalClose={handleCloseScraperModal}
          />
        </div>
      </PageContentBody>
    </SettingsPage>
  );
}

export default MetadataSettings;
