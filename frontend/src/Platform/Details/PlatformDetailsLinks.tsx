import React, { useMemo } from 'react';
import ClipboardButton from 'Components/Link/ClipboardButton';
import Link from 'Components/Link/Link';
import { kinds, sizes } from 'Helpers/Props';
import Series from 'Platform/Platform';
import translate from 'Utilities/String/translate';
import { isPlatformRetroAchievementsSupported } from './gameAchievementsHelper';
import styles from './PlatformDetailsLinks.module.css';

type PlatformDetailsLinksProps = Pick<Series, 'catalogId'> & {
  platformTitleOrSlug?: string;
};

interface PlatformDetailsLink {
  externalId?: string | number;
  name: string;
  url: string;
}

function PlatformDetailsLinks(props: PlatformDetailsLinksProps) {
  const { catalogId, platformTitleOrSlug } = props;

  const links = useMemo(() => {
    const validLinks: PlatformDetailsLink[] = [];

    if (catalogId) {
      validLinks.push(
        {
          externalId: catalogId,
          name: 'IGDB',
          url: 'https://www.igdb.com/',
        },
        {
          name: 'No-Intro',
          url: 'https://datomatic.no-intro.org/',
        },
        {
          name: 'Redump',
          url: 'http://redump.org/',
        }
      );

      if (isPlatformRetroAchievementsSupported(platformTitleOrSlug)) {
        validLinks.push({
          name: 'RetroAchievements',
          url: 'https://retroachievements.org/',
        });
      }
    }

    return validLinks.sort(
      (a, b) => Number(!a.externalId) - Number(!b.externalId)
    );
  }, [catalogId, platformTitleOrSlug]);

  return (
    <div className={styles.links}>
      {links.map((link) => (
        <div key={link.name} className={styles.linkBlock}>
          <Link className={styles.link} to={link.url}>
            {link.name}
          </Link>

          {link.externalId ? (
            <ClipboardButton
              className={styles.copyButton}
              value={`${link.externalId}`}
              title={translate('CopyToClipboard')}
              kind={kinds.DEFAULT}
              size={sizes.SMALL}
              label={link.externalId}
            />
          ) : null}
        </div>
      ))}
    </div>
  );
}

export default PlatformDetailsLinks;
