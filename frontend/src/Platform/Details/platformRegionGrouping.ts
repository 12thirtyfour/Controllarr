import Game from 'Game/Game';

export function isPreReleaseLabel(label: string, title?: string, overview?: string) {
  if (
    /\b(proto|prototype|beta|demo|sample|preview|trial)\b/i.test(label || '')
  ) {
    return true;
  }

  if (
    /[([]\s*(?:proto|prototype|beta|demo|sample|preview|trial)\b[^)\]]*[\])]/i.test(
      title || ''
    ) ||
    /\b(demo|beta|proto|prototype)\s*$/i.test(title || '')
  ) {
    return true;
  }

  return /\(\s*(?:proto|prototype|beta|demo|sample|preview|trial)\b[^)]*\)/i.test(
    overview || ''
  );
}

export function isEncryptedLabel(label: string) {
  return /\bencrypted\b/i.test(label);
}

export function isUpdateLabel(label?: string, title?: string): boolean {
  const str = `${label || ''} ${title || ''}`;
  return /\b(title\s+update|update|patch|dlc|upd|add-?on|addon|unlock\s+key|season\s+pass|additional\s+content|downloadable\s+content)\b|\bTU\s*#?\s*\d+\b/i.test(
    str
  );
}

export function isPatchUpdateLabel(label?: string, title?: string): boolean {
  const str = `${label || ''} ${title || ''}`;
  return /\b(title\s+update|update|patch|upd)\b|\bTU\s*#?\s*\d+\b/i.test(str);
}

