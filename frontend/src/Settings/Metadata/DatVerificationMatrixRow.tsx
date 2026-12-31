import React, { useCallback } from 'react';
import Label from 'Components/Label';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import { kinds, sizes } from 'Helpers/Props';
import {
  DatVerificationEntrySample,
  DatVerificationMatrixRow as DatVerificationMatrixRowData,
} from './MetadataSettingsTypes';
import styles from './MetadataSettings.module.css';

interface DatVerificationMatrixRowProps {
  row: DatVerificationMatrixRowData;
  isExpanded: boolean;
  entryQuery: string;
  inspectedEntries?: readonly DatVerificationEntrySample[];
  isLoadingEntries: boolean;
  onToggleRow: (platformKey: string) => void;
  onEntryQueryChange: (event: React.ChangeEvent<HTMLInputElement>) => void;
}

function DatVerificationMatrixRow({
  row,
  isExpanded,
  entryQuery,
  inspectedEntries,
  isLoadingEntries,
  onToggleRow,
  onEntryQueryChange,
}: DatVerificationMatrixRowProps) {
  const renderHashCell = (
    count: number,
    isFirstInGroup = false,
    isChd = false
  ) => {
    const pct =
      row.totalEntries > 0 && count > 0
        ? Math.min(100, Math.round((count / row.totalEntries) * 100))
        : 0;

    return (
      <td
        className={`${styles.hashCell} ${
          isFirstInGroup ? styles.groupDivider : ''
        }`}
      >
        <span className={count > 0 ? styles.hashCount : styles.hashCountZero}>
          {count > 0 ? count.toLocaleString() : '—'}
        </span>
        {count > 0 ? (
          <div
            className={styles.coverageTrack}
            title={`${pct}% of cached entries (${count.toLocaleString()} / ${row.totalEntries.toLocaleString()})`}
          >
            <div
              className={
                isChd ? styles.coverageFillAccent : styles.coverageFill
              }
              style={{ width: `${pct}%` }}
            />
          </div>
        ) : null}
      </td>
    );
  };

  const handleRowClick = useCallback(() => {
    onToggleRow(row.platformKey);
  }, [onToggleRow, row.platformKey]);

  return (
    <>
      <tr
        className={`${styles.matrixRow} ${
          isExpanded ? styles.matrixRowExpanded : ''
        }`}
        onClick={handleRowClick}
      >
        <td className={styles.platformCell}>
          <div className={styles.platformRowTop}>
            <span className={styles.chevron}>{isExpanded ? '▼' : '▶'}</span>
            <span className={styles.platformName}>{row.platformName}</span>
            {row.inLibrary ? (
              <Label kind={kinds.INFO} size={sizes.SMALL}>
                Library
              </Label>
            ) : null}
          </div>
          <div className={styles.platformMeta}>
            {row.totalEntries.toLocaleString()} ROMs · {row.databases.length}{' '}
            {row.databases.length === 1 ? 'database' : 'databases'}
          </div>
        </td>

        <td className={`${styles.sourceCell} ${styles.groupDivider}`}>
          {row.hasNoIntro ? (
            <span className={styles.checkActive} title="No-Intro DAT active">
              ✓
            </span>
          ) : (
            <span className={styles.checkEmpty}>—</span>
          )}
        </td>
        <td className={styles.sourceCell}>
          {row.hasRedump ? (
            <span className={styles.checkActive} title="Redump DAT active">
              ✓
            </span>
          ) : (
            <span className={styles.checkEmpty}>—</span>
          )}
        </td>
        <td className={styles.sourceCell}>
          {row.hasSmdb ? (
            <span className={styles.checkActive} title="HTGDB active">
              ✓
            </span>
          ) : (
            <span className={styles.checkEmpty}>—</span>
          )}
        </td>
        <td className={styles.sourceCell}>
          {row.hasTosec ? (
            <span className={styles.checkActive} title="TOSEC DAT active">
              ✓
            </span>
          ) : (
            <span className={styles.checkEmpty}>—</span>
          )}
        </td>
        <td className={styles.sourceCell}>
          {row.supplementalSources.length > 0 ? (
            <div className={styles.supplementalList}>
              {row.supplementalSources.map((src) => (
                <span key={src} className={styles.supplementalTag}>
                  {src}
                </span>
              ))}
            </div>
          ) : (
            <span className={styles.checkEmpty}>—</span>
          )}
        </td>

        {renderHashCell(row.crc32Count, true)}
        {renderHashCell(row.md5Count)}
        {renderHashCell(row.sha1Count)}
        {renderHashCell(row.sha256Count)}
        {renderHashCell(row.chdSha1Count, false, true)}
      </tr>

      {isExpanded ? (
        <tr className={styles.drawerRow}>
          <td colSpan={11}>
            <div className={styles.drawerContent}>
              <div>
                <div className={styles.drawerSectionTitle}>
                  Databases Used for {row.platformName}
                </div>
                {row.databases.length > 0 ? (
                  <div className={styles.dbList}>
                    {row.databases.map((db) => (
                      <div key={db.id} className={styles.dbCard}>
                        <span className={styles.dbCardName}>{db.name}</span>
                        <span className={styles.dbCardMeta}>
                          {db.sourceType}
                          {db.version ? ` · v${db.version}` : ''} ·{' '}
                          {db.entryCount.toLocaleString()} entries
                        </span>
                      </div>
                    ))}
                  </div>
                ) : (
                  <div className={styles.matrixSubtitle}>
                    No cached DAT or HTGDB files for this platform yet. Click
                    Sync Online DAT &amp; HTGDB Catalogs or upload a DAT/HTGDB
                    file above.
                  </div>
                )}
              </div>

              {row.databases.length > 0 ? (
                <div>
                  <div className={styles.entriesToolbar}>
                    <div className={styles.drawerSectionTitle}>
                      ROM Verification Checksum Values
                    </div>
                    <input
                      type="search"
                      className={styles.entriesSearchInput}
                      value={entryQuery}
                      placeholder="Search ROM title or hex hash (CRC32, MD5, SHA-1, SHA-256, CHD)..."
                      onChange={onEntryQueryChange}
                    />
                  </div>

                  {isLoadingEntries ? <LoadingIndicator /> : null}
                  {!isLoadingEntries &&
                  inspectedEntries &&
                  inspectedEntries.length > 0 ? (
                    <div className={styles.entriesTableWrap}>
                      <table className={styles.entriesTable}>
                        <thead>
                          <tr>
                            <th>Game / Expected ROM</th>
                            <th>Source Database</th>
                            <th>Verification Checksums</th>
                          </tr>
                        </thead>
                        <tbody>
                          {inspectedEntries.map((entry) => (
                            <tr key={entry.id}>
                              <td>
                                <div className={styles.entryRomName}>
                                  {entry.romName || entry.gameName}
                                </div>
                                <div className={styles.entryMeta}>
                                  {entry.gameName}
                                  {entry.region ? ` · ${entry.region}` : ''}
                                </div>
                              </td>
                              <td>
                                <div className={styles.entryMeta}>
                                  {entry.sourceDatabase}
                                </div>
                              </td>
                              <td>
                                <div className={styles.hashValueList}>
                                  {entry.crc32 ? (
                                    <div className={styles.hashValueRow}>
                                      <span className={styles.hashAlgTag}>
                                        CRC32
                                      </span>
                                      <span>{entry.crc32}</span>
                                    </div>
                                  ) : null}
                                  {entry.md5 ? (
                                    <div className={styles.hashValueRow}>
                                      <span className={styles.hashAlgTag}>
                                        MD5
                                      </span>
                                      <span>{entry.md5}</span>
                                    </div>
                                  ) : null}
                                  {entry.sha1 ? (
                                    <div className={styles.hashValueRow}>
                                      <span className={styles.hashAlgTag}>
                                        SHA-1
                                      </span>
                                      <span>{entry.sha1}</span>
                                    </div>
                                  ) : null}
                                  {entry.sha256 ? (
                                    <div className={styles.hashValueRow}>
                                      <span className={styles.hashAlgTag}>
                                        SHA-256
                                      </span>
                                      <span>{entry.sha256}</span>
                                    </div>
                                  ) : null}
                                  {entry.chdSha1 ? (
                                    <div className={styles.hashValueRow}>
                                      <span className={styles.hashAlgTag}>
                                        CHD-SHA1
                                      </span>
                                      <span>{entry.chdSha1}</span>
                                    </div>
                                  ) : null}
                                </div>
                              </td>
                            </tr>
                          ))}
                        </tbody>
                      </table>
                    </div>
                  ) : (
                    <div className={styles.matrixSubtitle}>
                      No ROM checksum entries match your search filter.
                    </div>
                  )}
                </div>
              ) : null}
            </div>
          </td>
        </tr>
      ) : null}
    </>
  );
}

export default DatVerificationMatrixRow;
