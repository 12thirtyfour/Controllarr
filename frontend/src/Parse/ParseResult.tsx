import React from 'react';
import FieldSet from 'Components/FieldSet';
import PlatformTitleLink from 'Platform/PlatformTitleLink';
import formatSeason from 'Region/formatRegion';
import translate from 'Utilities/String/translate';
import { ParseModel } from './ParseModel';
import ParseResultItem from './ParseResultItem';
import styles from './ParseResult.module.css';

interface ParseResultProps {
  item: ParseModel;
}

function ParseResult(props: ParseResultProps) {
  const { item } = props;
  const {
    games,
    languages,
    parsedGameInfo,
    series,
  } = item;

  const {
    releaseTitle,
    platformTitle,
    platformTitleInfo,
    releaseHash,
    regionNumber,
    releaseDate,
  } = parsedGameInfo;

  const finalLanguages = languages ?? parsedGameInfo.languages;

  return (
    <div>
      <FieldSet legend={translate('Release')}>
        <ParseResultItem
          title={translate('ReleaseTitle')}
          data={releaseTitle}
        />

        <ParseResultItem
          title={translate('PlatformTitle')}
          data={platformTitle}
        />

        <ParseResultItem
          title={translate('Year')}
          data={platformTitleInfo.year > 0 ? platformTitleInfo.year : '-'}
        />

        <ParseResultItem
          title={translate('AllTitles')}
          data={
            platformTitleInfo.allTitles?.length > 0
              ? platformTitleInfo.allTitles.join(', ')
              : '-'
          }
        />

        <ParseResultItem
          title={translate('ReleaseHash')}
          data={releaseHash ? releaseHash : '-'}
        />
      </FieldSet>

      <FieldSet legend={translate('GameInfo')}>
        <div className={styles.container}>
          <div className={styles.column}>
            <ParseResultItem
              title={translate('Region')}
              data={
                regionNumber == null
                  ? '-'
                  : formatSeason(regionNumber) ?? regionNumber
              }
            />
          </div>

          <div className={styles.column}>
            <ParseResultItem
              title={translate('ReleaseDate')}
              data={releaseDate ?? '-'}
            />
          </div>
        </div>
      </FieldSet>

      <FieldSet legend={translate('Languages')}>
        <ParseResultItem
          title={translate('Languages')}
          data={finalLanguages.map((l) => l.name).join(', ')}
        />
      </FieldSet>

      <FieldSet legend={translate('Details')}>
        <ParseResultItem
          title={translate('MatchedToPlatform')}
          data={
            series ? (
              <PlatformTitleLink
                titleSlug={series.titleSlug}
                title={series.title}
              />
            ) : (
              '-'
            )
          }
        />

        <ParseResultItem
          title={translate('MatchedToRegion')}
          data={
            games.length
              ? formatSeason(games[0].regionNumber, false, series?.titleSlug) ??
                games[0].regionNumber
              : '-'
          }
        />

        <ParseResultItem
          title={translate('MatchedToGames')}
          data={
            games.length ? (
              <div>
                {games.map((e) => {
                  return <div key={e.id}>{e.title}</div>;
                })}
              </div>
            ) : (
              '-'
            )
          }
        />
      </FieldSet>
    </div>
  );
}

export default ParseResult;