export function getRevisionScore(label: string): number {
  const stripped = (label || '')
    .replace(/\b(?:disc|disk|side)\s*[A-Z0-9]+(?:\s*of\s*\d+)?\b/gi, '')
    .replace(/•/g, ' ')
    .replace(/\s+/g, ' ')
    .trim();
  const normalized = stripped.toLowerCase();

  if (
    !normalized ||
    normalized === 'retail (v1.0)' ||
    normalized === 'retail' ||
    normalized === 'v1.0' ||
    normalized === 'v1.00' ||
    normalized === 'v1.0.0' ||
    normalized === 'version 1.0' ||
    /^prg0$/i.test(normalized)
  ) {
    return 1_000_000;
  }

  const issueMatch = stripped.match(
    /^issue\s+#?(?<num>\d+)(?:\.(?<subnum>\d+))?/i
  );

  if (issueMatch?.groups?.num) {
    const num = parseInt(issueMatch.groups.num);
    const subnum = issueMatch.groups.subnum
      ? parseInt(issueMatch.groups.subnum)
      : 0;

    return 1_000_000 + num * 10_000 + subnum * 100;
  }

  const verMatch = stripped.match(
    /(?:^|[\s(,])(?:version\s+|v)(?<major>\d+)(?:\.(?<minor>\d+)(?:\.(?<patch>\d+))?)?/i
  );

  if (verMatch?.groups?.major) {
    const major = parseInt(verMatch.groups.major);
    const minorRaw = verMatch.groups.minor;
    const minorWeight = minorRaw
      ? Math.round(parseFloat(`0.${minorRaw}`) * 1_000_000)
      : 0;
    const patchWeight = verMatch.groups.patch
      ? parseInt(verMatch.groups.patch) * 100
      : 0;

    return major * 1_000_000 + minorWeight + patchWeight;
  }

  const tuMatch = stripped.match(
    /(?:title\s+update|update|patch|dlc|tu)\s*#?\s*v?(?<major>\d+)(?:\.(?<minor>\d+))?/i
  );

  if (tuMatch?.groups?.major) {
    const major = parseInt(tuMatch.groups.major);
    const minorWeight = tuMatch.groups.minor
      ? Math.round(parseFloat(`0.${tuMatch.groups.minor}`) * 10_000)
      : 0;

    return major * 1_000_000 + minorWeight;
  }

  const revNumMatch = stripped.match(
    /\brev\.?\s*(?<num>\d+)(?:\.(?<subnum>\d+))?/i
  );

  if (revNumMatch?.groups?.num) {
    const num = parseInt(revNumMatch.groups.num);
    const subnum = revNumMatch.groups.subnum
      ? parseInt(revNumMatch.groups.subnum)
      : 0;

    return 1_000_000 + num * 10_000 + subnum * 100;
  }

  const revLetterMatch = stripped.match(/\brev\.?\s*(?<letter>[a-z])\b/i);

  if (revLetterMatch?.groups?.letter) {
    const idx =
      revLetterMatch.groups.letter.toUpperCase().charCodeAt(0) -
      'A'.charCodeAt(0) +
      1;

    return 1_000_000 + idx * 10_000;
  }

  const prgMatch = stripped.match(/\bprg\s*(?<num>\d+)\b/i);

  if (prgMatch?.groups?.num) {
    return 1_000_000 + parseInt(prgMatch.groups.num) * 10_000;
  }

  const altMatch = stripped.match(/\balt(?:\s*(?<num>\d+))?\b/i);

  if (altMatch) {
    const altNum = altMatch.groups?.num ? parseInt(altMatch.groups.num) : 1;

    return 999_900 - altNum;
  }

  return 1_000_000;
}

export function compareVersions(a: string, b: string): number {
  const scoreA = getRevisionScore(a);
  const scoreB = getRevisionScore(b);

  if (scoreA !== scoreB) {
    return scoreA - scoreB;
  }

  return a.localeCompare(b, undefined, { numeric: true, sensitivity: 'base' });
}

export function normalizeBaseVersionLabel(label: string): string {
  const trimmed = (label || '').trim();

  if (
    !trimmed ||
    /^retail(?:\s*\(v1\.0+\))?$/i.test(trimmed) ||
    /^v?1\.0+(?:\.0+)?$/i.test(trimmed) ||
    /^version\s*1\.0+(?:\.0+)?$/i.test(trimmed)
  ) {
    return 'Retail (v1.0)';
  }

  return trimmed;
}

export function extractDiscTag(text?: string): string | null {
  const match = (text || '').match(
    /\((?<disc>(?:Disc\s*\d+(?:\s*of\s*\d+)?|Disk\s*[A-Z0-9]+(?:\s*of\s*\d+)?|Side\s*[A-Z0-9]+(?:\s*of\s*\d+)?))\)/i
  );

  return match?.groups?.disc?.trim() || null;
}

export function parseDiscNumber(versionLabel: string, title?: string): number {
  const match =
    (versionLabel || '').match(/\b(?:disc|disk|side)\s*(?<num>[A-Z0-9]+)\b/i) ||
    (title || '').match(/\b(?:disc|disk|side)\s*(?<num>[A-Z0-9]+)\b/i);

  if (!match?.groups?.num) {
    return 1;
  }

  const raw = match.groups.num.trim();
  const parsed = parseInt(raw);

  if (!Number.isNaN(parsed)) {
    return parsed;
  }

  if (raw.length === 1 && /[A-Za-z]/.test(raw)) {
    return raw.toUpperCase().charCodeAt(0) - 'A'.charCodeAt(0) + 1;
  }

  return 1;
}

export function hasDiscTag(versionLabel: string, title?: string): boolean {
  const discRegex = /\b(?:disc|disk|side)\s*[A-Z0-9]+\b/i;

  return discRegex.test(versionLabel || '') || discRegex.test(title || '');
}

export function parseCleanVersion(versionLabel: string): string {
  const clean = (versionLabel || '')
    .replace(/\b(?:disc|disk|side)\s*[A-Z0-9]+(?:\s*of\s*\d+)?\b/gi, '')
    .replace(/•/g, ' ')
    .replace(/\s+/g, ' ')
    .replace(/^[\s,-]+|[\s,-]+$/g, '')
    .trim();

  return normalizeBaseVersionLabel(clean);
}

export function extractOverviewParens(overview?: string): string[] {
  const tokens: string[] = [];
  const regex = /\(([^()]+)\)/g;
  let match = regex.exec(overview || '');

  while (match) {
    const val = match[1].trim();

    if (val) {
      tokens.push(val);
    }

    match = regex.exec(overview || '');
  }

  return tokens;
}

export function normalizeGroupKey(title: string): string {
  return (title || '')
    .normalize('NFD')
    .replace(/[\u0300-\u036f]/g, '')
    .replace(/[\s\-_:]+/g, ' ')
    .trim()
    .toLowerCase();
}

export function parseMagazineBaseAndIssue(item: Game) {
  let rawTitle = (item.title ?? '').trim();
  const extractedDisc = extractDiscTag(rawTitle);

  if (extractedDisc) {
    rawTitle = rawTitle
      .replace(
        /\s*\((?:Disc\s*\d+(?:\s*of\s*\d+)?|Disk\s*[A-Z0-9]+(?:\s*of\s*\d+)?|Side\s*[A-Z0-9]+(?:\s*of\s*\d+)?)\)/gi,
        ''
      )
      .trim();
  }

  let cleaned = rawTitle.replace(/\s*(?:\([^()]*\)|\[[^[\]]*\])\s*$/g, '').trim();
  while (/\s*(?:\([^()]*\)|\[[^[\]]*\])\s*$/.test(cleaned)) {
    cleaned = cleaned.replace(/\s*(?:\([^()]*\)|\[[^[\]]*\])\s*$/g, '').trim();
  }

  const withDisc = (issueLabel: string) =>
    extractedDisc && !hasDiscTag(issueLabel)
      ? `${issueLabel} • ${extractedDisc}`
      : issueLabel;

  const famitsuWave = cleaned.match(
    /^Famitsu\s+Wave(?:\s+DVD)?(?:\s*[-:,–—]\s*|\s+)(?<rest>.+)$/i
  );

  if (famitsuWave?.groups?.rest) {
    const rest = famitsuWave.groups.rest
      .trim()
      .replace(/^(?:Issue|Iss\.?|No\.?|Number|Nr\.?|#)\s*#?/i, '')
      .replace(/^[\s\-:,–—]+|[\s\-:,–—]+$/g, '');
    return {
      baseTitle: 'Famitsu Wave',
      versionLabel: withDisc(rest ? `Issue ${rest}` : 'Issue'),
    };
  }

  const volIssue = cleaned.match(
    /^(?<base>.+?)(?:\s*[-:,–—]\s*|\s+)(?:Vol(?:ume)?\.?\s*(?<vol>[A-Za-z0-9]+(?:\.\d+)?))(?:\s*[-:,–—]\s*|\s+)(?:Issue|Iss\.?|No\.?|Number|Nr\.?|#)\s*#?(?<issue>[A-Za-z0-9]+(?:\.[A-Za-z0-9]+)?)(?:\s*[-:,–—]\s*(?<date>(?:Jan(?:uary)?|Feb(?:ruary)?|Mar(?:ch)?|Apr(?:il)?|May|Jun(?:e)?|Jul(?:y)?|Aug(?:ust)?|Sep(?:tember)?|Sept|Oct(?:ober)?|Nov(?:ember)?|Dec(?:ember)?)\s+\d{4}))?/i
  );

  if (volIssue?.groups?.base && volIssue?.groups?.issue) {
    const baseTitle = volIssue.groups.base.replace(/[\s\-:,–—]+$/g, '').trim();
    const vol = volIssue.groups.vol.trim();
    const iss = volIssue.groups.issue.trim();
    const date = volIssue.groups.date?.trim();
    const label = date
      ? `Issue ${iss} (Vol. ${vol}, ${date})`
      : `Issue ${iss} (Vol. ${vol})`;
    return { baseTitle, versionLabel: withDisc(label) };
  }

  const explicitIssue = cleaned.match(
    /^(?<base>.+?)(?:\s*[-:,–—]\s*|\s+)(?:Issue|Iss\.?|No\.?|Number|Nr\.?|#)\s*#?(?<issue>[A-Za-z0-9]+(?:\.[A-Za-z0-9]+)?)(?:\s*[-:,–—]\s*(?<date>(?:Jan(?:uary)?|Feb(?:ruary)?|Mar(?:ch)?|Apr(?:il)?|May|Jun(?:e)?|Jul(?:y)?|Aug(?:ust)?|Sep(?:tember)?|Sept|Oct(?:ober)?|Nov(?:ember)?|Dec(?:ember)?)\s+\d{4}))?$/i
  );

  if (explicitIssue?.groups?.base && explicitIssue?.groups?.issue) {
    const baseTitle = explicitIssue.groups.base
      .replace(/[\s\-:,–—]+$/g, '')
      .trim();
    const iss = explicitIssue.groups.issue.trim();
    const date = explicitIssue.groups.date?.trim();
    const label = date ? `Issue ${iss} (${date})` : `Issue ${iss}`;
    return { baseTitle, versionLabel: withDisc(label) };
  }

  const discOrVol = cleaned.match(
    /^(?<base>.+?)(?:\s*[-:,–—]\s*|\s+)(?:Cover\s*Dis[ck]|Companion\s*Dis[ck]|Sampler\s*Dis[ck]|Demo\s*Dis[ck]|Demo|Vol(?:ume)?\.?|v(?=\d))\s*#?(?<issue>\d+(?:\.\d+)?)(?:\s*[-:,–—]\s*(?<extra>.+))?$|^(?<base2>.+?)\s+D(?<issue2>\d{1,3})$/i
  );

  if (discOrVol?.groups) {
    const rawBase = discOrVol.groups.base || discOrVol.groups.base2;
    const rawIssue = discOrVol.groups.issue || discOrVol.groups.issue2;
    const extra = discOrVol.groups.extra?.trim();
    if (rawBase && rawIssue) {
      const label = extra
        ? `Issue ${rawIssue.trim()} (${extra})`
        : `Issue ${rawIssue.trim()}`;
      return {
        baseTitle: rawBase.replace(/[\s\-:,–—]+$/g, '').trim(),
        versionLabel: withDisc(label),
      };
    }
  }

  const dateIssue = cleaned.match(
    /^(?<base>.+?)(?:\s*[-:,–—]\s*|\s+)(?<date>(?:(?:Jampack|Vol(?:ume)?\.?)\s+)?(?:Jan(?:uary)?|Feb(?:ruary)?|Mar(?:ch)?|Apr(?:il)?|May|Jun(?:e)?|Jul(?:y)?|Aug(?:ust)?|Sep(?:tember)?|Sept|Oct(?:ober)?|Nov(?:ember)?|Dec(?:ember)?|Spring|Summer|Fall|Autumn|Winter)(?:\s*[-/]?\s*(?:'?\d{2,4}))|\d{4}[-\s]?nen(?:\s*\d{1,2}[-\s]*gatsugou)?|\d{4}[-.\s]\d{1,2}(?:[-.]\d{1,2})?|\d{2}[-.]\d{4})$/i
  );

  if (dateIssue?.groups?.base && dateIssue?.groups?.date) {
    return {
      baseTitle: dateIssue.groups.base.replace(/[\s\-:,–—]+$/g, '').trim(),
      versionLabel: withDisc(`Issue ${dateIssue.groups.date.trim()}`),
    };
  }

  const existingIssue =
    item.finaleType && /^issue\b/i.test(item.finaleType.trim())
      ? item.finaleType.trim()
      : 'Issue';

  return {
    baseTitle: cleaned || rawTitle,
    versionLabel: withDisc(existingIssue),
  };
}

export function parseBaseGameAndVersion(item: Game) {
  let rawTitle = item.title ?? '';
  const extractedDisc = extractDiscTag(rawTitle);

  if (extractedDisc) {
    rawTitle = rawTitle
      .replace(
        /\s*\((?:Disc\s*\d+(?:\s*of\s*\d+)?|Disk\s*[A-Z0-9]+(?:\s*of\s*\d+)?|Side\s*[A-Z0-9]+(?:\s*of\s*\d+)?)\)/gi,
        ''
      )
      .trim();
  }

  const normalizedFinale = item.finaleType
    ? normalizeBaseVersionLabel(item.finaleType)
    : '';

  if (
    normalizedFinale &&
    normalizedFinale !== 'Retail (v1.0)' &&
    rawTitle.endsWith(`(${item.finaleType})`)
  ) {
    const versionLabel =
      extractedDisc && !hasDiscTag(normalizedFinale)
        ? `${extractedDisc} • ${normalizedFinale}`
        : normalizedFinale;

    return {
      baseTitle: rawTitle
        .slice(0, rawTitle.length - item.finaleType!.length - 2)
        .trim(),
      versionLabel,
    };
  }

  const trailingTagPattern =
    /^(.*?)\s*[([](Rev\.?\s*[A-Za-z0-9.]+|v\d+[.\dA-Za-z]*|Version\s*[\d.]+|Alt\s*\d*|PRG\d+|Encrypted[^)\]]*|Beta[^)\]]*|Proto[^)\]]*|Prototype[^)\]]*|Demo[^)\]]*|Sample[^)\]]*|Virtual Console[^)\]]*|Re-Release|Unlicensed|Unl|Pirate|Homebrew|Aftermarket|ROM Hack|\d{4}-\d{2}-\d{2}|\d{4}-\d{2}|(?:(?:Title\s+Update|Update|Patch|DLC(?:\s+(?:Pack|Content))?|Add-?on|Unlock\s+Key|Additional\s+Content|Downloadable\s+Content|Season\s+Pass)(?:\s*#?\s*v?[\d.]+)?|TU\s*#?\s*\d+(?:\.\d+)*|v?[\d.]+\s*(?:Title\s+Update|Update|Patch)|UPD))[)\]]$/i;

  const strippedTags: string[] = [];
  let workingTitle = rawTitle.trim();
  let match = workingTitle.match(trailingTagPattern);

  while (match && match[1].trim()) {
    strippedTags.unshift(match[2].trim());
    workingTitle = match[1].trim();
    match = workingTitle.match(trailingTagPattern);
  }

  if (strippedTags.length > 0) {
    const combinedRawVer =
      normalizedFinale ||
      strippedTags.map((tag) => normalizeBaseVersionLabel(tag)).join(' • ');
    const versionLabel =
      extractedDisc && !hasDiscTag(combinedRawVer)
        ? `${extractedDisc} • ${combinedRawVer}`
        : combinedRawVer;

    return {
      baseTitle: workingTitle,
      versionLabel,
    };
  }

  const fallbackVer = normalizedFinale || 'Retail (v1.0)';
  let versionLabel = fallbackVer;

  if (extractedDisc && !hasDiscTag(fallbackVer)) {
    versionLabel =
      fallbackVer === 'Retail (v1.0)'
        ? extractedDisc
        : `${extractedDisc} • ${fallbackVer}`;
  }

  return {
    baseTitle: rawTitle.trim(),
    versionLabel,
  };
}

export function getSeasonStatistics(games: Game[]) {
  let gameCount = 0;
  let romFileCount = 0;
  let totalGameCount = 0;
  let monitoredGameCount = 0;
  let hasMonitoredGames = false;
  const sizeOnDisk = 0;

  games.forEach((game) => {
    if (game.romFileId) {
      gameCount++;
      romFileCount++;
    } else if (game.monitored) {
      gameCount++;
    }

    if (game.monitored) {
      monitoredGameCount++;
      hasMonitoredGames = true;
    }

    totalGameCount++;
  });

  return {
    gameCount,
    romFileCount,
    totalGameCount,
    monitoredGameCount,
    hasMonitoredGames,
    sizeOnDisk,
  };
}

