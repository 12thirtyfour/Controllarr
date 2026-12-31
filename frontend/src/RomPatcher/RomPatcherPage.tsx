import React, { ChangeEvent, useCallback, useMemo, useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import Alert from 'Components/Alert';
import FieldSet from 'Components/FieldSet';
import Form from 'Components/Form/Form';
import FormInputHelpText from 'Components/Form/FormInputHelpText';
import FormLabel from 'Components/Form/FormLabel';
import FormRow from 'Components/Form/FormRow';
import SelectInputStyle from 'Components/Form/SelectInput.module.css';
import SpinnerButton from 'Components/Link/SpinnerButton';
import PageContent from 'Components/Page/PageContent';
import PageContentBody from 'Components/Page/PageContentBody';
import PageHeading from 'Components/Page/PageHeading';
import useApiMutation from 'Helpers/Hooks/useApiMutation';
import { kinds, sizes } from 'Helpers/Props';
import usePlatform from 'Platform/usePlatform';
import useRomFiles from 'RomFile/useRomFiles';
import translate from 'Utilities/String/translate';

export interface RomPatchRequest {
  platformId?: number;
  baseEpisodeFileId?: number;
  patchFileName?: string;
  patchBase64Content?: string;
  downloadIfUnverified?: boolean;
}

export interface RomPatchResult {
  success: boolean;
  message: string;
  format?: string;
  platformTitle?: string;
  baseRomName?: string;
  baseRomPath?: string;
  baseRomCrc32?: string;
  baseRomVerified?: boolean;
  outputRomPath?: string;
  outputCrc32?: string;
  outputSha1?: string;
  outputSha256?: string;
  verifiedInCatalog?: boolean;
  matchedCatalogName?: string;
  importedToLibrary?: boolean;
  alreadyInLibrary?: boolean;
  downloadReady?: boolean;
  downloadToken?: string;
  downloadFileName?: string;
}

export interface RomPatchInspectResult {
  success: boolean;
  message: string;
  format?: string;
  patchFileName?: string;
  hasEmbeddedSourceChecksum: boolean;
  expectedSourceCrc32?: string;
  expectedTargetCrc32?: string;
  expectedSourceSize?: number;
  expectedTargetSize?: number;
  maxPatchEndOffset?: number;
  requiresManualBaseRom: boolean;
  autoMatchedSeriesId?: number;
  autoMatchedPlatformTitle?: string;
  autoMatchedBaseEpisodeFileId?: number;
  autoMatchedBaseRomPath?: string;
  autoMatchedBaseRomName?: string;
}

const IPS_INCOMPATIBLE_EXTENSIONS = new Set([
  '.chd',
  '.rvz',
  '.cso',
  '.wbfs',
  '.pbp',
  '.iso',
  '.cue',
  '.gdi',
  '.cdi',
  '.wud',
  '.wux',
  '.wua',
  '.nsp',
  '.xci',
  '.nsz',
  '.pkg',
  '.xiso',
]);

function getExtension(filePath: string) {
  const idx = filePath.lastIndexOf('.');

  return idx >= 0 ? filePath.slice(idx).toLowerCase() : '';
}

function getFileNameFromPath(filePath: string) {
  const parts = filePath.replace(/\\/g, '/').split('/');

  return parts[parts.length - 1] || filePath;
}

function formatByteSize(bytes?: number) {
  if (!bytes || bytes <= 0) {
    return null;
  }

  if (bytes >= 1024 * 1024) {
    return `${(bytes / (1024 * 1024)).toFixed(2)} MiB`;
  }

  if (bytes >= 1024) {
    return `${(bytes / 1024).toFixed(1)} KiB`;
  }

  return `${bytes} B`;
}

function buildPatchedDownloadUrl(token: string) {
  const urlBase = window.Controllarr?.urlBase ?? '';
  const apiKey = window.Controllarr?.apiKey ?? '';
  const query = apiKey ? `?apikey=${encodeURIComponent(apiKey)}` : '';

  return `${urlBase}/api/v5/gamemetadata/patches/download/${encodeURIComponent(
    token
  )}${query}`;
}

function RomPatcherPage() {
  const [searchParams] = useSearchParams();
  const initialSeriesIdParam = Number(searchParams.get('platformId'));
  const initialRomFileIdParam = Number(searchParams.get('romFileId'));

  const [stagedPatchFileName, setStagedPatchFileName] = useState('');
  const [stagedPatchBase64, setStagedPatchBase64] = useState('');
  const [selectedSeriesId, setSelectedSeriesId] = useState<number | undefined>(
    Number.isFinite(initialSeriesIdParam) && initialSeriesIdParam > 0
      ? initialSeriesIdParam
      : undefined
  );
  const [selectedBaseFileId, setSelectedBaseFileId] = useState<
    number | undefined
  >(
    Number.isFinite(initialRomFileIdParam) && initialRomFileIdParam > 0
      ? initialRomFileIdParam
      : undefined
  );
  const [baseRomFilter, setBaseRomFilter] = useState('');
  const [isDraggingPatch, setIsDraggingPatch] = useState(false);
  const [inspectResult, setInspectResult] =
    useState<RomPatchInspectResult | null>(null);
  const [patchStatus, setPatchStatus] = useState<RomPatchResult | null>(null);

  const { data: platforms = [] } = usePlatform();
  const { data: platformFiles = [], isFetching: isPlatformFilesFetching } =
    useRomFiles(
      selectedSeriesId ? { platformId: selectedSeriesId } : { romFileIds: [] }
    );

  const sortedPlatforms = useMemo(() => {
    return [...platforms].sort((a, b) => {
      const aCount = a.statistics?.romFileCount ?? 0;
      const bCount = b.statistics?.romFileCount ?? 0;
      const aHasFiles = aCount > 0;
      const bHasFiles = bCount > 0;

      if (aHasFiles !== bHasFiles) {
        return aHasFiles ? -1 : 1;
      }

      return a.title.localeCompare(b.title);
    });
  }, [platforms]);

  const isIpsPatch = inspectResult?.format?.toUpperCase() === 'IPS';

  const retailBaseRomFiles = useMemo(() => {
    const query = baseRomFilter.trim().toLowerCase();
    return platformFiles
      .filter((f) => f.regionNumber >= 1 && f.regionNumber <= 4)
      .filter((f) => {
        if (!isIpsPatch) {
          return true;
        }

        const ext = getExtension(f.relativePath || '');

        return !IPS_INCOMPATIBLE_EXTENSIONS.has(ext);
      })
      .filter((f) =>
        query ? (f.relativePath || '').toLowerCase().includes(query) : true
      )
      .sort((a, b) =>
        (a.relativePath || '').localeCompare(b.relativePath || '')
      );
  }, [baseRomFilter, platformFiles, isIpsPatch]);

  const { mutate: inspectRomPatch, isPending: isInspectingPatch } =
    useApiMutation<RomPatchInspectResult, RomPatchRequest>({
      path: '/gamemetadata/patches/inspect',
      method: 'POST',
      mutationOptions: {
        onSuccess: (result) => {
          setInspectResult(result);

          if (result.autoMatchedSeriesId) {
            setSelectedSeriesId(result.autoMatchedSeriesId);
          }

          if (result.autoMatchedBaseEpisodeFileId) {
            setSelectedBaseFileId(result.autoMatchedBaseEpisodeFileId);
          }
        },
        onError: () => {
          setInspectResult({
            success: false,
            hasEmbeddedSourceChecksum: false,
            requiresManualBaseRom: true,
            message:
              'Unable to inspect patch file. Ensure it is a valid .ips, .bps, .xdelta, or .zip archive.',
          });
        },
      },
    });

  const { mutate: applyRomPatch, isPending: isApplyingPatch } = useApiMutation<
    RomPatchResult,
    RomPatchRequest
  >({
    path: '/gamemetadata/patches/apply',
    method: 'POST',
    mutationOptions: {
      onSuccess: (result) => {
        setPatchStatus(result);

        if (result.success && result.downloadReady && result.downloadToken) {
          const downloadUrl = buildPatchedDownloadUrl(result.downloadToken);
          const link = document.createElement('a');
          link.href = downloadUrl;
          link.download = result.downloadFileName || 'patched.rom';
          document.body.appendChild(link);
          link.click();
          document.body.removeChild(link);
        }
      },
      onError: () => {
        setPatchStatus({
          success: false,
          message:
            'Failed to apply patch. Ensure the patch file (.ips, .bps, .xdelta) and matching retail base ROM are valid.',
        });
      },
    },
  });

  const stagePatchFile = useCallback(
    (file?: File) => {
      if (!file) {
        return;
      }

      setPatchStatus(null);
      setInspectResult(null);
      setSelectedBaseFileId(undefined);

      const reader = new FileReader();

      reader.onload = () => {
        const resultStr =
          typeof reader.result === 'string' ? reader.result : '';
        const base64 = resultStr.split(',')[1] ?? '';

        setStagedPatchFileName(file.name);
        setStagedPatchBase64(base64);

        inspectRomPatch({
          patchFileName: file.name,
          patchBase64Content: base64,
          platformId: selectedSeriesId,
        });
      };

      reader.readAsDataURL(file);
    },
    [inspectRomPatch, selectedSeriesId]
  );

  const handleBaseRomFilterChange = useCallback(
    (e: React.ChangeEvent<HTMLInputElement>) => {
      setBaseRomFilter(e.target.value);
    },
    []
  );

  const handlePatchUploadChange = useCallback(
    (e: ChangeEvent<HTMLInputElement>) => {
      stagePatchFile(e.target.files?.[0]);
    },
    [stagePatchFile]
  );

  const handlePatchDragOver = useCallback(
    (e: React.DragEvent<HTMLLabelElement>) => {
      e.preventDefault();

      if (!isDraggingPatch) {
        setIsDraggingPatch(true);
      }
    },
    [isDraggingPatch]
  );

  const handlePatchDragLeave = useCallback(() => {
    setIsDraggingPatch(false);
  }, []);

  const handlePatchDrop = useCallback(
    (e: React.DragEvent<HTMLLabelElement>) => {
      e.preventDefault();
      setIsDraggingPatch(false);

      if (isApplyingPatch || isInspectingPatch) {
        return;
      }

      stagePatchFile(e.dataTransfer.files?.[0]);
    },
    [isApplyingPatch, isInspectingPatch, stagePatchFile]
  );

  const handlePlatformSelectChange = useCallback(
    (event: ChangeEvent<HTMLSelectElement>) => {
      const raw = event.target.value;
      const nextId = raw ? Number(raw) : undefined;

      setSelectedSeriesId(nextId && !Number.isNaN(nextId) ? nextId : undefined);
      setSelectedBaseFileId(undefined);
    },
    []
  );

  const handleBaseFileSelectChange = useCallback(
    (event: ChangeEvent<HTMLSelectElement>) => {
      const raw = event.target.value;
      const nextId = raw ? Number(raw) : undefined;

      setSelectedBaseFileId(
        nextId && !Number.isNaN(nextId) ? nextId : undefined
      );
    },
    []
  );

  const hasStagedPatch = Boolean(stagedPatchBase64);
  const hasExplicitBaseRom = Boolean(selectedBaseFileId);
  const canAutoMatch = Boolean(inspectResult?.hasEmbeddedSourceChecksum);
  const canApplyPatch =
    hasStagedPatch &&
    (hasExplicitBaseRom || canAutoMatch) &&
    !isApplyingPatch &&
    !isInspectingPatch;

  const handleApplyPatchPress = useCallback(() => {
    if (!canApplyPatch) {
      return;
    }

    setPatchStatus(null);
    applyRomPatch({
      platformId: selectedSeriesId,
      baseEpisodeFileId: selectedBaseFileId,
      patchFileName: stagedPatchFileName || undefined,
      patchBase64Content: stagedPatchBase64 || undefined,
      downloadIfUnverified: true,
    });
  }, [
    canApplyPatch,
    applyRomPatch,
    selectedSeriesId,
    selectedBaseFileId,
    stagedPatchFileName,
    stagedPatchBase64,
  ]);

  const maxOffsetFormatted = formatByteSize(inspectResult?.maxPatchEndOffset);

  let inspectAlertKind: 'success' | 'danger' | 'info' | 'warning' =
    kinds.SUCCESS;

  if (inspectResult && !inspectResult.success) {
    inspectAlertKind = kinds.DANGER;
  } else if (inspectResult?.requiresManualBaseRom) {
    inspectAlertKind = kinds.WARNING;
  }

  let patchAlertKind: 'success' | 'danger' | 'info' = kinds.SUCCESS;

  if (patchStatus && !patchStatus.success) {
    patchAlertKind = kinds.DANGER;
  } else if (patchStatus?.downloadReady) {
    patchAlertKind = kinds.INFO;
  }

  return (
    <PageContent title="ROM Patcher">
      <PageContentBody>
        <PageHeading scope={translate('Library')} title="ROM Patcher" />

        <div
          style={{
            maxWidth: '960px',
            margin: '0 auto',
            padding: '16px',
            paddingBottom: '48px',
          }}
        >
          <Alert kind={kinds.INFO}>
            Controllarr&apos;s ROM Patcher inspects .ips, .bps, and .xdelta /
            VCDIFF patches before applying them non-destructively onto a retail
            ROM in your library. After patching, Controllarr verifies the
            finished ROM&apos;s hash against your DAT catalogs: verified ROM
            hacks and translations are imported automatically through the
            standard library import pipeline, while unverified outputs are
            downloaded directly with the hack&apos;s title without modifying
            your library.
          </Alert>

          {patchStatus ? (
            <div style={{ marginTop: '16px', marginBottom: '16px' }}>
              <Alert kind={patchAlertKind}>
                <div>
                  <strong>{patchStatus.message}</strong>
                </div>
                {patchStatus.platformTitle ? (
                  <div style={{ marginTop: '8px' }}>
                    <strong>Platform:</strong> {patchStatus.platformTitle}
                  </div>
                ) : null}
                {patchStatus.baseRomPath || patchStatus.baseRomName ? (
                  <div style={{ marginTop: '4px' }}>
                    <strong>Base ROM Patched:</strong>{' '}
                    {patchStatus.baseRomPath || patchStatus.baseRomName}
                    {patchStatus.baseRomCrc32
                      ? ` (CRC32: ${patchStatus.baseRomCrc32})`
                      : ''}
                  </div>
                ) : null}
                {patchStatus.outputRomPath ? (
                  <div style={{ marginTop: '4px' }}>
                    <strong>Output File:</strong> {patchStatus.outputRomPath}
                  </div>
                ) : null}
                {patchStatus.outputCrc32 ? (
                  <div style={{ marginTop: '4px' }}>
                    <small>
                      CRC32: {patchStatus.outputCrc32} | SHA1:{' '}
                      {patchStatus.outputSha1}
                    </small>
                  </div>
                ) : null}
                {patchStatus.matchedCatalogName ? (
                  <div style={{ marginTop: '4px' }}>
                    <small>
                      Matched Catalog Entry: {patchStatus.matchedCatalogName}
                    </small>
                  </div>
                ) : null}
                {patchStatus.downloadReady && patchStatus.downloadToken ? (
                  <div style={{ marginTop: '8px' }}>
                    <a
                      href={buildPatchedDownloadUrl(patchStatus.downloadToken)}
                      download={patchStatus.downloadFileName || 'patched.rom'}
                    >
                      Download {patchStatus.downloadFileName || 'Patched ROM'}
                    </a>
                  </div>
                ) : null}
              </Alert>
            </div>
          ) : null}

          <div style={{ marginTop: '20px' }}>
            <Form>
              <FieldSet
                legend="1. Select Patch File"
                caption="Browse for a local patch file (.ips, .bps, .xdelta, .vcdiff, or .zip). Selecting a file stages and inspects it without modifying your library."
              >
                <FormRow size={sizes.MEDIUM}>
                  <FormLabel>
                    Patch File (.ips / .bps / .xdelta / .zip)
                  </FormLabel>
                  <FormInputHelpText text="Drag and drop a local .ips, .bps, .xdelta, .vcdiff, or .zip patch file, or click to browse" />
                  <label
                    style={{
                      display: 'block',
                      padding: '18px 16px',
                      border: `2px dashed ${
                        isDraggingPatch
                          ? 'var(--primaryColor)'
                          : 'var(--borderColor)'
                      }`,
                      borderRadius: '6px',
                      textAlign: 'center',
                      cursor:
                        isApplyingPatch || isInspectingPatch
                          ? 'not-allowed'
                          : 'pointer',
                      backgroundColor: isDraggingPatch
                        ? 'var(--tableRowHoverBackgroundColor)'
                        : 'transparent',
                    }}
                    onDragOver={handlePatchDragOver}
                    onDragLeave={handlePatchDragLeave}
                    onDrop={handlePatchDrop}
                  >
                    <input
                      type="file"
                      accept=".ips,.bps,.xdelta,.vcdiff,.zip"
                      disabled={isApplyingPatch || isInspectingPatch}
                      style={{ display: 'none' }}
                      onChange={handlePatchUploadChange}
                    />
                    <div>
                      {stagedPatchFileName ? (
                        <>
                          Staged patch: <strong>{stagedPatchFileName}</strong>{' '}
                          (click or drop to replace)
                        </>
                      ) : (
                        'Drop a patch file here, or click to browse (.ips, .bps, .xdelta, .vcdiff, .zip)'
                      )}
                    </div>
                  </label>
                </FormRow>

                {inspectResult ? (
                  <div style={{ marginTop: '12px' }}>
                    <Alert kind={inspectAlertKind}>
                      <div>
                        <strong>{inspectResult.message}</strong>
                      </div>
                      {inspectResult.format ? (
                        <div style={{ marginTop: '4px' }}>
                          <small>
                            Format: {inspectResult.format}
                            {inspectResult.expectedSourceCrc32
                              ? ` | Expected Source CRC32: ${inspectResult.expectedSourceCrc32}`
                              : ''}
                            {maxOffsetFormatted
                              ? ` | Max Patch Offset: ${maxOffsetFormatted}`
                              : ''}
                            {inspectResult.autoMatchedBaseRomName
                              ? ` | Matched ROM: ${inspectResult.autoMatchedBaseRomName}`
                              : ''}
                          </small>
                        </div>
                      ) : null}
                    </Alert>
                  </div>
                ) : null}
              </FieldSet>

              <FieldSet
                legend="2. Select Target Platform & Retail Base ROM"
                caption="IPS and xdelta patches do not store source ROM checksums. Choose the exact Target Platform and Retail Base ROM from your library (or let BPS auto-match by source CRC32)."
              >
                <FormRow size={sizes.MEDIUM}>
                  <FormLabel>Target Platform</FormLabel>
                  <FormInputHelpText text="Select the console platform whose library contains the retail base ROM" />
                  <select
                    aria-label="Target Platform"
                    className={SelectInputStyle.select}
                    value={selectedSeriesId ? String(selectedSeriesId) : ''}
                    disabled={isApplyingPatch}
                    onChange={handlePlatformSelectChange}
                  >
                    <option value="">-- Select Target Platform --</option>
                    {sortedPlatforms.map((platform) => {
                      const fileCount = platform.statistics?.romFileCount ?? 0;

                      return (
                        <option key={platform.id} value={String(platform.id)}>
                          {platform.title} ({fileCount}{' '}
                          {fileCount === 1 ? 'file' : 'files'})
                        </option>
                      );
                    })}
                  </select>
                </FormRow>

                {selectedSeriesId ? (
                  <FormRow size={sizes.MEDIUM}>
                    <FormLabel>Retail Base ROM</FormLabel>
                    <FormInputHelpText
                      text={
                        isPlatformFilesFetching
                          ? 'Loading retail ROM files for selected platform...'
                          : `${retailBaseRomFiles.length} matching retail ${
                              retailBaseRomFiles.length === 1 ? 'ROM' : 'ROMs'
                            }`
                      }
                    />
                    <input
                      type="search"
                      aria-label="Filter retail base ROMs"
                      placeholder="Filter retail base ROMs by name..."
                      value={baseRomFilter}
                      className={SelectInputStyle.select}
                      style={{ marginBottom: '6px' }}
                      onChange={handleBaseRomFilterChange}
                    />
                    <select
                      aria-label="Retail Base ROM"
                      className={SelectInputStyle.select}
                      value={
                        selectedBaseFileId ? String(selectedBaseFileId) : ''
                      }
                      disabled={isApplyingPatch || isPlatformFilesFetching}
                      onChange={handleBaseFileSelectChange}
                    >
                      <option value="">-- Select Retail Base ROM --</option>
                      {retailBaseRomFiles.map((romFile) => (
                        <option key={romFile.id} value={String(romFile.id)}>
                          {getFileNameFromPath(romFile.relativePath)}
                        </option>
                      ))}
                    </select>
                  </FormRow>
                ) : null}

                <div style={{ marginTop: '16px' }}>
                  <SpinnerButton
                    kind={kinds.PRIMARY}
                    size={sizes.MEDIUM}
                    isSpinning={isApplyingPatch}
                    isDisabled={!canApplyPatch}
                    onPress={handleApplyPatchPress}
                  >
                    {isApplyingPatch
                      ? 'Applying Patch & Verifying Hashes...'
                      : 'Apply Patch to Retail Base ROM'}
                  </SpinnerButton>
                </div>
              </FieldSet>
            </Form>
          </div>
        </div>
      </PageContentBody>
    </PageContent>
  );
}

export default RomPatcherPage;
