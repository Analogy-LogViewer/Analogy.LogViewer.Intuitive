#pragma warning disable CS8604 // Possible null reference argument.
#pragma warning disable CS8625 // Cannot convert null literal to non-nullable reference type.
#pragma warning disable CS8601 // Possible null reference assignment.
using Analogy.LogViewer.Serilog.DataTypes;
using Serilog.Events;
using Serilog.Parsing;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace Analogy.LogViewer.Intuitive.Serilog
{
    /// <summary>
    /// Reads files produced by <em>Serilog.Formatting.Compact.CompactJsonFormatter</em>. Events
    /// are expected to be encoded as newline-separated JSON documents.
    /// </summary>
    public class LogEventReader : IDisposable
    {
        private static readonly MessageTemplateParser Parser = new MessageTemplateParser();
        private readonly TextReader text;
        private readonly IMessageFields messageFields;
        private int lineNumber;
        public LogEventReader(TextReader text, IMessageFields messageFields, object? serializer = null)
        {
            _ = serializer;
            this.messageFields = messageFields;
            this.text = text ?? throw new ArgumentNullException(nameof(text));
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            text.Dispose();
        }

        /// <summary>
        /// Read a line from the input. Blank lines are skipped.
        /// </summary>
        /// <returns>True if an event could be read; false if the end-of-file was encountered.</returns>
        /// <exception cref="InvalidDataException">The data format is invalid.</exception>
        public bool TryRead(out ParsingResult result)
        {
            var line = text.ReadLine();
            lineNumber++;
            while (string.IsNullOrWhiteSpace(line))
            {
                if (line is null)
                {
                    result = new ParsingResult(logEvent: null, string.Empty);
                    return false;
                }
                line = text.ReadLine();
                lineNumber++;
            }

            using var document = JsonDocument.Parse(line);
            var fields = document.RootElement;
            if (fields.ValueKind is not JsonValueKind.Object)
            {
                throw new InvalidDataException(string.Format(CultureInfo.InvariantCulture, "The data on line {0} is not a complete JSON object.", lineNumber));
            }

            result = new ParsingResult(ReadFromJsonElement(lineNumber, fields, messageFields), line);
            return true;
        }

        /// <summary>
        /// Read a single log event from a JSON-encoded document.
        /// </summary>
        /// <param name="document">The event in compact-JSON.</param>
        /// <param name="serializer">If specified, a JSON serializer used when converting event documents.</param>
        /// <returns>The log event.</returns>
        public LogEvent ReadFromString(string document, object? serializer = null)
        {
            _ = serializer;
            if (document is null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            using var jsonDocument = JsonDocument.Parse(document);
            return ReadFromJsonElement(jsonDocument.RootElement, messageFields);
        }

        /// <summary>
        /// Read a single log event from an already-deserialized JSON object.
        /// </summary>
        /// <param name="jObject">The deserialized compact-JSON event.</param>
        /// <returns>The log event.</returns>
        public static LogEvent ReadFromJsonElement(JsonElement jObject, IMessageFields messageFields)
        {
            if (jObject.ValueKind is JsonValueKind.Undefined)
            {
                throw new ArgumentNullException(nameof(jObject));
            }

            return ReadFromJsonElement(1, jObject, messageFields);
        }

        private static LogEvent ReadFromJsonElement(int lineNumber, JsonElement jObject, IMessageFields messageFields)
        {
            if (jObject.ValueKind is not JsonValueKind.Object)
            {
                throw new InvalidDataException(string.Format(CultureInfo.InvariantCulture, "The data on line {0} is not a complete JSON object.", lineNumber));
            }

            var timestamp = GetRequiredTimestampField(lineNumber, jObject, messageFields.Timestamp);

            string? messageTemplate;
            if (TryGetOptionalField(lineNumber, jObject, messageFields.MessageTemplate, out var mt))
            {
                messageTemplate = mt;
            }
            else if (TryGetOptionalField(lineNumber, jObject, messageFields.Message, out var m))
            {
                messageTemplate = MessageTemplateSyntax.Escape(m);
            }
            else
            {
                messageTemplate = null;
            }

            var level = LogEventLevel.Information;
            if (TryGetOptionalField(lineNumber, jObject, messageFields.Level, out string l))
            {
                level = (LogEventLevel)Enum.Parse(typeof(LogEventLevel), l);
            }

            Exception? exception = null;
            if (TryGetOptionalField(lineNumber, jObject, messageFields.Exception, out string ex))
            {
                exception = TryPopulateException(ex, jObject);
            }

            var parsedTemplate = messageTemplate is null ? new MessageTemplate(Enumerable.Empty<MessageTemplateToken>())
                : Parser.Parse(messageTemplate);

            var renderings = Enumerable.Empty<Rendering>();
            if (jObject.TryGetProperty(messageFields.Renderings, out var renderingsElement))
            {
                if (renderingsElement.ValueKind is not JsonValueKind.Array)
                {
                    throw new InvalidDataException(string.Format(CultureInfo.InvariantCulture, "The `{0}` value on line {1} is not an array as expected.", messageFields.Renderings, lineNumber));
                }

                renderings = parsedTemplate.Tokens
                    .OfType<PropertyToken>()
                    .Where(t => t.Format is not null)
                    .Zip(renderingsElement.EnumerateArray(), (t, rd) => new Rendering(t.PropertyName, t.Format, rd.ValueKind is JsonValueKind.String ? rd.GetString() : rd.GetRawText()))
                    .ToArray();
            }

            List<LogEventProperty> properties;
            if (jObject.TryGetProperty("Properties", out var props) && props.ValueKind is JsonValueKind.Object)
            {
                properties = props.EnumerateObject()
                    .Where(f => !messageFields.All.Contains(f.Name, StringComparer.OrdinalIgnoreCase))
                    .Select(f =>
                    {
                        var name = messageFields.Unescape(f.Name);
                        var renderingsByFormat = renderings.Where(rd => rd.Name.Equals(name)).ToList();
                        return PropertyFactory.CreateProperty(name, f.Value, renderingsByFormat);
                    })
                    .ToList();
            }
            else
            {
                properties = jObject
                    .EnumerateObject()
                    .Where(f => !messageFields.All.Contains(f.Name, StringComparer.OrdinalIgnoreCase))
                    .Select(f =>
                    {
                        var name = messageFields.Unescape(f.Name);
                        var renderingsByFormat = renderings.Where(rd => rd.Name.Equals(name)).ToList();
                        return PropertyFactory.CreateProperty(name, f.Value, renderingsByFormat);
                    })
                    .ToList();
            }
            if (TryGetOptionalField(lineNumber, jObject, messageFields.EventId, out var eventId))
            {
                properties.Add(new LogEventProperty("@i", new ScalarValue(eventId)));
            }
            properties.Add(new LogEventProperty("Raw Data", new ScalarValue(jObject.GetRawText())));
            return new LogEvent(timestamp, level, exception, parsedTemplate, properties);
        }

        private static Exception TryPopulateException(string header, JsonElement data)
        {
            if (data.TryGetProperty("ExceptionDetail", out var info) && info.ValueKind is JsonValueKind.Object)
            {
                var message = info.TryGetProperty("Message", out var messageProperty) && messageProperty.ValueKind is JsonValueKind.String ? messageProperty.GetString() : null;
                var hResult = info.TryGetProperty("HResult", out var hResultProperty) && hResultProperty.ValueKind is JsonValueKind.Number && hResultProperty.TryGetInt32(out var parsedHResult) ? parsedHResult : -1;
                var ex = new ExternalException(string.Join(" ", new[] { header, message }.Where(value => !string.IsNullOrEmpty(value))), hResult)
                {
                    Source = info.TryGetProperty("Source", out var sourceProperty) && sourceProperty.ValueKind is JsonValueKind.String ? sourceProperty.GetString() : null,
                };
                return ex;
            }
            return new TextException(header);
        }

        private static bool TryGetOptionalField(int lineNumber, JsonElement data, string field, out string value)
        {
            if (!data.TryGetProperty(field, out var token) || token.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
            {
                value = null;
                return false;
            }

            if (token.ValueKind is not JsonValueKind.String)
            {
                throw new InvalidDataException(string.Format(CultureInfo.InvariantCulture, "The value of `{0}` on line {1} is not in a supported format.", field, lineNumber));
            }
            value = token.GetString();
            return true;
        }

        private static DateTimeOffset GetRequiredTimestampField(int lineNumber, JsonElement data, string field)
        {
            if (!data.TryGetProperty(field, out var token) || token.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
            {
                throw new InvalidDataException(string.Format(CultureInfo.InvariantCulture, "The data on line {0} does not include the required `{1}` field.", lineNumber, field));
            }

            if (token.ValueKind is not JsonValueKind.String)
            {
                throw new InvalidDataException(string.Format(CultureInfo.InvariantCulture, "The value of `{0}` on line {1} is not in a supported format.", field, lineNumber));
            }
#pragma warning disable MA0011
            return DateTimeOffset.Parse(token.GetString(), CultureInfo.InvariantCulture);
#pragma warning restore MA0011
        }
    }
}