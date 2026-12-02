#pragma warning disable MA0048
#pragma warning disable RS0030
using Analogy.Interfaces;
using Analogy.Interfaces.DataTypes;
using Analogy.LogViewer.Intuitive.WinForms.Properties;
using Analogy.LogViewer.Template.WinForms;
using CsvHelper;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Analogy.LogViewer.Intuitive.WinForms.LogsParser
{
    public sealed class ElasticCsvDataProvider : OfflineDataProviderWinForms
    {
        public override string? OptionalTitle { get; set; } = "Hawk-Eye CSV Log";
        public override string? InitialFolderFullPath { get; set; } = Environment.CurrentDirectory;
        public override Image? LargeImage { get; set; } = Resources.elasticsearch32x32;
        public override Image? SmallImage { get; set; } = Resources.elasticsearch16x16;
        public override string FileOpenDialogFilters { get; set; } = "log files (*.csv)|*.csv";
        public override Guid Id { get; set; } = new Guid("417535d6-ed53-42aa-a0b2-f3a0cf96241f");

        public override IEnumerable<string> SupportFormats { get; set; } = new[] { "*.csv" };

        public override async Task InitializeDataProvider(ILogger logger)
        {
            await base.InitializeDataProvider(logger);
        }

        public override async Task<IEnumerable<IAnalogyLogMessage>> Process(string fileName,
            ILogMessageCreatedHandler messagesHandler, CancellationToken token)
        {
            var msgs = new List<IAnalogyLogMessage>(0);
            if (CanOpenFile(fileName))
            {
                using var csv = CreateCsvReader(fileName);
                while (await csv.ReadAsync(token))
                {
                    try
                    {
                        var record = ReadRecord(csv);
                        var entry = ParseMessage(record);
                        entry.RawText = csv.RawRecord.ToString();
                        entry.RawTextType = AnalogyRowTextType.PlainText;
                        messagesHandler.AppendMessage(entry, fileName);
                        msgs.Add(entry);
                    }
                    catch (Exception e)
                    {
                        AnalogyErrorMessage err = new AnalogyErrorMessage("Error Decrypting: " + e);
                        messagesHandler.AppendMessage(err, "Analogy");
                        msgs.Add(err);
                    }
                }
            }

            return msgs;
        }

        private IAnalogyLogMessage ParseMessage(ElasticRowRecord record)
        {
            var m = new AnalogyLogMessage()
            {
                Text = $"{ParseDateTime(record.Timestamp)}: {record.Text}",
                MachineName = record.MachineName,
                User = record.User,
                Module = record.ProcessName,
                Source = record.LoggerName,
                ThreadId = int.TryParse(record.ThreadId, NumberStyles.Any, new CultureInfo("en-US"), out var ti) ? ti : -1,
                ProcessId = int.TryParse(record.ProcessId, NumberStyles.Any, new CultureInfo("en-US"), out var pi) ? pi : -1,
                Level = AnalogyLogMessage.ParseLogLevelFromString(record.LogLevel),
                Date = ParseDateTime(record.Timestamp),
                LineNumber = long.TryParse(record.Line, NumberStyles.Any, new CultureInfo("en-US"), out var ln) ? ln : -1,
                MethodName = record.LabelMethod,
                RawTextType = AnalogyRowTextType.None,
            };
            ResetFieldsIfNeeded(record);
            AddIfNotEmpty(m, "Application Instance", record.ApplicationInstance);
            AddIfNotEmpty(m, "Session Id", record.MetaSessionId);
            AddIfNotEmpty(m, "Session Id", record.SessionId);
            AddIfNotEmpty(m, "Message Template", record.MessageTemplate);
            AddIfNotEmpty(m, "Exception", record.ExceptionMessage);
            AddIfNotEmpty(m, "StackTrace", record.ExceptionStack);
            AddIfNotEmpty(m, "PowerCycleUuid", record.PowerCycleUuid);
            AddIfNotEmpty(m, "ProcedureUuid", record.ProcedureUuid);
            AddIfNotEmpty(m, "PairingUuid", record.PairingUuid);
            AddIfNotEmpty(m, "Msix", record.Msix);
            AddIfNotEmpty(m, "MMA", record.MMAVersion);
            AddIfNotEmpty(m, "DaVinciSoftwareVersion", record.DaVinciSoftwareVersion);
            AddIfNotEmpty(m, "Session Summary", record.SessionSummary);
            if (m.AdditionalProperties is not null)
            {
                if (m.AdditionalProperties.TryGetValue("Exception", out var er) && !string.IsNullOrEmpty(er))
                {
                    m.Text += Environment.NewLine + string.Format(CultureInfo.InvariantCulture, "Error: {0}", er);
                }
                if (m.AdditionalProperties.TryGetValue("StackTrace", out var ex) && !string.IsNullOrEmpty(ex))
                {
                    m.Text += Environment.NewLine + string.Format(CultureInfo.InvariantCulture, "Exception: {0}", ex);
                }
            }

            if (!string.IsNullOrEmpty(record.SessionId))
            {
                m.Text += Environment.NewLine + $"Session: {record.SessionId}";
            }
            if (!string.IsNullOrEmpty(record.MetaSessionId))
            {
                m.Text += Environment.NewLine + $"Session: {record.MetaSessionId}";
            }
            return m;
        }

        private static void ResetFieldsIfNeeded(ElasticRowRecord record)
        {
            if (record.MetaSessionId is "-")
            {
                record.MetaSessionId = string.Empty;
            }
            if (record.SessionId is "-")
            {
                record.SessionId = string.Empty;
            }
            if (record.ProcedureUuid is "-")
            {
                record.ProcedureUuid = string.Empty;
            }
            if (record.ExceptionStack is "-")
            {
                record.ExceptionStack = string.Empty;
            }
            if (record.ExceptionMessage is "-")
            {
                record.ExceptionMessage = string.Empty;
            }
            if (record.LabelMethod is "-")
            {
                record.LabelMethod = string.Empty;
            }
            if (record.LabelMessage is "-")
            {
                record.LabelMessage = string.Empty;
            }
            if (record.ProcedureInstance is "-")
            {
                record.ProcedureInstance = string.Empty;
            }
            if (record.DaVinciSoftwareVersion is "-")
            {
                record.DaVinciSoftwareVersion = string.Empty;
            }
            if (record.MMAVersion is "-")
            {
                record.MMAVersion = string.Empty;
            }
            if (record.User is "-")
            {
                record.User = string.Empty;
            }
        }

        private void AddIfNotEmpty(AnalogyLogMessage msg, string key, string value)
        {
            if (string.IsNullOrEmpty(value) || value is "-")
            {
                return;
            }
            msg.AddOrReplaceAdditionalProperty(key, value, StringComparer.OrdinalIgnoreCase);
        }
        public static DateTimeOffset ParseDateTime(string timestamp)
        {
            if (DateTimeOffset.TryParseExact(timestamp, "MMM dd, yyyy @ HH:mm:ss.fffK", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset dt))
            {
                return dt;
            }
            if (DateTimeOffset.TryParseExact(timestamp, "MMM d, yyyy @ HH:mm:ss.fffK", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out dt))
            {
                return dt;
            }
            return DateTimeOffset.UtcNow;
        }

        private static CsvReader CreateCsvReader(string fileName) => CsvReader.Create(new StreamReader(fileName), new CsvReaderOptions
        {
            FormatProvider = CultureInfo.InvariantCulture,
            HasHeader = true,
            MissingField = CsvMissingFieldHandling.ReturnEmpty,
        }, false);

        private static ElasticRowRecord ReadRecord(CsvReader csv) => new ElasticRowRecord
        {
            Timestamp = ReadField(csv, "@timestamp", "Timestamp (@timestamp)"),
            MachineName = ReadField(csv, "agent.name", "Hub (agent.name)"),
            LogLevel = ReadField(csv, "log.level", "Log Level (log.level)"),
            Text = ReadField(csv, "message"),
            LabelMessage = ReadField(csv, "labels.msg"),
            LabelMethod = ReadField(csv, "labels.method"),
            ExceptionMessage = ReadField(csv, "metadata.ExceptionDetail.Message"),
            User = ReadField(csv, "user.name"),
            ThreadId = ReadField(csv, "process.thread.id"),
            ProcessId = ReadField(csv, "process.pid"),
            ProcessName = ReadField(csv, "process.name"),
            LoggerName = ReadField(csv, "log.logger"),
            MessageTemplate = ReadField(csv, "labels.MessageTemplate"),
            ProcedureInstance = ReadField(csv, "metadata.ProcedureInstance"),
            ApplicationInstance = ReadField(csv, "metadata.ApplicationInstance"),
            ExceptionStack = ReadField(csv, "error.stack_trace"),
            SessionId = ReadField(csv, "labels.SessionId"),
            MetaSessionId = ReadField(csv, "metadata.SessionId"),
            PowerCycleUuid = ReadField(csv, "labels.PowerCycleUuid"),
            ProcedureUuid = ReadField(csv, "labels.ProcedureUuid"),
            PairingUuid = ReadField(csv, "labels.PairingUuid"),
            Msix = ReadField(csv, "labels.MsixVersion"),
            MMAVersion = ReadField(csv, "labels.MMAVersion"),
            DaVinciSoftwareVersion = ReadField(csv, "labels.DaVinciSoftwareVersion"),
            SessionSummary = ReadField(csv, "labels.SessionSummary"),
        };

        private static string ReadField(CsvReader csv, params string[] names)
        {
            foreach (string name in names)
            {
                if (csv.TryGetFieldIndex(name, out int index))
                {
                    return csv.GetString(index) ?? string.Empty;
                }
            }
            return string.Empty;
        }
    }

    public class ElasticRowRecord
    {
        public string Timestamp { get; set; } = "";
        public string MachineName { get; set; } = "";
        public string LogLevel { get; set; } = "";
        public string Text { get; set; } = "";
        public string MessageTemplate { get; set; } = "";
        public string LabelMessage { get; set; } = "";
        public string ExceptionMessage { get; set; } = "";
        public string ExceptionStack { get; set; } = "";
        public string User { get; set; } = "";
        public string ThreadId { get; set; } = "";
        public string ProcessId { get; set; } = "";
        public string ProcessName { get; set; } = "";
        public string LoggerName { get; set; } = "";
        public string LabelMethod { get; set; } = "";
        public string Line { get; set; } = "";
        public string ApplicationInstance { get; set; } = "";
        public string ProcedureInstance { get; set; } = "";
        public string SessionId { get; set; } = "";
        public string MetaSessionId { get; set; } = "";
        public string PowerCycleUuid { get; set; } = "";
        public string ProcedureUuid { get; set; } = "";
        public string PairingUuid { get; set; } = "";
        public string Msix { get; set; } = "";
        public string MMAVersion { get; set; } = "";
        public string DaVinciSoftwareVersion { get; set; } = "";
        public string SessionSummary { get; set; } = "";
    }
}