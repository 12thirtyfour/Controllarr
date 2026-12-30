import React, { useCallback, useEffect, useMemo, useState } from 'react';
import { useSelect } from 'App/Select/SelectContext';
import Icon from 'Components/Icon';
import Label from 'Components/Label';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import TableRowCell from 'Components/Table/Cells/TableRowCell';
import TableRowCellButton from 'Components/Table/Cells/TableRowCellButton';
import TableSelectCell from 'Components/Table/Cells/TableSelectCell';
import Column from 'Components/Table/Column';
import TableRow from 'Components/Table/TableRow';
import Popover from 'Components/Tooltip/Popover';
import Game from 'Game/Game';
import GameLanguages from 'Game/GameLanguages';
import getReleaseTypeName from 'Game/getReleaseTypeName';
import IndexerFlags from 'Game/IndexerFlags';
import { icons, kinds, sizes, tooltipPositions } from 'Helpers/Props';
import SelectGameModal from 'InteractiveImport/Game/SelectGameModal';
import { SelectedGame } from 'InteractiveImport/Game/SelectGameModalContent';
import SelectIndexerFlagsModal from 'InteractiveImport/IndexerFlags/SelectIndexerFlagsModal';
import InteractiveImport from 'InteractiveImport/InteractiveImport';
import SelectLanguageModal from 'InteractiveImport/Language/SelectLanguageModal';
import SelectPlatformModal from 'InteractiveImport/Platform/SelectPlatformModal';
import SelectRegionModal from 'InteractiveImport/Region/SelectRegionModal';
import ReleaseType from 'InteractiveImport/ReleaseType';
import SelectReleaseTypeModal from 'InteractiveImport/ReleaseType/SelectReleaseTypeModal';
import { useUpdateInteractiveImportItem } from 'InteractiveImport/useInteractiveImport';
import Language from 'Language/Language';
import Series from 'Platform/Platform';
import { QualityModel } from 'Quality/Quality';
import formatSeason from 'Region/formatRegion';
import { SelectStateInputProps } from 'typings/props';
import Rejection from 'typings/Rejection';
import formatBytes from 'Utilities/Number/formatBytes';
import translate from 'Utilities/String/translate';
import InteractiveImportRowCellPlaceholder from './InteractiveImportRowCellPlaceholder';
import styles from './InteractiveImportRow.module.css';

type SelectType =
  | 'platform'
  | 'region'
  | 'game'
  | 'language'
  | 'indexerFlags'
  | 'releaseType';

type SelectedChangeProps = SelectStateInputProps & {
  hasRomFileId: boolean;
};

interface InteractiveImportRowProps {
  id: number;
  allowSeriesChange: boolean;
  relativePath: string;
  series?: Series;
  regionNumber?: number;
  games?: Game[];
  releaseGroup?: string;
  quality?: QualityModel;
  languages?: Language[];
  size: number;
  releaseType: ReleaseType;
  indexerFlags: number;
  rejections: Rejection[];
  columns: Column[];
  romFileId?: number;
  crc32?: string | null;
  md5?: string | null;
  sha1?: string | null;
  datVerified?: boolean;
  isVerified?: boolean;
  verified?: boolean;
  verificationStatus?: string | null;
  datName?: string | null;
  isReprocessing?: boolean;
  modalTitle: string;
  onReprocessItems: (ids: number[]) => void;
  onSelectedChange(result: SelectedChangeProps): void;
  onValidRowChange(id: number, isValid: boolean): void;
}

function getRomExtension(relativePath: string): string | null {
  if (!relativePath) {
    return null;
  }

  const fileName = relativePath.split(/[\\/]/).pop() ?? '';
  const lastDotIndex = fileName.lastIndexOf('.');

  if (lastDotIndex <= 0 || lastDotIndex === fileName.length - 1) {
    return null;
  }

  return fileName.slice(lastDotIndex).toUpperCase();
}

