import React, { useCallback, useMemo, useState } from 'react';
import Alert from 'Components/Alert';
import FieldSet from 'Components/FieldSet';
import FormInput from 'Components/Form/FormInput';
import FormInputHelpText from 'Components/Form/FormInputHelpText';
import FormLabel from 'Components/Form/FormLabel';
import FormRow from 'Components/Form/FormRow';
import Label from 'Components/Label';
import Button from 'Components/Link/Button';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import useApiMutation from 'Helpers/Hooks/useApiMutation';
import useApiQuery from 'Helpers/Hooks/useApiQuery';
import { inputTypes, kinds, sizes } from 'Helpers/Props';
import { InputChanged } from 'typings/inputs';
import DatVerificationMatrixRow from './DatVerificationMatrixRow';
import {
  DatCatalogSyncResult,
  DatImportRequest,
  DatImportResult,
  DatVerificationEntrySample,
  DatVerificationMatrix,
} from './MetadataSettingsTypes';
import styles from './MetadataSettings.module.css';

function DatVerificationMatrixSection() {
  const [datServerPath, setDatServerPath] = useState('');
  const [datImportStatus, setDatImportStatus] = useState<string | null>(null);
  const [matrixFilter, setMatrixFilter] = useState('');
  const [libraryOnlyFilter, setLibraryOnlyFilter] = useState(false);
  const [expandedPlatformKey, setExpandedPlatformKey] = useState<string | null>(
    null
  );
  const [entryQuery, setEntryQuery] = useState('');

  const {
    data: verificationMatrix,
    isFetching: isLoadingMatrix,
    refetch: refetchMatrix,
  } = useApiQuery<DatVerificationMatrix>({
    path: '/gamemetadata/dats/matrix',
  });

  const { data: inspectedEntries, isFetching: isLoadingEntries } = useApiQuery<
    DatVerificationEntrySample[]
  >({
    path: '/gamemetadata/dats/entries',
    queryParams: {
      platformKey: expandedPlatformKey ?? '',
      query: entryQuery.trim(),
      limit: 25,
    },
    queryOptions: {
      enabled: Boolean(expandedPlatformKey),
    },
  });

  const { mutate: importDatCatalog, isPending: isImportingDat } =
    useApiMutation<DatImportResult, DatImportRequest>({
      path: '/gamemetadata/dats/import',
      method: 'POST',
      mutationOptions: {
        onSuccess: (result) => {
          setDatImportStatus(
            `Imported ${result.datFile?.name ?? 'catalog'} (${
              result.entryCount
            } verified ROM entries cached and cross-referenced).`
          );
          setDatServerPath('');
          refetchMatrix();
        },
        onError: () => {
          setDatImportStatus(
            'Unable to parse or import the specified DAT/HTGDB file. Verify the path and format (.dat XML/ClrMamePro or .txt).'
          );
        },
      },
    });

  const { mutate: syncOnlineDatCatalogs, isPending: isSyncingOnlineDats } =
    useApiMutation<DatCatalogSyncResult, Record<string, never>>({
      path: '/gamemetadata/dats/sync',
      method: 'POST',
      mutationOptions: {
        onSuccess: (result) => {
          setDatImportStatus(
            `Synced online No-Intro / Redump / TOSEC / HTGDB catalogs across ${result.platformsSynced} library platform(s) (${result.totalEntriesSynced} verified ROM entries refreshed).`
          );
          refetchMatrix();
        },
        onError: () => {
          setDatImportStatus(
            'Online DAT catalog sync encountered an error. Check network connectivity.'
          );
        },
      },
    });

  const handleDatPathChange = useCallback(({ value }: InputChanged<string>) => {
    setDatServerPath(value ?? '');
  }, []);

  const handleImportServerPathPress = useCallback(() => {
    if (!datServerPath.trim()) {
      return;
    }

    importDatCatalog({
      filePath: datServerPath.trim(),
    });
  }, [datServerPath, importDatCatalog]);

  const handleLocalFileChange = useCallback(
    (event: React.ChangeEvent<HTMLInputElement>) => {
      const file = event.target.files?.[0];

      if (!file) {
        return;
      }

      const reader = new FileReader();

      reader.onload = () => {
        const text = typeof reader.result === 'string' ? reader.result : '';

        if (text) {
          importDatCatalog({
            fileName: file.name,
            content: text,
          });
        }
      };

      reader.readAsText(file);
      event.target.value = '';
    },
    [importDatCatalog]
  );

  const handleSyncOnlineDatsPress = useCallback(() => {
    syncOnlineDatCatalogs({});
  }, [syncOnlineDatCatalogs]);

  const handleMatrixFilterChange = useCallback(
    (event: React.ChangeEvent<HTMLInputElement>) => {
      setMatrixFilter(event.target.value);
    },
    []
  );

  const handleLibraryOnlyToggle = useCallback(
    (event: React.ChangeEvent<HTMLInputElement>) => {
      setLibraryOnlyFilter(event.target.checked);
    },
    []
  );

  const handleEntryQueryChange = useCallback(
    (event: React.ChangeEvent<HTMLInputElement>) => {
      setEntryQuery(event.target.value);
    },
    []
  );

  const handleTogglePlatformRow = useCallback((platformKey: string) => {
    setExpandedPlatformKey((prev) =>
      prev === platformKey ? null : platformKey
    );
    setEntryQuery('');
  }, []);

  const filteredMatrixRows = useMemo(() => {
    const rows = verificationMatrix?.rows ?? [];
    const normalizedFilter = matrixFilter.trim().toLowerCase();

    return rows.filter((row) => {
      if (libraryOnlyFilter && !row.inLibrary) {
        return false;
      }

      if (!normalizedFilter) {
        return true;
      }

      if (
        row.platformName.toLowerCase().includes(normalizedFilter) ||
        row.platformSlug.toLowerCase().includes(normalizedFilter)
      ) {
        return true;
      }

      return (
        row.supplementalSources.some((s) =>
          s.toLowerCase().includes(normalizedFilter)
        ) ||
        row.databases.some((d) =>
          d.name.toLowerCase().includes(normalizedFilter)
        )
      );
    });
  }, [verificationMatrix, matrixFilter, libraryOnlyFilter]);

  const hasLibraryPlatforms = useMemo(
    () => (verificationMatrix?.rows ?? []).some((r) => r.inLibrary),
    [verificationMatrix]
  );

  const activeChecksumSummary = useMemo(() => {
    if (!verificationMatrix) {
      return '';
    }

    const active: string[] = [];
    if (verificationMatrix.totalCrc32 > 0) active.push('CRC32');
    if (verificationMatrix.totalMd5 > 0) active.push('MD5');
    if (verificationMatrix.totalSha1 > 0) active.push('SHA-1');
    if (verificationMatrix.totalSha256 > 0) active.push('SHA-256');
    if (verificationMatrix.totalChdSha1 > 0) active.push('CHD-SHA1');
    return active.join(' · ') || 'None cached yet';
  }, [verificationMatrix]);

  return (
    <FieldSet
      legend="Cross-Referenced ROM & Verification Databases (Always Active)"
      caption="No-Intro, Redump, TOSEC, and HTGDB databases are maintained separately for easy updates and automatically cross-referenced to populate platform libraries without duplicates and verify ROM hashes (CRC32, MD5, SHA-1, SHA-256) on download and manual import."
    >
      {datImportStatus ? (
        <Alert kind={kinds.INFO}>{datImportStatus}</Alert>
      ) : null}

      <FormRow size={sizes.MEDIUM}>
        <FormLabel>Active Verification Databases</FormLabel>
        <FormInputHelpText text="Separate databases cross-referenced by cryptographic hash and canonical release key so updates never create duplicates" />
        <div>
          <Label kind={kinds.SUCCESS} size={sizes.SMALL}>
            No-Intro
          </Label>{' '}
          <Label kind={kinds.SUCCESS} size={sizes.SMALL}>
            Redump
          </Label>{' '}
          <Label kind={kinds.SUCCESS} size={sizes.SMALL}>
            TOSEC
          </Label>{' '}
          <Label kind={kinds.SUCCESS} size={sizes.SMALL}>
            HTGDB
          </Label>
        </div>
      </FormRow>

      <FormRow size={sizes.MEDIUM}>
        <FormLabel>Upload Local DAT or HTGDB Update</FormLabel>
        <FormInputHelpText text="Select a .dat, .xml, or .txt HTGDB/DAT file to add or update that specific catalog in the cross-referenced database" />
        <label
          style={{
            display: 'block',
            padding: '14px 16px',
            border: '2px dashed var(--borderColor)',
            borderRadius: '6px',
            textAlign: 'center',
            cursor: isImportingDat ? 'not-allowed' : 'pointer',
          }}
        >
          <input
            type="file"
            accept=".dat,.xml,.txt,.smdb"
            disabled={isImportingDat}
            style={{ display: 'none' }}
            onChange={handleLocalFileChange}
          />
          <span>
            {isImportingDat
              ? 'Importing DAT catalog...'
              : 'Click to browse for a local .dat, .xml, or .txt HTGDB file'}
          </span>
        </label>
      </FormRow>

      <FormRow size={sizes.MEDIUM}>
        <FormLabel>Or Import DAT / HTGDB from Server Path</FormLabel>
        <FormInputHelpText text="Full server path to a local No-Intro, Redump, TOSEC (.dat / .xml) or HTGDB (.txt) file" />
        <FormInput
          type={inputTypes.PATH}
          includeFiles={true}
          name="datServerPath"
          value={datServerPath}
          placeholder="/path/to/Nintendo - Super Nintendo Entertainment System.dat"
          onChange={handleDatPathChange}
        />
        <div style={{ marginTop: '8px', display: 'flex', gap: '8px' }}>
          <Button
            kind={kinds.PRIMARY}
            size={sizes.SMALL}
            isDisabled={isImportingDat || !datServerPath.trim()}
            onPress={handleImportServerPathPress}
          >
            {isImportingDat ? 'Importing...' : 'Import Server File'}
          </Button>
          <Button
            kind={kinds.DEFAULT}
            size={sizes.SMALL}
            isDisabled={isSyncingOnlineDats}
            onPress={handleSyncOnlineDatsPress}
          >
            {isSyncingOnlineDats
              ? 'Syncing Online Catalogs...'
              : 'Sync Online DAT & HTGDB Catalogs Now (Daily Scheduled)'}
          </Button>
        </div>
      </FormRow>

      <div className={styles.matrixWrapper}>
        <div className={styles.matrixHeader}>
          <div className={styles.matrixTitleGroup}>
            <div className={styles.matrixTitle}>
              Cached Verification Databases Matrix
            </div>
            <div className={styles.matrixSubtitle}>
              Per-platform coverage across DAT / HTGDB sources and exact
              cryptographic checksum algorithms used during ROM verification.
              Click any platform row to inspect cached files and ROM checksum
              values.
            </div>
          </div>
        </div>

        {verificationMatrix ? (
          <>
            <div className={styles.kpiStrip}>
              <div className={styles.kpiCard}>
                <span className={styles.kpiLabel}>Cached Platforms</span>
                <span className={styles.kpiValue}>
                  {verificationMatrix.cachedPlatformCount}
                </span>
                <span className={styles.kpiMeta}>
                  {verificationMatrix.rows.filter((r) => r.inLibrary).length} in
                  library
                </span>
              </div>

              <div className={styles.kpiCard}>
                <span className={styles.kpiLabel}>
                  Cached DAT / HTGDB Files
                </span>
                <span className={styles.kpiValue}>
                  {verificationMatrix.totalDatabases}
                </span>
                <span className={styles.kpiMeta}>
                  No-Intro · Redump · HTGDB · TOSEC
                </span>
              </div>

              <div className={styles.kpiCard}>
                <span className={styles.kpiLabel}>Verified ROM Signatures</span>
                <span className={styles.kpiValue}>
                  {verificationMatrix.totalVerifiedEntries.toLocaleString()}
                </span>
                <span className={styles.kpiMeta}>
                  Deduplicated per platform
                </span>
              </div>

              <div className={styles.kpiCard}>
                <span className={styles.kpiLabel}>Active Checksums</span>
                <span className={styles.kpiValue}>
                  {
                    [
                      verificationMatrix.totalCrc32,
                      verificationMatrix.totalMd5,
                      verificationMatrix.totalSha1,
                      verificationMatrix.totalSha256,
                      verificationMatrix.totalChdSha1,
                    ].filter((c) => c > 0).length
                  }
                  /5
                </span>
                <span className={styles.kpiMeta}>{activeChecksumSummary}</span>
              </div>
            </div>

            <div className={styles.toolbar}>
              <input
                type="search"
                className={styles.searchInput}
                value={matrixFilter}
                placeholder="Filter by platform, database name, or source..."
                onChange={handleMatrixFilterChange}
              />

              <div className={styles.filterControls}>
                {hasLibraryPlatforms ? (
                  <label className={styles.toggleLabel}>
                    <input
                      type="checkbox"
                      checked={libraryOnlyFilter}
                      onChange={handleLibraryOnlyToggle}
                    />
                    Library Platforms Only
                  </label>
                ) : null}

                <span className={styles.countSummary}>
                  Showing {filteredMatrixRows.length} of{' '}
                  {verificationMatrix.rows.length} platform(s)
                </span>
              </div>
            </div>

            {filteredMatrixRows.length > 0 ? (
              <div className={styles.tableContainer}>
                <table className={styles.matrixTable}>
                  <thead>
                    <tr className={styles.groupHeaderRow}>
                      <th colSpan={1}>Platform</th>
                      <th colSpan={5} className={styles.groupDivider}>
                        Databases Used
                      </th>
                      <th colSpan={5} className={styles.groupDivider}>
                        Verification Checksums (Verified Hash Count &amp;
                        Coverage)
                      </th>
                    </tr>
                    <tr className={styles.columnHeaderRow}>
                      <th>Platform / ROM Entries</th>
                      <th className={styles.groupDivider}>No-Intro</th>
                      <th>Redump</th>
                      <th>HTGDB</th>
                      <th>TOSEC</th>
                      <th>Other</th>
                      <th className={styles.groupDivider}>CRC32</th>
                      <th>MD5</th>
                      <th>SHA-1</th>
                      <th>SHA-256</th>
                      <th>CHD-SHA1</th>
                    </tr>
                  </thead>
                  <tbody>
                    {filteredMatrixRows.map((row) => (
                      <DatVerificationMatrixRow
                        key={row.platformKey}
                        row={row}
                        isExpanded={expandedPlatformKey === row.platformKey}
                        entryQuery={entryQuery}
                        inspectedEntries={inspectedEntries}
                        isLoadingEntries={isLoadingEntries}
                        onToggleRow={handleTogglePlatformRow}
                        onEntryQueryChange={handleEntryQueryChange}
                      />
                    ))}
                  </tbody>
                </table>
              </div>
            ) : (
              <Alert kind={kinds.INFO}>
                No verification databases match your current filter. Sync online
                catalogs or import a DAT/HTGDB file above.
              </Alert>
            )}
          </>
        ) : null}
        {!verificationMatrix && isLoadingMatrix ? <LoadingIndicator /> : null}
      </div>
    </FieldSet>
  );
}

export default DatVerificationMatrixSection;
