using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Controllarr.Core.Games;
using Controllarr.Core.History;
using Controllarr.Core.Indexers;
using Controllarr.Core.IndexerSearch;
using Controllarr.Core.Languages;
using Controllarr.Core.MetadataSource.Game;
using Controllarr.Core.Platforms;
using Controllarr.Core.Qualities;

namespace Controllarr.Core.MediaFiles.Patching
{
    public partial class RomHackAutomationService
    {
        public RomHackAcquireResult TryAcquirePatchForGame(Platform series, Game episode, bool searchMissingBaseRom = true)
        {
            if (series == null || episode == null)
            {
                return new RomHackAcquireResult
                {
                    Success = false,
                    Message = "Platform and game are required for patch-first ROM hack acquisition."
                };
            }

            if (episode.RegionNumber != GameCatalogProxy.RegionRomHacks &&
                episode.RegionNumber != GameCatalogProxy.RegionTranslations)
            {
                return new RomHackAcquireResult
                {
                    Success = false,
                    Message = "Patch-first acquisition is only applicable to ROM Hacks or Translations region entries."
                };
            }

            var isTranslation = episode.RegionNumber == GameCatalogProxy.RegionTranslations;
            var kindLabel = isTranslation ? "translation" : "ROM hack";

            var cleanQuery = BuildPatchSearchQuery(episode.Title);
            if (string.IsNullOrWhiteSpace(cleanQuery))
            {
                return new RomHackAcquireResult
                {
                    Success = false,
                    Message = $"Unable to build a clean search query from {kindLabel} title '{episode.Title}'."
                };
            }

            _logger?.Debug("Searching community patch sources first for {0} '{1}' ({2})", kindLabel, cleanQuery, series.Title);

            var candidates = SearchCommunitySources(cleanQuery, series.TitleSlug, includeHomebrew: false)
                .Where(c => !c.IsHomebrew)
                .Where(c => c.HasDirectDownload && c.RelevanceScore >= 40)
                .Where(c => !c.FileSize.HasValue || c.FileSize.Value <= MaxAutoPatchDownloadBytes)
                .Where(c => IsSafeAutoPatchTitleMatch(cleanQuery, c.Title, c.PatchFormat, c.BaseRomCrc32))
                .OrderByDescending(c => IsPreferredPatchType(c, isTranslation))
                .ThenByDescending(c => c.RelevanceScore)
                .ThenByDescending(c => GetFormatPriorityScore(c.PatchFormat))
                .Take(3)
                .ToList();

            if (!candidates.Any())
            {
                return new RomHackAcquireResult
                {
                    Success = false,
                    Message = $"No downloadable .bps/.ips/.xdelta {kindLabel} patch candidates found for '{cleanQuery}'."
                };
            }

            RomHackAcquireResult missingBaseResult = null;
            RomHackAcquireResult lastFailure = null;

            foreach (var candidate in candidates)
            {
                var attempt = AcquireAndCreate(new RomHackAcquireRequest
                {
                    PlatformId = series.Id,
                    TargetEpisodeId = episode.Id,
                    Title = episode.Title,
                    DownloadUrl = candidate.DownloadUrl,
                    PageUrl = candidate.PageUrl,
                    BaseGameTitle = candidate.BaseGameTitle,
                    BaseRomCrc32 = candidate.BaseRomCrc32,
                    BaseRomMd5 = candidate.BaseRomMd5,
                    BaseRomSha1 = candidate.BaseRomSha1,
                    IsHomebrew = false,
                    SearchMissingBaseRom = false,
                    PatchSource = candidate.SourceName
                });

                if (attempt.Success)
                {
                    attempt.PatchSource ??= candidate.SourceName;
                    return attempt;
                }

                lastFailure = attempt;
                if (attempt.BaseRomMissing && missingBaseResult == null)
                {
                    missingBaseResult = attempt;
                }
            }

            if (missingBaseResult != null)
            {
                if (searchMissingBaseRom)
                {
                    var queued = TryQueueMissingBaseRomSearch(
                        series,
                        missingBaseResult.BaseRomCrc32,
                        candidates.FirstOrDefault(c => !string.IsNullOrWhiteSpace(c.BaseGameTitle))?.BaseGameTitle,
                        cleanQuery,
                        preferJapanBase: isTranslation);
                    missingBaseResult.BaseRomSearchQueued = queued;
                }

                return missingBaseResult;
            }

            return lastFailure ?? new RomHackAcquireResult
            {
                Success = false,
                Message = $"Unable to acquire and apply a patch for '{episode.Title}'."
            };
        }

