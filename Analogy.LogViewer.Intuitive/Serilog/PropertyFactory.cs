#pragma warning disable CS8604 // Possible null reference argument.
using Serilog.Events;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace Analogy.LogViewer.Intuitive.Serilog
{
    internal static class PropertyFactory
    {
        private const string TypeTagPropertyName = "$type";

        public static LogEventProperty CreateProperty(string name, JsonElement value, List<Rendering>? renderings)
        {
            return new LogEventProperty(name, CreatePropertyValue(value, renderings));
        }

        private static LogEventPropertyValue CreatePropertyValue(JsonElement value, List<Rendering>? renderings)
        {
            if (value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
            {
                return new ScalarValue(value: null);
            }

            if (value.ValueKind is JsonValueKind.Object)
            {
                string? typeTag = null;
                if (value.TryGetProperty(TypeTagPropertyName, out var typeTagProperty) && typeTagProperty.ValueKind is JsonValueKind.String)
                {
                    typeTag = typeTagProperty.GetString();
                }

                return new StructureValue(
#pragma warning disable MA0006
                    value.EnumerateObject().Where(property => property.Name != TypeTagPropertyName).Select(property => CreateProperty(property.Name, property.Value, renderings: null)),
#pragma warning restore MA0006
                    typeTag);
            }

            if (value.ValueKind is JsonValueKind.Array)
            {
                return new SequenceValue(value.EnumerateArray().Select(item => CreatePropertyValue(item, renderings: null)));
            }

            var raw = GetScalarValue(value);
            return renderings is not null && renderings.Count is not 0 ?
                new RenderableScalarValue(raw, renderings) :
                new ScalarValue(raw);
        }

        private static object? GetScalarValue(JsonElement value)
        {
            return value.ValueKind switch
            {
                JsonValueKind.String => value.GetString(),
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                JsonValueKind.Number when value.TryGetInt32(out var int32Value) => int32Value,
                JsonValueKind.Number when value.TryGetInt64(out var int64Value) => int64Value,
                JsonValueKind.Number when value.TryGetUInt64(out var uint64Value) => uint64Value,
                JsonValueKind.Number when value.TryGetDecimal(out var decimalValue) => decimalValue,
                JsonValueKind.Number => value.GetDouble(),
                _ => value.GetRawText(),
            };
        }
    }
}