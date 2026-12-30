using System;
using System.Collections.Generic;

namespace Controllarr.Core.Games.VirtualLibrary
{
    public class VirtualLibraryProfile
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public string TargetPath { get; set; }
        public string HardwarePreset { get; set; } = "mister";
        public bool GroupMultiDiscFolders { get; set; } = true;
        public bool AutoSyncOnRefresh { get; set; } = true;
        public bool AutoSyncOnImport { get; set; }
        public DateTime? LastSyncedAt { get; set; }
        public int LinkedConsoleCount { get; set; }
        public string LastSyncMessage { get; set; }
    }

    public class VirtualLibraryPresetInfo
    {
        public string Key { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
        public string ExampleLayout { get; set; }
    }

    public interface IVirtualLibraryService
    {
        List<VirtualLibraryPresetInfo> GetPresets();
        List<VirtualLibraryProfile> GetAll();
        VirtualLibraryProfile Save(VirtualLibraryProfile profile);
        void Delete(int id);
        VirtualLibraryProfile SyncVirtualLibrary(int id);
        void SyncAllAuto();
        void SyncAllAutoOnImport();
    }
}
