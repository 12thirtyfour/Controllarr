using System;
using System.Collections.Generic;
using System.Linq;
using Controllarr.Core.Configuration;
using Controllarr.Core.Languages;
using Controllarr.Test.Common;
using FluentAssertions;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.Configuration
{
    [TestFixture]
    public class ConfigServiceFixture : TestBase<ConfigService>
    {
        [SetUp]
        public void SetUp()
        {
        }

        [Test]
        public void Add_new_value_to_database()
        {
            const string key = "RssSyncInterval";
            const int value = 12;

            Subject.RssSyncInterval = value;

            AssertUpsert(key, value);
        }

        [Test]
        public void Get_value_should_return_default_when_no_value()
        {
            Subject.RssSyncInterval.Should().Be(15);
        }

        [Test]
        public void get_value_with_persist_should_store_default_value()
        {
            var salt = Subject.HmacSalt;
            salt.Should().NotBeNullOrWhiteSpace();
            AssertUpsert("HmacSalt", salt);
        }

        [Test]
        public void get_value_with_out_persist_should_not_store_default_value()
        {
            var interval = Subject.RssSyncInterval;
            interval.Should().Be(15);
            Mocker.GetMock<IConfigRepository>().Verify(c => c.Insert(It.IsAny<Config>()), Times.Never());
        }

        [Test]
        public void PreferredMetadataLanguage_should_default_to_english()
        {
            Subject.PreferredMetadataLanguage.Should().Be((int)Language.English);
        }

        [Test]
        public void PreferredMetadataLanguage_should_store_value()
        {
            var value = (int)Language.French;

            Subject.PreferredMetadataLanguage = value;

            AssertUpsert("PreferredMetadataLanguage", value);
        }

        [Test]
        public void compression_and_hash_policy_settings_should_have_expected_defaults()
        {
            Subject.CartridgeArchiveFormat.Should().Be("zip");
            Subject.DiscArchiveFormat.Should().Be("chd");
            Subject.ChdmanPath.Should().Be(string.Empty);
            Subject.DolphinToolPath.Should().Be(string.Empty);
            Subject.UnverifiedRomPolicy.Should().Be("reject");
        }

        [Test]
        public void compression_and_hash_policy_settings_should_store_values()
        {
            Subject.CartridgeArchiveFormat = "7z";
            Subject.DiscArchiveFormat = "rvz";
            Subject.ChdmanPath = "/usr/bin/chdman";
            Subject.DolphinToolPath = "/usr/bin/dolphin-tool";
            Subject.UnverifiedRomPolicy = "quarantine";

            AssertUpsert("CartridgeArchiveFormat", "7z");
            AssertUpsert("DiscArchiveFormat", "rvz");
            AssertUpsert("ChdmanPath", "/usr/bin/chdman");
            AssertUpsert("DolphinToolPath", "/usr/bin/dolphin-tool");
            AssertUpsert("UnverifiedRomPolicy", "quarantine");
        }

        private void AssertUpsert(string key, object value)
        {
            Mocker.GetMock<IConfigRepository>().Verify(c => c.Upsert(key.ToLowerInvariant(), value.ToString()));
        }

        [Test]
        [Description("This test will use reflection to ensure each config property read/writes to a unique key")]
        public void config_properties_should_write_and_read_using_same_key()
        {
            var configProvider = Subject;
            var allProperties = typeof(ConfigService).GetProperties().Where(p => p.GetSetMethod() != null).ToList();

            var keys = new List<string>();
            var values = new List<Config>();

            Mocker.GetMock<IConfigRepository>().Setup(c => c.Upsert(It.IsAny<string>(), It.IsAny<string>())).Callback<string, string>((key, value) =>
            {
                keys.Add(key);
                values.Add(new Config { Key = key, Value = value });
            });

            Mocker.GetMock<IConfigRepository>().Setup(c => c.All()).Returns(values);

            foreach (var propertyInfo in allProperties)
            {
                object value = null;

                if (propertyInfo.PropertyType == typeof(string))
                {
                    value = propertyInfo.Name == nameof(ConfigService.HiddenRegions)
                        ? "5,6"
                        : Guid.NewGuid().ToString();
                }
                else if (propertyInfo.PropertyType == typeof(int))
                {
                    value = propertyInfo.Name == nameof(ConfigService.MaxConcurrentImports)
                        ? 1 + (DateTime.Now.Millisecond % 8)
                        : DateTime.Now.Millisecond;
                }
                else if (propertyInfo.PropertyType == typeof(double))
                {
                    value = (double)DateTime.Now.Millisecond;
                }
                else if (propertyInfo.PropertyType == typeof(bool))
                {
                    value = true;
                }
                else if (propertyInfo.PropertyType.BaseType == typeof(Enum))
                {
                    value = 0;
                }

                propertyInfo.GetSetMethod().Invoke(configProvider, new[] { value });
                var returnValue = propertyInfo.GetGetMethod().Invoke(configProvider, null);

                if (propertyInfo.PropertyType.BaseType == typeof(Enum))
                {
                    returnValue = (int)returnValue;
                }

                returnValue.Should().Be(value, propertyInfo.Name);
            }

            keys.Should().OnlyHaveUniqueItems();
        }

        [Test]
        public void should_ignore_null_properties()
        {
            Mocker.GetMock<IConfigRepository>()
                  .Setup(v => v.Get("downloadedepisodesfolder"))
                  .Returns(new Config { Id = 1, Key = "DownloadedEpisodesFolder", Value = @"C:\test".AsOsAgnostic() });

            var dict = new Dictionary<string, object>();
            dict.Add("DownloadedEpisodesFolder", null);
            Subject.SaveConfigDictionary(dict);

            Mocker.GetMock<IConfigRepository>().Verify(c => c.Upsert("downloadedepisodesfolder", It.IsAny<string>()), Times.Never());
        }
    }
}
