using System.Collections.Generic;
using Controllarr.Api.V5.Queue;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;
using Controllarr.Test.Common;
using FluentAssertions;
using NUnit.Framework;

namespace Controllarr.Api.Test.v5.Queue
{
    [TestFixture]
    public class QueueResourceMapperFixture : TestBase
    {
        [Test]
        public void should_empty_game_ids_when_full_season_collection_pack()
        {
            var queue = new Controllarr.Core.Queue.Queue
            {
                Id = 1,
                Title = "Nintendo Game Boy Advance HTGDB Collection",
                Episodes = new List<Game>
                {
                    new Game { Id = 101, Title = "Game 1" },
                    new Game { Id = 102, Title = "Game 2" },
                    new Game { Id = 103, Title = "Game 3" }
                },
                RemoteEpisode = new RemoteGame
                {
                    ParsedEpisodeInfo = new ParsedGameInfo
                    {
                        FullSeason = true
                    }
                }
            };

            var resource = queue.ToResource(includeSeries: false, includeEpisodes: false);

            resource.IsFullSeason.Should().BeTrue();
            resource.GameIds.Should().BeEmpty();
        }

        [Test]
        public void should_populate_game_ids_when_single_game()
        {
            var queue = new Controllarr.Core.Queue.Queue
            {
                Id = 2,
                Title = "Pokemon Emerald",
                Episodes = new List<Game>
                {
                    new Game { Id = 201, Title = "Pokemon Emerald" }
                },
                RemoteEpisode = new RemoteGame
                {
                    ParsedEpisodeInfo = new ParsedGameInfo
                    {
                        FullSeason = false
                    }
                }
            };

            var resource = queue.ToResource(includeSeries: false, includeEpisodes: false);

            resource.IsFullSeason.Should().BeFalse();
            resource.GameIds.Should().ContainSingle().Which.Should().Be(201);
        }

        [Test]
        public void should_map_queue_position_can_reorder_and_download_client_type()
        {
            var queue = new Controllarr.Core.Queue.Queue
            {
                Id = 3,
                Title = "Chrono Trigger (USA)",
                DownloadClient = "Internet Archive",
                DownloadClientType = "InternetArchive",
                QueuePosition = 1,
                CanReorder = true
            };

            var resource = queue.ToResource(includeSeries: false, includeEpisodes: false);

            resource.DownloadClientType.Should().Be("InternetArchive");
            resource.QueuePosition.Should().Be(1);
            resource.CanReorder.Should().BeTrue();
        }
    }
}