        public RomHackAcquireResult AcquireAndCreate(RomHackAcquireRequest request)
        {
            if (request == null || request.PlatformId <= 0 ||
                (string.IsNullOrWhiteSpace(request.DownloadUrl) && string.IsNullOrWhiteSpace(request.PageUrl)))
            {
                return new RomHackAcquireResult
                {
                    Success = false,
                    Message = "PlatformId and DownloadUrl are required."
                };
            }

            var platform = _platformService.GetSeries(request.PlatformId);
            if (platform == null)
            {
                return new RomHackAcquireResult
                {
                    Success = false,
                    Message = $"Platform {request.PlatformId} not found."
                };
            }

            if (!string.IsNullOrWhiteSpace(request.BaseRomPath) &&
                !string.IsNullOrWhiteSpace(platform.Path) &&
                !IsPathWithinDirectory(request.BaseRomPath, platform.Path))
            {
                return new RomHackAcquireResult
                {
                    Success = false,
                    Message = "BaseRomPath must reside inside the selected platform library folder."
                };
            }

            if (!string.IsNullOrWhiteSpace(request.DownloadUrl) &&
                !IsSafeExternalHttpUrl(request.DownloadUrl, out var downloadUrlReason))
            {
                return new RomHackAcquireResult
                {
                    Success = false,
                    Message = $"Blocked unsafe DownloadUrl: {downloadUrlReason}"
                };
            }

            if (!string.IsNullOrWhiteSpace(request.PageUrl) &&
                !IsSafeExternalHttpUrl(request.PageUrl, out var pageUrlReason))
            {
                return new RomHackAcquireResult
                {
                    Success = false,
                    Message = $"Blocked unsafe PageUrl: {pageUrlReason}"
                };
            }

            var effectiveDownloadUrl = request.DownloadUrl;
            var effectiveBaseGameTitle = request.BaseGameTitle;
            var effectiveBaseCrc32 = request.BaseRomCrc32;
            var effectiveBaseMd5 = request.BaseRomMd5;
            var effectiveBaseSha1 = request.BaseRomSha1;

            if ((string.IsNullOrWhiteSpace(effectiveDownloadUrl) || IsHtmlDetailPageUrl(effectiveDownloadUrl)) &&
                !request.IsHomebrew)
            {
                var detailUrl = !string.IsNullOrWhiteSpace(request.PageUrl) ? request.PageUrl : effectiveDownloadUrl;
                var resolved = TryResolveRomhackPlazaDetailPage(detailUrl, request.Title, platform.TitleSlug);
                if (resolved != null && resolved.HasDirectDownload && !string.IsNullOrWhiteSpace(resolved.DownloadUrl))
                {
                    effectiveDownloadUrl = resolved.DownloadUrl;
                    if (string.IsNullOrWhiteSpace(effectiveBaseGameTitle))
                    {
                        effectiveBaseGameTitle = resolved.BaseGameTitle;
                    }

                    if (string.IsNullOrWhiteSpace(effectiveBaseCrc32))
                    {
                        effectiveBaseCrc32 = resolved.BaseRomCrc32;
                    }

                    if (string.IsNullOrWhiteSpace(effectiveBaseMd5))
                    {
                        effectiveBaseMd5 = resolved.BaseRomMd5;
                    }

                    if (string.IsNullOrWhiteSpace(effectiveBaseSha1))
                    {
                        effectiveBaseSha1 = resolved.BaseRomSha1;
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(effectiveDownloadUrl) || IsHtmlDetailPageUrl(effectiveDownloadUrl))
            {
                return new RomHackAcquireResult
                {
                    Success = false,
                    BaseRomMissing = false,
                    PatchDownloadUrl = effectiveDownloadUrl,
                    Message = "No direct binary patch download link was found on the detail page."
                };
            }

            if (!IsSafeExternalHttpUrl(effectiveDownloadUrl, out var resolvedUrlReason))
            {
                return new RomHackAcquireResult
                {
                    Success = false,
                    BaseRomMissing = false,
                    PatchDownloadUrl = effectiveDownloadUrl,
                    Message = $"Blocked unsafe resolved download URL: {resolvedUrlReason}"
                };
            }

            var tempDir = Path.Combine(Path.GetTempPath(), "controllarr_romhack_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);

            try
            {
                var uri = new Uri(effectiveDownloadUrl);
                var fileName = Path.GetFileName(uri.LocalPath);
                if (string.IsNullOrWhiteSpace(fileName))
                {
                    fileName = SanitizeFileName(request.Title ?? "patch") + (request.IsHomebrew ? ".zip" : ".bps");
                }

                var localArtifactPath = Path.Combine(tempDir, fileName);
                DownloadArtifact(effectiveDownloadUrl, localArtifactPath);

                if (File.Exists(localArtifactPath) && LooksLikeHtmlDocument(localArtifactPath))
                {
                    return new RomHackAcquireResult
                    {
                        Success = false,
                        BaseRomMissing = false,
                        PatchDownloadUrl = effectiveDownloadUrl,
                        Message = "Download URL returned an HTML webpage instead of a binary patch or archive file."
                    };
                }

                if (request.IsHomebrew && _downloadedGamesImportService != null)
                {
                    var importResults = _downloadedGamesImportService.ProcessPath(localArtifactPath, GameImport.ImportMode.Move, platform);
                    var imported = importResults?.FirstOrDefault(r => r.Result == GameImport.ImportResultType.Imported);
                    if (imported != null)
                    {
                        return new RomHackAcquireResult
                        {
                            Success = true,
                            PatchFormat = "Homebrew",
                            PatchDownloadUrl = effectiveDownloadUrl,
                            OutputRomPath = imported.RomFile?.RelativePath,
                            GameId = imported.RomFile?.Games.Value?.FirstOrDefault()?.Id,
                            RomFileId = imported.RomFile?.Id,
                            Message = $"Imported homebrew '{request.Title}' into {platform.Title}."
                        };
                    }
                }

                var patchRequest = new RomPatchRequestModel
                {
                    PlatformId = platform.Id,
                    TargetEpisodeId = request.TargetEpisodeId,
                    BaseEpisodeFileId = request.BaseEpisodeFileId,
                    BaseRomPath = request.BaseRomPath,
                    PatchFilePath = localArtifactPath,
                    PatchFileName = fileName,
                    OutputTitle = request.Title,
                    BaseGameTitleHint = effectiveBaseGameTitle,
                    ExpectedBaseRomCrc32 = effectiveBaseCrc32,
                    ExpectedBaseRomMd5 = effectiveBaseMd5,
                    ExpectedBaseRomSha1 = effectiveBaseSha1,
                    RequireDatVerification = true
                };

                var patchResult = _romPatchingService.ApplyPatchToLibrary(patchRequest)
                    ?? _romPatchingService.TryApplyPatchFileForSeries(localArtifactPath, platform);

                if (patchResult != null && patchResult.Success)
                {
                    var sourceName = ResolvePatchSourceName(request.PatchSource, effectiveDownloadUrl);
                    var message = $"Downloaded {patchResult.Format} patch, applied onto '{patchResult.BaseRomName}', and imported '{request.Title}' into {platform.Title}.";
                    RecordPatchHistory(platform, request, patchResult, effectiveDownloadUrl, sourceName, message);

                    return new RomHackAcquireResult
                    {
                        Success = true,
                        PatchFormat = patchResult.Format,
                        PatchSource = sourceName,
                        PatchDownloadUrl = effectiveDownloadUrl,
                        BaseRomName = patchResult.BaseRomName,
                        BaseRomCrc32 = patchResult.BaseRomCrc32,
                        OutputRomPath = patchResult.OutputRomPath,
                        OutputCrc32 = patchResult.OutputCrc32,
                        OutputSha1 = patchResult.OutputSha1,
                        GameId = patchResult.GameId,
                        RomFileId = patchResult.RomFileId,
                        Message = message
                    };
                }

                var isMissingBase = DetermineIfBaseRomMissing(patchResult);
                var queuedSearch = false;
                var expectedCrc = patchResult?.ExpectedBaseRomCrc32 ?? effectiveBaseCrc32;

                if (isMissingBase && request.SearchMissingBaseRom)
                {
                    var targetIsTranslation = false;
                    if (request.TargetEpisodeId.HasValue && _gameService != null)
                    {
                        var targetGame = (_gameService.GetEpisodeBySeries(platform.Id) ?? new List<Game>())
                            .FirstOrDefault(g => g.Id == request.TargetEpisodeId.Value);
                        targetIsTranslation = targetGame?.RegionNumber == GameCatalogProxy.RegionTranslations;
                    }
                    else
                    {
                        targetIsTranslation = RegionHelper.IsTranslation(request.Title, request.Title);
                    }

                    queuedSearch = TryQueueMissingBaseRomSearch(
                        platform,
                        expectedCrc,
                        effectiveBaseGameTitle,
                        request.Title,
                        preferJapanBase: targetIsTranslation);
                }

                return new RomHackAcquireResult
                {
                    Success = false,
                    BaseRomMissing = isMissingBase,
                    BaseRomSearchQueued = queuedSearch,
                    PatchFormat = patchResult?.Format,
                    PatchDownloadUrl = effectiveDownloadUrl,
                    BaseRomCrc32 = expectedCrc,
                    Message = patchResult?.Message ?? $"Matching base retail ROM for '{effectiveBaseGameTitle ?? request.Title}' was not found in your {platform.Title} library."
                };
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Failed to acquire/apply ROM hack or homebrew '{0}' from {1}", request.Title, effectiveDownloadUrl);
                return new RomHackAcquireResult
                {
                    Success = false,
                    PatchDownloadUrl = effectiveDownloadUrl,
                    Message = ex.Message
                };
            }
            finally
            {
                try
                {
                    if (Directory.Exists(tempDir))
                    {
                        Directory.Delete(tempDir, true);
                    }
                }
                catch (Exception ex)
                {
                    _logger.Debug(ex, "Unable to clean up temporary ROM hack staging directory {0}", tempDir);
                }
            }
        }

        private void RecordPatchHistory(
            Platform platform,
            RomHackAcquireRequest request,
            RomPatchResultModel patchResult,
            string effectiveDownloadUrl,
            string sourceName,
            string message)
        {
            var gameId = patchResult.GameId ?? request.TargetEpisodeId;
            if (_historyRepository == null || !gameId.HasValue || gameId.Value <= 0)
            {
                return;
            }

            try
            {
                var importedPath = !string.IsNullOrWhiteSpace(patchResult.OutputRomPath) && !string.IsNullOrWhiteSpace(platform.Path)
                    ? Path.Combine(platform.Path, patchResult.OutputRomPath)
                    : patchResult.OutputRomPath ?? string.Empty;

                var history = new GameHistory
                {
                    EventType = GameHistoryEventType.DownloadFolderImported,
                    Date = DateTime.UtcNow,
                    Quality = new QualityModel(Quality.Unknown),
                    SourceTitle = $"{request.Title} ({patchResult.Format ?? "ROM"} Patch)",
                    PlatformId = platform.Id,
                    GameId = gameId.Value,
                    Languages = new List<Language> { Language.English }
                };

                if (patchResult.RomFileId.HasValue)
                {
                    history.Data["FileId"] = patchResult.RomFileId.Value.ToString();
                }

                history.Data["DroppedPath"] = effectiveDownloadUrl ?? string.Empty;
                history.Data["ImportedPath"] = importedPath;
                history.Data["DownloadClient"] = sourceName;
                history.Data["DownloadClientName"] = sourceName;
                history.Data["Indexer"] = sourceName;
                history.Data["DownloadUrl"] = effectiveDownloadUrl ?? string.Empty;
                history.Data["Protocol"] = ((int)DownloadProtocol.Http).ToString();
                history.Data["PatchFormat"] = patchResult.Format ?? "ROM";
                history.Data["BaseRomName"] = patchResult.BaseRomName ?? string.Empty;
                history.Data["Message"] = message ?? string.Empty;

                _historyRepository.Insert(history);
            }
            catch (Exception ex)
            {
                _logger?.Debug(ex, "Unable to record history entry for patched ROM '{0}'", request.Title);
            }
        }

        private bool TryQueueMissingBaseRomSearch(
            Platform platform,
            string expectedBaseCrc32,
            string baseGameTitleHint,
            string fallbackTitle,
            bool preferJapanBase = false)
        {
            if (_commandQueueManager == null || _gameService == null || platform == null)
            {
                return false;
            }

            var datBaseName = !string.IsNullOrWhiteSpace(expectedBaseCrc32)
                ? _datCacheService?.FindByCrc32(expectedBaseCrc32)?.GameName
                : null;

            var searchTarget = BuildPatchSearchQuery(datBaseName)
                ?? BuildPatchSearchQuery(baseGameTitleHint)
                ?? BuildPatchSearchQuery(fallbackTitle);

            if (string.IsNullOrWhiteSpace(searchTarget))
            {
                return false;
            }

            var tokens = Tokenize(searchTarget);
            var retailGames = (_gameService.GetEpisodeBySeries(platform.Id) ?? new List<Game>())
                .Where(g => !g.HasFile && g.RegionNumber >= 1 && g.RegionNumber <= 4 && !string.IsNullOrWhiteSpace(g.Title))
                .ToList();

            var matchesQuery = retailGames
                .Select(g => new
                {
                    Game = g,
                    Score = ComputeRelevanceScore(searchTarget, g.Title)
                })
                .Where(x => x.Score >= 50 ||
                            x.Game.Title.Contains(searchTarget, StringComparison.OrdinalIgnoreCase) ||
                            (tokens.Count > 0 && tokens.All(t => x.Game.Title.Contains(t, StringComparison.OrdinalIgnoreCase))));

            var orderedMatches = preferJapanBase
                ? matchesQuery.OrderByDescending(x => x.Game.RegionNumber == GameCatalogProxy.RegionJapan).ThenByDescending(x => x.Score)
                : matchesQuery.OrderByDescending(x => x.Score);

            var matchingIds = orderedMatches
                .Select(x => x.Game.Id)
                .Take(3)
                .ToList();

            if (!matchingIds.Any())
            {
                return false;
            }

            _commandQueueManager.Push(new GameSearchCommand(matchingIds));
            return true;
        }
    }
}
