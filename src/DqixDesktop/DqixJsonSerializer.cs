using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Dqix.Data
{
    /// <summary>
    /// Replaces System.Web.Script.Serialization.JavaScriptSerializer with System.Text.Json.
    /// Same surface the sources use: Serialize, Deserialize&lt;T&gt;, DeserializeObject, MaxJsonLength.
    /// Kept compatible on two points that matter for byte output: public fields are included, and
    /// DateTime values still travel as "/Date(&lt;milliseconds since 1970 UTC&gt;)/".
    /// </summary>
    public sealed class DqixJsonSerializer
    {
        public int MaxJsonLength { get; set; }
        public int RecursionLimit { get; set; }

        static readonly JsonSerializerOptions WriteOptions = CreateOptions(false, 100);
        static readonly Dictionary<int, JsonSerializerOptions> ReadOptionSets = new Dictionary<int, JsonSerializerOptions>();

        // RecursionLimit kept its old meaning: a payload deeper than the caller's limit is refused.
        JsonSerializerOptions ReadOptionsFor()
        {
            int depth = RecursionLimit >= 1 ? RecursionLimit : 100;
            lock (ReadOptionSets)
            {
                JsonSerializerOptions options;
                if (!ReadOptionSets.TryGetValue(depth, out options))
                {
                    options = CreateOptions(true, depth);
                    ReadOptionSets.Add(depth, options);
                }
                return options;
            }
        }

        public DqixJsonSerializer()
        {
            MaxJsonLength = 2097152;
            RecursionLimit = 100;
        }

        static JsonSerializerOptions CreateOptions(bool forReading, int maxDepth)
        {
            JsonSerializerOptions options = new JsonSerializerOptions
            {
                IncludeFields = true,
                PropertyNameCaseInsensitive = forReading,
                WriteIndented = false,
                MaxDepth = maxDepth,
                DictionaryKeyPolicy = null,
                NumberHandling = JsonNumberHandling.AllowReadingFromString
            };
            options.Converters.Add(new DqixDateConverter());
            if (forReading) options.Converters.Add(new DqixObjectConverter());
            return options;
        }

        public string Serialize(object value)
        {
            if (value == null) return "null";
            string json = JsonSerializer.Serialize(value, value.GetType(), WriteOptions);
            if (json.Length > MaxJsonLength) throw new InvalidOperationException("JSON text exceeds the configured size bound.");
            return json;
        }

        public T Deserialize<T>(string json)
        {
            Check(json);
            return JsonSerializer.Deserialize<T>(json, ReadOptionsFor());
        }

        public object Deserialize(string json, Type type)
        {
            Check(json);
            if (type == null) throw new ArgumentNullException("type");
            return JsonSerializer.Deserialize(json, type, ReadOptionsFor());
        }

        public object DeserializeObject(string json)
        {
            return DeserializeObject(json, MaxJsonLength);
        }

        /// <summary>Reads a record this build wrote itself, where the caller sets the size bound.</summary>
        public object DeserializeObject(string json, int maxLength)
        {
            if (json == null) throw new ArgumentNullException("json");
            if (json.Length > maxLength) throw new ArgumentException("JSON text exceeds the configured size bound.", "json");
            using (JsonDocument document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = RecursionLimit >= 1 ? RecursionLimit : 100 }))
                return DqixObjectConverter.Materialize(document.RootElement);
        }

        void Check(string json)
        {
            if (json == null) throw new ArgumentNullException("json");
            if (json.Length > MaxJsonLength) throw new ArgumentException("JSON text exceeds the configured size bound.", "json");
        }

        /// <summary>Materialises JSON values into the shapes JavaScriptSerializer returned.</summary>
        sealed class DqixObjectConverter : JsonConverter<object>
        {
            public override bool CanConvert(Type type) { return type == typeof(object); }

            public override object Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
            {
                using (JsonDocument document = JsonDocument.ParseValue(ref reader))
                    return Materialize(document.RootElement);
            }

            public override void Write(Utf8JsonWriter writer, object value, JsonSerializerOptions options)
            {
                if (value == null) { writer.WriteNullValue(); return; }
                JsonSerializer.Serialize(writer, value, value.GetType(), DqixJsonSerializer.WriteOptions);
            }

            internal static object Materialize(JsonElement element)
            {
                switch (element.ValueKind)
                {
                    case JsonValueKind.Object:
                        {
                            Dictionary<string, object> map = new Dictionary<string, object>(StringComparer.Ordinal);
                            foreach (JsonProperty property in element.EnumerateObject()) map[property.Name] = Materialize(property.Value);
                            return map;
                        }
                    case JsonValueKind.Array:
                        {
                            // JavaScriptSerializer returned object[]; callers cast to it, so keep that shape.
                            List<object> list = new List<object>();
                            foreach (JsonElement item in element.EnumerateArray()) list.Add(Materialize(item));
                            return list.ToArray();
                        }
                    case JsonValueKind.String:
                        return element.GetString();
                    case JsonValueKind.Number:
                        {
                            long whole;
                            if (element.TryGetInt64(out whole))
                            {
                                if (whole >= Int32.MinValue && whole <= Int32.MaxValue) return (int)whole;
                                return whole;
                            }
                            decimal precise;
                            if (element.TryGetDecimal(out precise)) return precise;
                            return element.GetDouble();
                        }
                    case JsonValueKind.True: return true;
                    case JsonValueKind.False: return false;
                    default: return null;
                }
            }
        }

        /// <summary>Keeps the .NET Framework date spelling so existing receipts read the same.</summary>
        sealed class DqixDateConverter : JsonConverter<DateTime>
        {
            const string Prefix = "\"/Date(";

            public override DateTime Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
            {
                if (reader.TokenType == JsonTokenType.Null) return default(DateTime);
                string text = reader.GetString();
                if (String.IsNullOrEmpty(text)) return default(DateTime);
                if (text.StartsWith("/Date(", StringComparison.Ordinal) && text.EndsWith(")/", StringComparison.Ordinal))
                {
                    string digits = text.Substring(6, text.Length - 8);
                    long milliseconds;
                    if (Int64.TryParse(digits, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out milliseconds))
                        return new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(milliseconds);
                }
                DateTime parsed;
                if (DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out parsed)) return parsed;
                throw new FormatException("Unrecognised date value: " + text);
            }

            public override void Write(Utf8JsonWriter writer, DateTime value, JsonSerializerOptions options)
            {
                DateTime utc = value.Kind == DateTimeKind.Utc ? value : value.ToUniversalTime();
                long milliseconds = (long)(utc - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
                writer.WriteStringValue("/Date(" + milliseconds.ToString(CultureInfo.InvariantCulture) + ")/");
            }
        }
    }
}
