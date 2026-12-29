import React from 'react';
import Label from 'Components/Label';
import VirtualTableRowCell from 'Components/Table/Cells/VirtualTableRowCell';
import styles from './SelectPlatformRow.module.css';

interface SelectPlatformRowProps {
  title: string;
  catalogId: number;
  year: number;
}

function SelectPlatformRow({
  title,
  year,
  catalogId,
}: SelectPlatformRowProps) {
  return (
    <>
      <VirtualTableRowCell className={styles.title}>
        {title}
      </VirtualTableRowCell>

      <VirtualTableRowCell className={styles.year}>{year}</VirtualTableRowCell>

      <VirtualTableRowCell className={styles.catalogId}>
        <Label>{catalogId}</Label>
      </VirtualTableRowCell>
    </>
  );
}

export default SelectPlatformRow;
