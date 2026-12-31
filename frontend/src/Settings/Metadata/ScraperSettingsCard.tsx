import React, { useCallback } from 'react';
import Label from 'Components/Label';
import SettingsCard from 'Components/SettingsCard/SettingsCard';
import settingsCardStyles from 'Components/SettingsCard/SettingsCard.module.css';
import SettingsCardStatus from 'Components/SettingsCard/SettingsCardStatus';
import { kinds, sizes } from 'Helpers/Props';
import translate from 'Utilities/String/translate';
import {
  formatCooldownDuration,
  getEnabledAssetLabels,
  MetadataScraperConfig,
} from './MetadataSettingsTypes';

export default function ScraperSettingsCard({
  scraper,
  onSelect,
}: {
  scraper: MetadataScraperConfig;
  onSelect: (id: string) => void;
}) {
  const handlePress = useCallback(() => {
    onSelect(scraper.id);
  }, [onSelect, scraper.id]);

  const assetLabels = getEnabledAssetLabels(scraper);

  return (
    <SettingsCard
      name={scraper.name}
      aria-label={`Edit ${scraper.name}`}
      onPress={handlePress}
    >
      <SettingsCardStatus
        dot={scraper.enabled ? 'active' : 'muted'}
        segments={[
          translate(scraper.enabled ? 'Enabled' : 'Disabled'),
          `Priority: ${scraper.priority}`,
        ]}
      />

      <div className={settingsCardStyles.labels}>
        {scraper.cooldownRemainingSeconds &&
        scraper.cooldownRemainingSeconds > 0 ? (
          <Label
            kind={kinds.WARNING}
            size={sizes.SMALL}
            title={scraper.cooldownReason || undefined}
          >
            {`Cooldown: ${formatCooldownDuration(
              scraper.cooldownRemainingSeconds
            )}`}
          </Label>
        ) : null}
        {scraper.quotaSummary ? (
          <Label kind={kinds.INFO} size={sizes.SMALL}>
            {scraper.quotaSummary}
          </Label>
        ) : null}
        {assetLabels.map((lbl) => (
          <Label
            key={lbl}
            kind={scraper.enabled ? kinds.PRIMARY : kinds.DEFAULT}
            size={sizes.SMALL}
          >
            {lbl}
          </Label>
        ))}
      </div>
    </SettingsCard>
  );
}
