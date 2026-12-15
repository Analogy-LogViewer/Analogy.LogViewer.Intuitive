#pragma warning disable CS8603 // Possible null reference return.
using Analogy.Interfaces;
using Analogy.Interfaces.DataTypes;
using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Formatters.Binary;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Analogy.LogViewer.Intuitive
{
    public static class Utils
    {
        public static void SerializeToJsonFile<T>(T item, string filename)
        {
            var directoryName = Path.GetDirectoryName(filename);
            try
            {
                if (!string.IsNullOrEmpty(directoryName) && !Directory.Exists(directoryName))
                {
                    Directory.CreateDirectory(directoryName);
                }

                string data = Serialize(item);
                File.WriteAllText(filename, data);
            }
            catch (SerializationException ex)
            {
                throw new Exception("GeneralDataUtils: Error in SerializeToBinaryFile", ex);
            }
        }
        public static T DeSerializeJsonFile<T>(string filename) where T : class, new()
        {
            if (File.Exists(filename))
            {
                try
                {
                    string? data = File.ReadAllText(filename);
                    return Deserialize<T>(data);
                }
                catch (Exception)
                {
                    return default;
                }
            }
            return default;
        }
        public static string GetFileNameAsDataSource(string fileName)
        {
            string file = Path.GetFileName(fileName);
            return fileName.Equals(file) ? fileName : $"{file} ({fileName})";
        }
        public abstract class Saver
        {
            public static void ExportToJson(DataTable data, string filename)
            {
                List<AnalogyLogMessage> messages = new List<AnalogyLogMessage>();
                foreach (DataRow dtr in data.Rows)
                {
                    AnalogyLogMessage log = (AnalogyLogMessage)dtr["Object"];
                    messages.Add(log);
                }

                string json = JsonSerializer.Serialize(messages, IntuitiveJsonSerializerContext.Default.AnalogyLogMessageList);
                File.WriteAllText(filename, json);
            }
            public static void ExportToJson(List<AnalogyLogMessage> messages, string filename)
            {
                string json = JsonSerializer.Serialize(messages, IntuitiveJsonSerializerContext.Default.AnalogyLogMessageList);
                File.WriteAllText(filename, json);
            }

            public static void ExportToCsv(List<AnalogyLogMessage> messages, string fileName)
            {
                string text = string.Join(Environment.NewLine, messages.Select(GetCsvFromMessage).ToArray());
                File.WriteAllText(fileName, text);
            }

            private static string GetCsvFromMessage(AnalogyLogMessage m) => string.Format(CultureInfo.InvariantCulture, "ID:{0};Text:{1};Source:{2};Level:{3};Class:{4};Module:{5};Method:{6};FileName:{7};LineNumber:{8};ProcessID:{9};User:{10}", m.Id, m.Text, m.Source, m.Level, m.Class, m.Module, m.MethodName, m.FileName, m.LineNumber, m.ProcessId, m.User);
        }

        private static string Serialize<T>(T item)
        {
            return item switch
            {
                null => "null",
                UserSettings settings => JsonSerializer.Serialize(settings, IntuitiveJsonSerializerContext.Default.UserSettings),
                List<AnalogyLogMessage> messages => JsonSerializer.Serialize(messages, IntuitiveJsonSerializerContext.Default.AnalogyLogMessageList),
                _ => throw new NotSupportedException($"JSON serialization is not configured for {typeof(T).FullName}."),
            };
        }

        private static T Deserialize<T>(string data) where T : class, new()
        {
            if (typeof(T) == typeof(UserSettings))
            {
                return JsonSerializer.Deserialize(data, IntuitiveJsonSerializerContext.Default.UserSettings) as T;
            }

            throw new NotSupportedException($"JSON deserialization is not configured for {typeof(T).FullName}.");
        }
    }

    [JsonSourceGenerationOptions(WriteIndented = false)]
    [JsonSerializable(typeof(UserSettings))]
    [JsonSerializable(typeof(List<AnalogyLogMessage>), TypeInfoPropertyName = "AnalogyLogMessageList")]
    internal partial class IntuitiveJsonSerializerContext : JsonSerializerContext
    {
    }
}