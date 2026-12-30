import Game from 'Game/Game';
import {
  compareGroupedRegionEntries,
  compareVersions,
  extractOverviewParens,
  hasDiscTag,
  isEncryptedLabel,
  isPatchUpdateLabel,
  isPreReleaseLabel,
  isUpdateLabel,
  normalizeGroupKey,
  parseBaseGameAndVersion,
  parseCleanVersion,
  parseDiscNumber,
  parseMagazineBaseAndIssue,
} from './platformRegionGrouping';

export interface RegionDisplayRow {
  game: Game;
  versionLabel: string;
  isAlternateGroup: boolean;
  alternateVersionCount: number;
  alternateType: 'versions' | 'discs' | 'both' | 'updates';
  isGroupExpanded: boolean;
  groupKey: string;
}

interface BuildRegionDisplayRowsOptions {
  games: Game[];
  regionNumber: number;
  isCompletionist: boolean;
  preferOriginalRelease: boolean;
  expandedGameGroups: Record<string, boolean>;
}

const ARTICLE_REGEX = /^(?:the|a|an)\s+/i;

export function buildRegionDisplayRows({
  games,
  regionNumber,
  isCompletionist,
  preferOriginalRelease,
  expandedGameGroups,
}: BuildRegionDisplayRowsOptions): RegionDisplayRow[] {
  const groupsMap = new Map<
    string,
    { item: Game; versionLabel: string; baseTitle: string }[]
  >();

  games.forEach((game) => {
    const { baseTitle, versionLabel } =
      regionNumber === 8
        ? parseMagazineBaseAndIssue(game)
        : parseBaseGameAndVersion(game);
    const key = normalizeGroupKey(baseTitle);
    const existing = groupsMap.get(key);

    if (existing) {
      existing.push({ item: game, versionLabel, baseTitle });
    } else {
      groupsMap.set(key, [{ item: game, versionLabel, baseTitle }]);
    }
  });

  const rows: RegionDisplayRow[] = [];

  const sortedGroups = Array.from(groupsMap.entries()).sort(
    ([keyA, entriesA], [keyB, entriesB]) => {
      const titleA = entriesA[0]?.baseTitle || keyA;
      const titleB = entriesB[0]?.baseTitle || keyB;
      const normA = normalizeGroupKey(titleA.replace(ARTICLE_REGEX, ''));
      const normB = normalizeGroupKey(titleB.replace(ARTICLE_REGEX, ''));
      return normA.localeCompare(normB);
    }
  );

  let groupIndex = 0;
  sortedGroups.forEach(([groupKey, rawEntries]) => {
    const isAlternateGroup = groupIndex % 2 === 1;
    groupIndex++;

    const uniqueEntries: typeof rawEntries = [];
    const seenEntryKeys = new Set<string>();
    rawEntries.forEach((entry) => {
      const cleanVer = parseCleanVersion(entry.versionLabel);
      const disc = parseDiscNumber(entry.versionLabel, entry.item.title);
      const isUpdateOrDlc = isUpdateLabel(entry.versionLabel, entry.item.title);
      const entryKey = isUpdateOrDlc
        ? `upd:${entry.versionLabel.toLowerCase()}:${disc}`
        : `${cleanVer}:${disc}:${isEncryptedLabel(entry.versionLabel)}`;

      if (seenEntryKeys.add(entryKey)) {
        uniqueEntries.push(entry);
      } else if (entry.item.monitored || entry.item.romFileId) {
        const existingIdx = uniqueEntries.findIndex((e) => {
          const eVer = parseCleanVersion(e.versionLabel);
          const eDisc = parseDiscNumber(e.versionLabel, e.item.title);
          const eIsUpdateOrDlc = isUpdateLabel(e.versionLabel, e.item.title);
          const eKey = eIsUpdateOrDlc
            ? `upd:${e.versionLabel.toLowerCase()}:${eDisc}`
            : `${eVer}:${eDisc}:${isEncryptedLabel(e.versionLabel)}`;
          return eKey === entryKey;
        });

        if (existingIdx >= 0) {
          uniqueEntries[existingIdx] = entry;
        }
      }
    });

    // Most recent retail releases/issues first, then encrypted retail, updates/DLC, demos, betas, and protos at the bottom
    const isMagazineRegion = regionNumber === 8;
    const entries = [...uniqueEntries].sort((a, b) =>
      compareGroupedRegionEntries(a, b, isMagazineRegion)
    );

    const retailEntries =
      regionNumber === 8
        ? entries
        : entries.filter(
            (e) =>
              !isPreReleaseLabel(e.versionLabel, e.item.title, e.item.overview)
          );

    // Demos, Protos, Betas, and Samples are never considered for 1G1R at all
    if (!isCompletionist && regionNumber !== 8 && retailEntries.length === 0) {
      return;
    }

    let effectiveEntries = entries;

    if (!isCompletionist && regionNumber !== 8) {
      const patchUpdateEntries = entries.filter((e) =>
        isPatchUpdateLabel(e.versionLabel, e.item.title)
      );
      const dlcEntries = entries.filter(
        (e) =>
          isUpdateLabel(e.versionLabel, e.item.title) &&
          !isPatchUpdateLabel(e.versionLabel, e.item.title)
      );
      const baseEntries = entries.filter(
        (e) => !isUpdateLabel(e.versionLabel, e.item.title)
      );

      let preferredBaseDiscs: typeof entries = [];

      if (baseEntries.length > 0) {
        const retailBase = baseEntries.filter(
          (e) => !isPreReleaseLabel(e.versionLabel)
        );
        const basePool = retailBase.length > 0 ? retailBase : baseEntries;
        const unencryptedBase = basePool.filter(
          (e) => !isEncryptedLabel(e.versionLabel)
        );
        const activePool =
          unencryptedBase.length > 0 ? unencryptedBase : basePool;

        const versionMap = new Map<string, typeof entries>();
        activePool.forEach((e) => {
          const ver = parseCleanVersion(e.versionLabel);
          const list = versionMap.get(ver) || [];
          list.push(e);
          versionMap.set(ver, list);
        });

        const sortedVersions = Array.from(versionMap.keys()).sort((a, b) =>
          preferOriginalRelease ? compareVersions(a, b) : compareVersions(b, a)
        );

        const preferredVerKey = sortedVersions[0];
        preferredBaseDiscs = preferredVerKey
          ? (versionMap.get(preferredVerKey) || []).sort((a, b) => {
              const aDisc = parseDiscNumber(a.versionLabel, a.item.title);
              const bDisc = parseDiscNumber(b.versionLabel, b.item.title);
              return aDisc - bDisc;
            })
          : [];
      }

      let preferredUpdates: typeof entries = [];

      if (patchUpdateEntries.length > 0) {
        const sortedUpdates = [...patchUpdateEntries].sort((a, b) => {
          const aVer = parseCleanVersion(a.versionLabel);
          const bVer = parseCleanVersion(b.versionLabel);
          return preferOriginalRelease
            ? compareVersions(aVer, bVer)
            : compareVersions(bVer, aVer);
        });
        preferredUpdates = [sortedUpdates[0]];
      }

      let preferredDlcs: typeof entries = [];

      if (dlcEntries.length > 0) {
        const monitoredDlcs = dlcEntries.filter(
          (e) => e.item.monitored || e.item.romFileId
        );

        preferredDlcs = monitoredDlcs.length > 0 ? monitoredDlcs : dlcEntries;
      }

      effectiveEntries = [
        ...preferredBaseDiscs,
        ...preferredUpdates,
        ...preferredDlcs,
      ];

      if (effectiveEntries.length === 0 && entries.length > 0) {
        effectiveEntries = [entries[0]];
      }
    }

    const discCount = effectiveEntries.filter((e) =>
      hasDiscTag(e.versionLabel, e.item.title)
    ).length;
    const isMultiDisc = discCount > 1;
    const updateEntries = effectiveEntries.filter((e) =>
      isUpdateLabel(e.versionLabel, e.item.title)
    );
    const baseEntries = effectiveEntries.filter(
      (e) => !isUpdateLabel(e.versionLabel, e.item.title)
    );
    const distinctVersionCount = new Set(
      baseEntries.map((e) => parseCleanVersion(e.versionLabel))
    ).size;
    const hasUpdates = updateEntries.length > 0;
    const isMultiVersion = distinctVersionCount > 1;

    let alternateType: 'versions' | 'discs' | 'both' | 'updates' = 'versions';

    if (hasUpdates && !isMultiVersion && !isMultiDisc) {
      alternateType = 'updates';
    } else if (hasUpdates && (isMultiVersion || isMultiDisc)) {
      alternateType = 'both';
    } else if (isMultiDisc && isMultiVersion) {
      alternateType = 'both';
    } else if (isMultiDisc) {
      alternateType = 'discs';
    } else {
      alternateType = 'versions';
    }

    const isGroupExpanded = Boolean(expandedGameGroups[groupKey]);
    const alternateVersionCount =
      effectiveEntries.length > 1 ? effectiveEntries.length - 1 : 0;

    if (isGroupExpanded) {
      const labelCounts = new Map<string, number>();
      effectiveEntries.forEach((entry) => {
        labelCounts.set(
          entry.versionLabel,
          (labelCounts.get(entry.versionLabel) || 0) + 1
        );
      });

      const usedExpandedLabels = new Set<string>();

      effectiveEntries.forEach((entry, idx) => {
        let displayLabel = entry.versionLabel;

        if ((labelCounts.get(entry.versionLabel) || 0) > 1) {
          const ownTokens = extractOverviewParens(entry.item.overview);
          const peerTokenSets = effectiveEntries
            .filter((_, peerIdx) => peerIdx !== idx)
            .map(
              (peer) =>
                new Set(
                  extractOverviewParens(peer.item.overview).map((t) =>
                    t.toLowerCase()
                  )
                )
            );

          const diffToken = ownTokens.find(
            (tok) =>
              !tok.toLowerCase().startsWith('track ') &&
              tok.toLowerCase() !== 'encrypted' &&
              !displayLabel.toLowerCase().includes(tok.toLowerCase()) &&
              peerTokenSets.some((set) => !set.has(tok.toLowerCase()))
          );

          if (diffToken) {
            displayLabel =
              displayLabel === 'Retail (v1.0)'
                ? `Retail (v1.0) • ${diffToken}`
                : `${displayLabel} • ${diffToken}`;
          }

          if (usedExpandedLabels.has(displayLabel)) {
            let altIdx = 2;

            while (
              usedExpandedLabels.has(
                displayLabel === 'Retail (v1.0)'
                  ? `Retail (v1.0) • Alt ${altIdx}`
                  : `${displayLabel} • Alt ${altIdx}`
              )
            ) {
              altIdx++;
            }

            displayLabel =
              displayLabel === 'Retail (v1.0)'
                ? `Retail (v1.0) • Alt ${altIdx}`
                : `${displayLabel} • Alt ${altIdx}`;
          }
        }

        usedExpandedLabels.add(displayLabel);

        rows.push({
          game: {
            ...entry.item,
            title: entry.baseTitle,
          },
          versionLabel: displayLabel,
          isAlternateGroup,
          alternateVersionCount: idx === 0 ? alternateVersionCount : 0,
          alternateType,
          isGroupExpanded,
          groupKey,
        });
      });
    } else {
      // Multi-disc entries must always use Disc 1 as primary
      const baseRetailEntries = effectiveEntries.filter(
        (e) => !isUpdateLabel(e.versionLabel, e.item.title)
      );
      const baseEntriesPool =
        baseRetailEntries.length > 0 ? baseRetailEntries : effectiveEntries;

      const disc1Entry = baseEntriesPool.find(
        (e) => parseDiscNumber(e.versionLabel, e.item.title) === 1
      );

      let primaryEntry = effectiveEntries[0];

      if (isMultiDisc && disc1Entry) {
        primaryEntry = disc1Entry;
      } else if (isCompletionist) {
        primaryEntry = disc1Entry ?? baseEntriesPool[0] ?? effectiveEntries[0];
      } else {
        const monitoredRetailEntry = baseEntriesPool.find(
          (e) =>
            e.item.monitored &&
            !isPreReleaseLabel(e.versionLabel, e.item.title, e.item.overview)
        );
        const monitoredEntry =
          monitoredRetailEntry ??
          baseEntriesPool.find((e) => e.item.monitored) ??
          effectiveEntries.find((e) => e.item.monitored);
        const nonPreReleaseBaseEntries = baseEntriesPool.filter(
          (e) =>
            !isPreReleaseLabel(e.versionLabel, e.item.title, e.item.overview)
        );
        const retailCandidatePool =
          nonPreReleaseBaseEntries.length > 0
            ? nonPreReleaseBaseEntries
            : baseEntriesPool;
        const unencryptedRetailEntries = retailCandidatePool.filter(
          (e) => !isEncryptedLabel(e.versionLabel)
        );
        const fallbackPool =
          unencryptedRetailEntries.length > 0
            ? unencryptedRetailEntries
            : retailCandidatePool;
        const fallbackRetail = fallbackPool[0] ?? effectiveEntries[0];

        primaryEntry = monitoredEntry ?? fallbackRetail;
      }

      rows.push({
        game: {
          ...primaryEntry.item,
          title: primaryEntry.baseTitle,
        },
        versionLabel: primaryEntry.versionLabel,
        isAlternateGroup,
        alternateVersionCount,
        alternateType,
        isGroupExpanded: false,
        groupKey,
      });
    }
  });

  return rows;
}
