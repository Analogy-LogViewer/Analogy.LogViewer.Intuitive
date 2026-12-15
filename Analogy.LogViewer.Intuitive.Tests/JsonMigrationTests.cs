using Analogy.LogViewer.Serilog.DataTypes;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Serilog.Events;
using System;
using System.Collections.Generic;
using System.IO;
using IntuitiveLogEventReader = Analogy.LogViewer.Intuitive.Serilog.LogEventReader;

namespace Analogy.LogViewer.Intuitive.Tests
{
    [TestClass]
    public class JsonMigrationTests
    {
        [TestMethod]
        public void ReadFromStringParsesCompactJsonLog()
        {
            const string logEntry = "{\"@t\":\"2025-02-19T11:22:13.248837+00:00\",\"@mt\":\"Hello {Name}\",\"@l\":\"Error\",\"Name\":\"Alice\",\"Count\":2}";

            using var reader = new IntuitiveLogEventReader(new StringReader(string.Empty), new CompactJsonFormatMessageFields());
            var evt = reader.ReadFromString(logEntry);
            using var writer = new StringWriter();
            evt.RenderMessage(writer);

            Assert.AreEqual("Hello \"Alice\"", writer.ToString());
            Assert.AreEqual(LogEventLevel.Error, evt.Level);
            Assert.IsTrue(evt.Properties.ContainsKey("Name"));
            Assert.IsTrue(evt.Properties.ContainsKey("Count"));
        }

        [TestMethod]
        public void SerializeAndDeserializeUserSettingsRoundTrips()
        {
            var filename = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.json");
            var settings = new UserSettings
            {
                SubscribePort = ">tcp://localhost:9000",
                PublishPort = ">tcp://localhost:9001",
                FFmpegBinaryFolder = "c:/ffmpeg",
                LastVideoFileLoaded = "sample.mp4",
                ShowAllColumnsFromMetaDataField = false,
                AdditionalColumnsFromMetaDataField = new List<string> { "One", "Two" },
                FileOpenDialogFilters = "*.log",
                SupportFormats = new List<string> { "*.log", "*.gz" },
            };

            try
            {
                Utils.SerializeToJsonFile(settings, filename);
                var loaded = Utils.DeSerializeJsonFile<UserSettings>(filename);

                Assert.IsNotNull(loaded);
                Assert.AreEqual(settings.SubscribePort, loaded.SubscribePort);
                Assert.AreEqual(settings.PublishPort, loaded.PublishPort);
                Assert.AreEqual(settings.FFmpegBinaryFolder, loaded.FFmpegBinaryFolder);
                Assert.AreEqual(settings.LastVideoFileLoaded, loaded.LastVideoFileLoaded);
                Assert.AreEqual(settings.ShowAllColumnsFromMetaDataField, loaded.ShowAllColumnsFromMetaDataField);
                CollectionAssert.AreEqual(settings.AdditionalColumnsFromMetaDataField, loaded.AdditionalColumnsFromMetaDataField);
                CollectionAssert.AreEqual(settings.SupportFormats, loaded.SupportFormats);
            }
            finally
            {
                if (File.Exists(filename))
                {
                    File.Delete(filename);
                }
            }
        }
    }
}