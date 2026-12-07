import React from 'react';
import DescriptionList from 'Components/DescriptionList/DescriptionList';
import DescriptionListItem from 'Components/DescriptionList/DescriptionListItem';

function PlatformMonitoringOptionsPopoverContent() {
  return (
    <DescriptionList>
      <DescriptionListItem
        title="All Retail"
        data="Marks all official retail regions (US, EUR, JPN, and Other Regions) and excludes unlicensed, aftermarket & homebrew, ROM hacks, utilities, books/magazines/samplers, and translations."
      />

      <DescriptionListItem
        title="All ROMs"
        data="Marks all ROMs in the platform (all retail and non-retail regions) as wanted."
      />

      <DescriptionListItem
        title="Default Region"
        data="Marks only ROMs matching the Console Region configured in UI Settings."
      />

      <DescriptionListItem
        title="Missing"
        data="Marks all entries that do not have a downloaded file as wanted."
      />

      <DescriptionListItem
        title="None"
        data="Does not monitor the platform, any regions, or any ROMs."
      />

      <DescriptionListItem
        title="Non-Retail"
        data="Marks only non-retail regions (Unlicensed, Aftermarket & Homebrew, ROM Hacks, Utilities, Books/Magazines/Samplers, and Translations) and excludes retail regions."
      />
    </DescriptionList>
  );
}

export default PlatformMonitoringOptionsPopoverContent;
