import { render, screen } from '@testing-library/react';
import React from 'react';
import { describe, expect, it } from 'vitest';
import ProtocolLabel from './ProtocolLabel';

describe('ProtocolLabel', () => {
  it('renders Internet Archive when downloadUrl path contains mega but host is archive.org', () => {
    render(
      <ProtocolLabel
        protocol="http"
        showSourceName={true}
        downloadClient="Internet Archive"
        indexer="Internet Archive"
        downloadUrl="https://archive.org/download/megamansmb_nes/Megaman%20in%20SMB1.nes"
      />
    );

    expect(screen.getByText('Internet Archive')).toBeInTheDocument();
  });

  it('renders Mega.nz only for Mega.nz client or mega.nz host', () => {
    const { rerender } = render(
      <ProtocolLabel
        protocol="http"
        showSourceName={true}
        downloadClient="Mega"
        downloadUrl="https://mega.nz/file/example"
      />
    );

    expect(screen.getByText('Mega.nz')).toBeInTheDocument();

    rerender(
      <ProtocolLabel
        protocol="http"
        showSourceName={true}
        downloadUrl="https://mega.nz/file/example"
      />
    );

    expect(screen.getByText('Mega.nz')).toBeInTheDocument();
  });

  it('renders community patch sources accurately', () => {
    const { rerender } = render(
      <ProtocolLabel
        protocol="http"
        showSourceName={true}
        downloadClient="Romhack Plaza"
        downloadUrl="https://romhackplaza.org/files/test.bps"
      />
    );

    expect(screen.getByText('Romhack Plaza')).toBeInTheDocument();

    rerender(
      <ProtocolLabel
        protocol="http"
        showSourceName={true}
        downloadUrl="https://github.com/example/repo/releases/download/v1.0/patch.ips"
      />
    );

    expect(screen.getByText('GitHub')).toBeInTheDocument();
  });
});
