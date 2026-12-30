export enum QualitySource {
  Unknown = 'unknown',
  Prototype = 'prototype',
  Patch = 'patch',
  Unverified = 'unverified',
  Verified = 'verified',
  NoIntro = 'noIntro',
  Redump = 'redump',
}

export interface Revision {
  version: number;
}

interface Quality {
  id: number;
  name: string;
  source: QualitySource;
}

export interface QualityModel {
  quality: Quality;
  revision: Revision;
}

export default Quality;
