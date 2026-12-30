using System.Collections.Generic;
using System.IO;

namespace Controllarr.Core.Dat
{
    public interface IDatParserService
    {
        (DatFile DatFile, List<DatEntry> DatEntries) Parse(Stream stream);
        (DatFile DatFile, List<DatEntry> DatEntries) Parse(string content);
    }
}
