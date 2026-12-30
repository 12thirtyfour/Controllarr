import React, { useCallback, useMemo } from 'react';
import Icon from 'Components/Icon';
import Label from 'Components/Label';
import IconButton from 'Components/Link/IconButton';
import ConfirmModal from 'Components/Modal/ConfirmModal';
import TableRowCell from 'Components/Table/Cells/TableRowCell';
import Column from 'Components/Table/Column';
import TableRow from 'Components/Table/TableRow';
import GameLanguages from 'Game/GameLanguages';
import useModalOpenState from 'Helpers/Hooks/useModalOpenState';
import { icons, kinds, sizes } from 'Helpers/Props';
import { RomFile } from 'RomFile/RomFile';
import formatBytes from 'Utilities/Number/formatBytes';
import translate from 'Utilities/String/translate';
import styles from './RomFileRow.module.css';

interface RomFileRowProps
  extends Pick<RomFile, 'path' | 'size' | 'languages'> {
  gameId?: number;
  platformId?: number;
  romFileId?: number;
  crc32?: string | null;
  md5?: string | null;
  sha1?: string | null;
  datVerified?: boolean;
  verificationStatus?: string | null;
  datName?: string | null;
  columns: Column[];
  onDeleteRomFile(): void;
}

function getFileExtension(filePath: string): string | null {
  if (!filePath) {
    return null;
  }

  const fileName = filePath.split(/[\\/]/).pop() ?? '';
  const dotIndex = fileName.lastIndexOf('.');

  if (dotIndex <= 0 || dotIndex === fileName.length - 1) {
    return null;
  }

  return fileName.slice(dotIndex).toUpperCase();
}

function truncateHash(hash: string, maxLength: number): string {
  if (hash.length <= maxLength) {
    return hash;
  }

  return `${hash.slice(0, maxLength)}…`;
}

function RomFileRow(props: RomFileRowProps) {
  const {
    gameId,
    platformId,
    romFileId,
    path,
    size,
    languages,
    crc32,
    md5,
    sha1,
    datVerified,
    verificationStatus,
    datName,
    columns,
    onDeleteRomFile,
  } = props;

  const [
    isRemoveRomFileModalOpen,
    setRemoveRomFileModalOpen,
    setRemoveRomFileModalClosed,
  ] = useModalOpenState(false);

  const handleRemoveRomFilePress = useCallback(() => {
    onDeleteRomFile();

    setRemoveRomFileModalClosed();
  }, [onDeleteRomFile, setRemoveRomFileModalClosed]);

  const fileExtension = useMemo(() => getFileExtension(path), [path]);

  const normalizedStatus = verificationStatus?.trim().toLowerCase();
  const isVerified =
    datVerified === true ||
    normalizedStatus === 'verified' ||
    normalizedStatus === 'matched';
  const isUnverified =
    datVerified === false ||
    normalizedStatus === 'unverified' ||
    normalizedStatus === 'mismatch';

  const playNowUrl =
    gameId && romFileId
      ? `/webplayer?gameId=${gameId}&romFileId=${romFileId}`
      : undefined;
  const romPatcherUrl =
    platformId && romFileId
      ? `/rom-patcher?platformId=${platformId}&romFileId=${romFileId}`
      : undefined;

  return (
    <TableRow>
      {columns.map(({ name, isVisible }) => {
        if (!isVisible) {
          return null;
        }

        if (name === 'path') {
          return (
            <TableRowCell key={name} className={styles.path}>
              <div className={styles.pathContent}>
                <span className={styles.pathText}>{path}</span>
                {fileExtension ? (
                  <Label kind={kinds.INFO} size={sizes.SMALL}>
                    {fileExtension}
                  </Label>
                ) : null}
              </div>
            </TableRowCell>
          );
        }

        if (name === 'verification') {
          const hasHashes = Boolean(crc32 || md5 || sha1);

          return (
            <TableRowCell key={name} className={styles.verification}>
              <div className={styles.verificationContent}>
                {isVerified ? (
                  <Label
                    kind={kinds.SUCCESS}
                    size={sizes.SMALL}
                    title={
                      datName
                        ? `Verified against ${datName}`
                        : 'DAT Hash Verified'
                    }
                  >
                    <Icon name={icons.CHECK_CIRCLE} size={11} /> DAT Verified
                  </Label>
                ) : isUnverified ? (
                  <Label
                    kind={kinds.WARNING}
                    size={sizes.SMALL}
                    title="ROM hash not matched in DAT catalog"
                  >
                    Unverified
                  </Label>
                ) : null}

                {crc32 ? (
                  <span
                    className={styles.hashChip}
                    title={`CRC32: ${crc32}`}
                  >
                    CRC32: {truncateHash(crc32, 8)}
                  </span>
                ) : null}

                {md5 ? (
                  <span className={styles.hashChip} title={`MD5: ${md5}`}>
                    MD5: {truncateHash(md5, 8)}
                  </span>
                ) : null}

                {sha1 ? (
                  <span className={styles.hashChip} title={`SHA-1: ${sha1}`}>
                    SHA-1: {truncateHash(sha1, 10)}
                  </span>
                ) : null}

                {!isVerified && !isUnverified && !hasHashes ? (
                  <span className={styles.noHashText}>
                    {fileExtension ? `${fileExtension} ROM` : '—'}
                  </span>
                ) : null}
              </div>
            </TableRowCell>
          );
        }

        if (name === 'size') {
          return <TableRowCell key={name}>{formatBytes(size)}</TableRowCell>;
        }

        if (name === 'languages') {
          return (
            <TableRowCell key={name} className={styles.languages}>
              <GameLanguages languages={languages} />
            </TableRowCell>
          );
        }

        if (name === 'actions') {
          return (
            <TableRowCell key={name} className={styles.actions}>
              {playNowUrl ? (
                <IconButton
                  title="Play Now"
                  aria-label="Play Now"
                  name={icons.PLAY}
                  to={playNowUrl}
                />
              ) : null}

              {romPatcherUrl ? (
                <IconButton
                  title="Open in ROM Patcher"
                  aria-label="Open in ROM Patcher"
                  name={icons.EDIT}
                  to={romPatcherUrl}
                />
              ) : null}

              <IconButton
                title={translate('DeleteGameFromDisk')}
                aria-label={translate('DeleteGameFromDisk')}
                name={icons.REMOVE}
                onPress={setRemoveRomFileModalOpen}
              />
            </TableRowCell>
          );
        }

        return null;
      })}

      <ConfirmModal
        isOpen={isRemoveRomFileModalOpen}
        kind={kinds.DANGER}
        title={translate('DeleteRomFile')}
        message={translate('DeleteRomFileMessage', { path })}
        confirmLabel={translate('Delete')}
        onConfirm={handleRemoveRomFilePress}
        onCancel={setRemoveRomFileModalClosed}
      />
    </TableRow>
  );
}

export default RomFileRow;
