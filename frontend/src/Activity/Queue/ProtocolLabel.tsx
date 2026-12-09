import React from 'react';
import Label, { LabelProps } from 'Components/Label';
import DownloadProtocol from 'DownloadClient/DownloadProtocol';
import styles from './ProtocolLabel.module.css';

interface ProtocolLabelProps
  extends Omit<LabelProps, 'children' | 'className'> {
  protocol: DownloadProtocol;
  showSourceName?: boolean;
  downloadClient?: string;
  indexer?: string;
  downloadUrl?: string;
}

function ProtocolLabel({
  protocol,
  showSourceName = false,
  downloadClient,
  indexer,
  downloadUrl,
  ...otherProps
}: ProtocolLabelProps) {
  let protocolName: string = protocol;

  if (showSourceName) {
    if (protocol === 'http') {
      const clientOrIndexer = `${downloadClient ?? ''} ${indexer ?? ''}`.trim();
      const url = downloadUrl ?? '';

      if (/internet\s*archive/i.test(clientOrIndexer)) {
        protocolName = 'Internet Archive';
      } else if (/romhack\s*plaza/i.test(clientOrIndexer)) {
        protocolName = 'Romhack Plaza';
      } else if (/github/i.test(clientOrIndexer)) {
        protocolName = 'GitHub';
      } else if (/rom\s*patcher|patch/i.test(clientOrIndexer)) {
        protocolName = 'ROM Patcher';
      } else if (/\bmega(?:\.?nz)?\b/i.test(clientOrIndexer)) {
        protocolName = 'Mega.nz';
      } else if (/^https?:\/\/(?:[^/]+\.)?mega\.(?:co\.)?nz(?:\/|$)/i.test(url)) {
        protocolName = 'Mega.nz';
      } else if (
        /^https?:\/\/(?:[^/]+\.)?romhackplaza\.org(?:\/|$)/i.test(url)
      ) {
        protocolName = 'Romhack Plaza';
      } else if (/^https?:\/\/(?:[^/]+\.)?github\.com(?:\/|$)/i.test(url)) {
        protocolName = 'GitHub';
      } else {
        protocolName = 'Internet Archive';
      }
    } else if (protocol === 'usenet') {
      protocolName = 'Usenet';
    } else if (protocol === 'torrent') {
      protocolName = 'Torrent';
    } else {
      protocolName = 'Unknown';
    }
  } else if (protocol === 'usenet') {
    protocolName = 'nzb';
  } else if (protocol === 'http') {
    protocolName = 'https';
  }

  const styleKey = protocol === 'http' ? 'torrent' : protocol;

  return (
    <Label className={styles[styleKey]} {...otherProps}>
      {protocolName}
    </Label>
  );
}

export default ProtocolLabel;
