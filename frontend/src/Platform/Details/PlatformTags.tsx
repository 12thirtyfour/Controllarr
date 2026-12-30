import React from 'react';
import Label from 'Components/Label';
import { kinds, sizes } from 'Helpers/Props';
import { useSingleSeries } from 'Platform/usePlatform';
import { useTagList } from 'Tags/useTags';
import sortByProp from 'Utilities/Array/sortByProp';

interface SeriesTagsProps {
  platformId: number;
}

function PlatformTags({ platformId }: SeriesTagsProps) {
  const series = useSingleSeries(platformId)!;
  const tagList = useTagList();

  const tags = series.tags
    .map((tagId) => tagList.find((tag) => tag.id === tagId))
    .filter((tag) => !!tag)
    .sort(sortByProp('label'))
    .map((tag) => tag.label);

  return (
    <div>
      {tags.map((tag) => {
        return (
          <Label key={tag} kind={kinds.INFO} size={sizes.LARGE}>
            {tag}
          </Label>
        );
      })}
    </div>
  );
}

export default PlatformTags;
