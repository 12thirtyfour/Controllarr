import React from 'react';
import Alert from 'Components/Alert';
import DescriptionList from 'Components/DescriptionList/DescriptionList';
import DescriptionListItem from 'Components/DescriptionList/DescriptionListItem';
import FieldSet from 'Components/FieldSet';
import Label from 'Components/Label';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import TableRowCell from 'Components/Table/Cells/TableRowCell';
import Column from 'Components/Table/Column';
import Table from 'Components/Table/Table';
import TableBody from 'Components/Table/TableBody';
import TableRow from 'Components/Table/TableRow';
import useApiQuery from 'Helpers/Hooks/useApiQuery';
import { kinds, sizes } from 'Helpers/Props';
import formatBytes from 'Utilities/Number/formatBytes';
import styles from './ToolchainStatus.module.css';

interface ToolchainTool {
  name: string;
  executable: string;
  available: boolean;
  version?: string | null;
}

interface DatCatalogSummary {
  datFileCount: number;
  totalEntryCount: number;
  crc32Count: number;
  md5Count: number;
  sha1Count: number;
  chdSha1Count: number;
  lastUpdatedUtc?: string | null;
}

interface StoragePathSpace {
  path: string;
  freeSpace?: number | null;
  totalSpace?: number | null;
}

interface ToolchainStatusResponse {
  tools: ToolchainTool[];
  datCatalog: DatCatalogSummary;
  appDataSpace: StoragePathSpace;
  tempSpace: StoragePathSpace;
}

const toolColumns: Column[] = [
  {
    name: 'name',
    label: 'Tool',
    isVisible: true,
  },
  {
    name: 'status',
    label: 'Status',
    isVisible: true,
  },
  {
    name: 'executable',
    label: 'Executable',
    isVisible: true,
  },
  {
    name: 'version',
    label: 'Version / Details',
    isVisible: true,
  },
];

function formatSpaceSummary(space?: StoragePathSpace): string {
  if (!space || !space.path) {
    return 'Unavailable';
  }

  if (
    typeof space.freeSpace === 'number' &&
    typeof space.totalSpace === 'number' &&
    space.totalSpace > 0
  ) {
    return `${formatBytes(space.freeSpace)} free of ${formatBytes(
      space.totalSpace
    )} (${space.path})`;
  }

  return space.path;
}

function ToolchainStatus() {
  const { isFetching, error, data } = useApiQuery<ToolchainStatusResponse>({
    path: '/system/toolchain',
  });

  return (
    <FieldSet legend="ROM Toolchain & DAT Status">
      {isFetching ? <LoadingIndicator /> : null}

      {!isFetching && error ? (
        <Alert kind={kinds.WARNING}>
          Unable to load ROM toolchain and DAT catalog status.
        </Alert>
      ) : null}

      {!isFetching && !error && data ? (
        <div>
          <DescriptionList className={styles.descriptionList}>
            <DescriptionListItem
              title="DAT Catalog Files"
              data={data.datCatalog.datFileCount.toLocaleString()}
            />

            <DescriptionListItem
              title="Indexed DAT Entries"
              data={data.datCatalog.totalEntryCount.toLocaleString()}
            />

            <DescriptionListItem
              title="Hash Coverage"
              data={`CRC32: ${data.datCatalog.crc32Count.toLocaleString()} · SHA-1: ${data.datCatalog.sha1Count.toLocaleString()} · MD5: ${data.datCatalog.md5Count.toLocaleString()} · CHD SHA-1: ${data.datCatalog.chdSha1Count.toLocaleString()}`}
            />

            <DescriptionListItem
              title="AppData Free Space"
              data={formatSpaceSummary(data.appDataSpace)}
            />

            <DescriptionListItem
              title="Temp Directory Free Space"
              data={formatSpaceSummary(data.tempSpace)}
            />
          </DescriptionList>

          <div className={styles.sectionTitle}>External CLI Tools</div>

          <Table columns={toolColumns}>
            <TableBody>
              {data.tools.map((tool) => (
                <TableRow key={tool.name}>
                  <TableRowCell>{tool.name}</TableRowCell>

                  <TableRowCell>
                    <Label
                      kind={tool.available ? kinds.SUCCESS : kinds.WARNING}
                      size={sizes.MEDIUM}
                    >
                      {tool.available ? 'Available' : 'Not Found'}
                    </Label>
                  </TableRowCell>

                  <TableRowCell className={styles.versionCell}>
                    {tool.executable}
                  </TableRowCell>

                  <TableRowCell className={styles.versionCell}>
                    {tool.available
                      ? tool.version || 'Detected'
                      : 'Not installed or not on PATH'}
                  </TableRowCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </div>
      ) : null}
    </FieldSet>
  );
}

export default ToolchainStatus;
