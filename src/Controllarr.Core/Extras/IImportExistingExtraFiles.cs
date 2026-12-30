using System.Collections.Generic;
using Controllarr.Core.Extras.Files;
using Controllarr.Core.Platforms;

namespace Controllarr.Core.Extras
{
    public interface IImportExistingExtraFiles
    {
        int Order { get; }
        IEnumerable<ExtraFile> ProcessFiles(Platform series, List<string> filesOnDisk, List<string> importedFiles, string fileNameBeforeRename);
    }
}
