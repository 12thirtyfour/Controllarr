using System.Collections.Generic;

namespace Controllarr.Core.MetadataSource.Game
{
    public interface IPlatformRegistry
    {
        IReadOnlyList<PlatformCatalogEntry> GetAll();
        PlatformCatalogEntry FindBySlug(string slug);
        PlatformCatalogEntry FindByCatalogId(int catalogId);
        PlatformCatalogEntry FindBySlugOrAlias(string slugOrAlias);
        bool IsDeviceSupported(string deviceKey, string canonicalSlug);
        string GetMisterCore(string slug, string fallback = null);
        string GetMisterRelativePath(string slug, string fallback = null);
        string GetAnaloguePocketCore(string slug, string fallback = null);
        string GetAnaloguePocketRelativePath(string slug, string fallback = null);
        string GetOnionOsCode(string slug, string fallback = null);
        string GetEmulationStationSlug(string slug, string fallback = null);
        string GetBatoceraSlug(string slug, string fallback = null);
        string GetEverdriveFolder(string slug, string fallback = null);
        string GetRetroArchSystem(string slug, string fallback = null);
        bool IsOpticalRedump(string slug);
        bool SupportsChd(string slug);
        bool SupportsRvz(string slug);
    }
}
