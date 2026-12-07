using System.Collections.Generic;
using NzbDrone.Core.Extras.Files;
using NzbDrone.Core.Platforms;

namespace NzbDrone.Core.Extras
{
    public interface IImportExistingExtraFiles
    {
        int Order { get; }
        IEnumerable<ExtraFile> ProcessFiles(Platform series, List<string> filesOnDisk, List<string> importedFiles, string fileNameBeforeRename);
    }
}