function InteractiveImportRow(props: InteractiveImportRowProps) {
  const {
    id,
    allowSeriesChange,
    relativePath,
    series,
    regionNumber,
    games = [],
    quality,
    languages,
    size,
    releaseType,
    indexerFlags,
    rejections,
    isReprocessing,
    modalTitle,
    romFileId,
    crc32,
    md5,
    sha1,
    datVerified,
    isVerified,
    verified,
    verificationStatus,
    datName,
    columns,
    onReprocessItems,
    onSelectedChange,
    onValidRowChange,
  } = props;

  const { useIsSelected } = useSelect<InteractiveImport>();
  const isSelected = useIsSelected(id);
  const { updateInteractiveImportItem } = useUpdateInteractiveImportItem();

  const isSeriesColumnVisible = useMemo(
    () => columns.find((c) => c.name === 'platform')?.isVisible ?? false,
    [columns]
  );
  const isIndexerFlagsColumnVisible = useMemo(
    () => columns.find((c) => c.name === 'indexerFlags')?.isVisible ?? false,
    [columns]
  );

  const [selectModalOpen, setSelectModalOpen] = useState<SelectType | null>(
    null
  );

  useEffect(
    () => {
      if (
        allowSeriesChange &&
        series &&
        regionNumber != null &&
        games.length &&
        languages &&
        size > 0
      ) {
        onSelectedChange({
          id,
          hasRomFileId: !!romFileId,
          value: true,
          shiftKey: false,
        });
      }
    },
    // eslint-disable-next-line react-hooks/exhaustive-deps
    []
  );

  useEffect(() => {
    const isValid = !!(
      series &&
      regionNumber != null &&
      games.length &&
      languages
    );

    if (isSelected && !isValid) {
      onValidRowChange(id, false);
    } else {
      onValidRowChange(id, true);
    }
  }, [
    id,
    series,
    regionNumber,
    games,
    quality,
    languages,
    isSelected,
    onValidRowChange,
  ]);

  const handleSelectedChange = useCallback(
    (result: SelectStateInputProps) => {
      onSelectedChange({
        ...result,
        hasRomFileId: !!romFileId,
      });
    },
    [romFileId, onSelectedChange]
  );

  const selectRowAfterChange = useCallback(() => {
    if (!isSelected) {
      onSelectedChange({
        id,
        hasRomFileId: !!romFileId,
        value: true,
        shiftKey: false,
      });
    }
  }, [id, romFileId, isSelected, onSelectedChange]);

  const onSelectModalClose = useCallback(() => {
    setSelectModalOpen(null);
  }, [setSelectModalOpen]);

  const onSelectSeriesPress = useCallback(() => {
    setSelectModalOpen('platform');
  }, [setSelectModalOpen]);

  const onSeriesSelect = useCallback(
    (series: Series) => {
      updateInteractiveImportItem(id, {
        series,
        regionNumber: undefined,
        games: [],
      });

      onReprocessItems([id]);
      setSelectModalOpen(null);
      selectRowAfterChange();
    },
    [
      id,
      updateInteractiveImportItem,
      onReprocessItems,
      setSelectModalOpen,
      selectRowAfterChange,
    ]
  );

  const onSelectSeasonPress = useCallback(() => {
    setSelectModalOpen('region');
  }, [setSelectModalOpen]);

  const onSeasonSelect = useCallback(
    (regionNumber: number) => {
      updateInteractiveImportItem(id, {
        regionNumber,
        games: [],
      });

      onReprocessItems([id]);
      setSelectModalOpen(null);
      selectRowAfterChange();
    },
    [
      id,
      updateInteractiveImportItem,
      onReprocessItems,
      setSelectModalOpen,
      selectRowAfterChange,
    ]
  );

  const onSelectGamePress = useCallback(() => {
    setSelectModalOpen('game');
  }, [setSelectModalOpen]);

  const onGamesSelect = useCallback(
    (selectedGames: SelectedGame[]) => {
      const games = selectedGames[0].games;
      const updates: {
        games: typeof games;
        regionNumber?: number;
      } = { games };

      if (regionNumber == null && games[0]?.regionNumber != null) {
        updates.regionNumber = games[0].regionNumber;
      }

      updateInteractiveImportItem(id, updates);
      onReprocessItems([id]);

      setSelectModalOpen(null);
      selectRowAfterChange();
    },
    [
      id,
      regionNumber,
      updateInteractiveImportItem,
      onReprocessItems,
      setSelectModalOpen,
      selectRowAfterChange,
    ]
  );

  const onSelectLanguagePress = useCallback(() => {
    setSelectModalOpen('language');
  }, [setSelectModalOpen]);

  const onLanguagesSelect = useCallback(
    (languages: Language[]) => {
      updateInteractiveImportItem(id, { languages });
      onReprocessItems([id]);

      setSelectModalOpen(null);
      selectRowAfterChange();
    },
    [
      id,
      updateInteractiveImportItem,
      onReprocessItems,
      setSelectModalOpen,
      selectRowAfterChange,
    ]
  );

  const onSelectReleaseTypePress = useCallback(() => {
    setSelectModalOpen('releaseType');
  }, [setSelectModalOpen]);

  const onReleaseTypeSelect = useCallback(
    (releaseType: ReleaseType) => {
      updateInteractiveImportItem(id, { releaseType });
      onReprocessItems([id]);

      setSelectModalOpen(null);
      selectRowAfterChange();
    },
    [
      id,
      updateInteractiveImportItem,
      onReprocessItems,
      setSelectModalOpen,
      selectRowAfterChange,
    ]
  );

  const onSelectIndexerFlagsPress = useCallback(() => {
    setSelectModalOpen('indexerFlags');
  }, [setSelectModalOpen]);

  const onIndexerFlagsSelect = useCallback(
    (indexerFlags: number) => {
      updateInteractiveImportItem(id, { indexerFlags });
      onReprocessItems([id]);

      setSelectModalOpen(null);
      selectRowAfterChange();
    },
    [
      id,
      updateInteractiveImportItem,
      onReprocessItems,
      setSelectModalOpen,
      selectRowAfterChange,
    ]
  );

  const platformTitle = series ? series.title : '';

  const gameInfo = games.map((game) => {
    return <div key={game.id}>{game.title}</div>;
  });

  const requiresSeasonNumber = isNaN(Number(regionNumber));
  const showSeriesPlaceholder = isSelected && !series;
  const showSeasonNumberPlaceholder =
    isSelected && !!series && requiresSeasonNumber && !isReprocessing;
  const showGamesPlaceholder =
    isSelected && Number.isInteger(regionNumber) && !games.length;
  const showLanguagePlaceholder = isSelected && !languages;
  const showIndexerFlagsPlaceholder = isSelected && !indexerFlags;
  const romExtension = useMemo(
    () => getRomExtension(relativePath),
    [relativePath]
  );
  const isUnknownReleaseType = !releaseType || releaseType === 'unknown';

  const normalizedVerificationStatus = verificationStatus?.trim().toLowerCase();
  const isDatVerified =
    datVerified === true ||
    isVerified === true ||
    verified === true ||
    normalizedVerificationStatus === 'verified' ||
    normalizedVerificationStatus === 'matched';
  const isDatUnverified =
    datVerified === false ||
    isVerified === false ||
    verified === false ||
    normalizedVerificationStatus === 'unverified' ||
    normalizedVerificationStatus === 'mismatch';
  const hasHashInfo = Boolean(crc32 || md5 || sha1);
  const fullHashTooltip = [
    datName ? `DAT: ${datName}` : null,
    crc32 ? `CRC32: ${crc32}` : null,
    md5 ? `MD5: ${md5}` : null,
    sha1 ? `SHA-1: ${sha1}` : null,
  ]
    .filter(Boolean)
    .join('\n');

  return (
    <TableRow>
      <TableSelectCell
        id={id}
        isSelected={isSelected}
        onSelectedChange={handleSelectedChange}
      />

      <TableRowCell className={styles.relativePath} title={relativePath}>
        <div>{relativePath}</div>
        {isDatVerified || isDatUnverified || hasHashInfo ? (
          <div className={styles.verificationBadges}>
            {isDatVerified ? (
              <Label
                kind={kinds.SUCCESS}
                size={sizes.SMALL}
                title={fullHashTooltip || 'DAT Hash Verified'}
              >
                <Icon name={icons.CHECK_CIRCLE} size={11} /> DAT Verified
              </Label>
            ) : isDatUnverified ? (
              <Label
                kind={kinds.WARNING}
                size={sizes.SMALL}
                title={fullHashTooltip || 'Unverified ROM hash'}
              >
                Unverified
              </Label>
            ) : null}

            {crc32 ? (
              <span
                className={styles.hashChip}
                title={`CRC32: ${crc32}`}
              >
                CRC32: {crc32.slice(0, 8)}
              </span>
            ) : null}

            {!crc32 && sha1 ? (
              <span
                className={styles.hashChip}
                title={`SHA-1: ${sha1}`}
              >
                SHA-1: {sha1.slice(0, 10)}…
              </span>
            ) : null}

            {!crc32 && !sha1 && md5 ? (
              <span className={styles.hashChip} title={`MD5: ${md5}`}>
                MD5: {md5.slice(0, 8)}…
              </span>
            ) : null}
          </div>
        ) : null}
      </TableRowCell>

      {isSeriesColumnVisible ? (
        <TableRowCellButton
          isDisabled={!allowSeriesChange}
          title={
            allowSeriesChange ? translate('ClickToChangePlatform') : undefined
          }
          onPress={onSelectSeriesPress}
        >
          {showSeriesPlaceholder ? (
            <InteractiveImportRowCellPlaceholder />
          ) : (
            platformTitle
          )}
        </TableRowCellButton>
      ) : null}

      <TableRowCellButton
        isDisabled={!series}
        title={series ? translate('ClickToChangeRegion') : undefined}
        onPress={onSelectSeasonPress}
      >
        {showSeasonNumberPlaceholder ? (
          <InteractiveImportRowCellPlaceholder />
        ) : (
          (regionNumber == null
            ? null
            : formatSeason(regionNumber, false, series?.titleSlug)) ??
          regionNumber
        )}

        {isReprocessing && regionNumber == null ? (
          <LoadingIndicator className={styles.reprocessing} size={20} />
        ) : null}
      </TableRowCellButton>

      <TableRowCellButton
        isDisabled={!series}
        title={series ? translate('ClickToChangeGame') : undefined}
        onPress={onSelectGamePress}
      >
        {showGamesPlaceholder ? (
          <InteractiveImportRowCellPlaceholder />
        ) : (
          gameInfo
        )}
      </TableRowCellButton>

      <TableRowCellButton
        className={styles.languages}
        title={translate('ClickToChangeLanguage')}
        onPress={onSelectLanguagePress}
      >
        {showLanguagePlaceholder && <InteractiveImportRowCellPlaceholder />}

        {!showLanguagePlaceholder && !!languages && (
          <GameLanguages className={styles.label} languages={languages} />
        )}
      </TableRowCellButton>

      <TableRowCell>{formatBytes(size)}</TableRowCell>

      <TableRowCellButton
        title={translate('ClickToChangeReleaseType')}
        onPress={onSelectReleaseTypePress}
      >
        {isUnknownReleaseType && romExtension ? (
          <Label kind={kinds.INFO} size={sizes.SMALL}>
            {romExtension}
          </Label>
        ) : (
          <>
            {getReleaseTypeName(releaseType)}
            {romExtension ? (
              <>
                {' '}
                <Label kind={kinds.DEFAULT} size={sizes.SMALL}>
                  {romExtension}
                </Label>
              </>
            ) : null}
          </>
        )}
      </TableRowCellButton>

      {isIndexerFlagsColumnVisible ? (
        <TableRowCellButton
          title={translate('ClickToChangeIndexerFlags')}
          onPress={onSelectIndexerFlagsPress}
        >
          {showIndexerFlagsPlaceholder ? (
            <InteractiveImportRowCellPlaceholder isOptional={true} />
          ) : (
            <>
              {indexerFlags ? (
                <Popover
                  anchor={<Icon name={icons.FLAG} />}
                  isAnchorFocusable={false}
                  title={translate('IndexerFlags')}
                  body={<IndexerFlags indexerFlags={indexerFlags} />}
                  position={tooltipPositions.LEFT}
                />
              ) : null}
            </>
          )}
        </TableRowCellButton>
      ) : null}

      <TableRowCell>
        {rejections.length ? (
          <Popover
            anchor={<Icon name={icons.DANGER} kind={kinds.DANGER} />}
            title={translate('ReleaseRejected')}
            body={
              <ul>
                {rejections.map((rejection, index) => {
                  return <li key={index}>{rejection.message}</li>;
                })}
              </ul>
            }
            position={tooltipPositions.LEFT}
            canFlip={false}
          />
        ) : null}
      </TableRowCell>

      <SelectPlatformModal
        isOpen={selectModalOpen === 'platform'}
        modalTitle={modalTitle}
        onSeriesSelect={onSeriesSelect}
        onModalClose={onSelectModalClose}
      />

      <SelectRegionModal
        isOpen={selectModalOpen === 'region'}
        platformId={series?.id}
        modalTitle={modalTitle}
        onSeasonSelect={onSeasonSelect}
        onModalClose={onSelectModalClose}
      />

      <SelectGameModal
        isOpen={selectModalOpen === 'game'}
        selectedIds={[id]}
        platformId={series?.id}
        regionNumber={regionNumber}
        selectedDetails={relativePath}
        modalTitle={modalTitle}
        onGamesSelect={onGamesSelect}
        onModalClose={onSelectModalClose}
      />

      <SelectLanguageModal
        isOpen={selectModalOpen === 'language'}
        languageIds={languages ? languages.map((l) => l.id) : []}
        modalTitle={modalTitle}
        onLanguagesSelect={onLanguagesSelect}
        onModalClose={onSelectModalClose}
      />

      <SelectReleaseTypeModal
        isOpen={selectModalOpen === 'releaseType'}
        releaseType={releaseType ?? 'unknown'}
        modalTitle={modalTitle}
        onReleaseTypeSelect={onReleaseTypeSelect}
        onModalClose={onSelectModalClose}
      />

      <SelectIndexerFlagsModal
        isOpen={selectModalOpen === 'indexerFlags'}
        indexerFlags={indexerFlags ?? 0}
        modalTitle={modalTitle}
        onIndexerFlagsSelect={onIndexerFlagsSelect}
        onModalClose={onSelectModalClose}
      />
    </TableRow>
  );
}

export default InteractiveImportRow;
