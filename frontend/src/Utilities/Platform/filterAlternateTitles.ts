import { AlternateTitle } from 'Platform/Platform';

function filterAlternateTitles(
  alternateTitles: AlternateTitle[],
  platformTitle: string | null,
  regionNumber?: number
) {
  const globalTitles: AlternateTitle[] = [];
  const seasonTitles: AlternateTitle[] = [];

  if (alternateTitles) {
    alternateTitles.forEach((alternateTitle) => {
      const hasAltSeasonNumber =
        alternateTitle.regionNumber !== -1 &&
        alternateTitle.regionNumber !== undefined;

      if (!hasAltSeasonNumber && alternateTitle.title !== platformTitle) {
        globalTitles.push(alternateTitle);
        return;
      }

      if (
        regionNumber !== undefined &&
        regionNumber === alternateTitle.regionNumber
      ) {
        seasonTitles.push(alternateTitle);
        return;
      }
    });
  }

  if (regionNumber === undefined) {
    return globalTitles;
  }

  return seasonTitles;
}

export default filterAlternateTitles;
