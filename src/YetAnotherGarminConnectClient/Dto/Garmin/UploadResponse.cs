using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace YetAnotherGarminConnectClient.Dto.Garmin
{
    public class UploadResponse
    {
        [JsonPropertyName("detailedImportResult")]
        public DetailedImportResult? DetailedImportResult { get; set; }
    }

    public class DetailedImportResult
    {
        // Garmin may send these empty ("") or null, e.g. while the upload is still being processed.
        [JsonConverter(typeof(LenientInt64Converter))]
        public long? uploadId { get; set; }
        public UploadUuid uploadUuid { get; set; }
        [JsonConverter(typeof(LenientInt64Converter))]
        public long? owner { get; set; }
        [JsonConverter(typeof(LenientInt64Converter))]
        public long? fileSize { get; set; }
        [JsonConverter(typeof(LenientInt64Converter))]
        public long? processingTime { get; set; }
        public string creationDate { get; set; }
        public object ipAddress { get; set; }
        public string fileName { get; set; }
        public object report { get; set; }
        public List<Success> successes { get; set; }
        public List<Failure> failures { get; set; }
    }

    public class Success
    {
        [JsonPropertyName("externalId")]
        public object ExternalId { get; set; }
        [JsonPropertyName("internalId")]
        public object InternalId { get; set; }
        [JsonPropertyName("messages")]
        public List<Messages>? Messages { get; set; }
    }

    public class Failure
    {
        [JsonPropertyName("externalId")]
        public object ExternalId { get; set; }
        [JsonPropertyName("internalId")]
        public object InternalId { get; set; }
        [JsonPropertyName("messages")]
        public List<Messages>? Messages { get; set; }
    }

    public class Messages
    {
        [JsonPropertyName("code")]
        public int? Code { get; set; }
        [JsonPropertyName("content")]
        public string? Content { get; set; }
    }
    public class UploadUuid
    {
        public string uuid { get; set; }
    }

    // Reads a number, a numeric string, or anything else ("", null, objects) as null instead of failing.
    public class LenientInt64Converter : JsonConverter<long?>
    {
        public override bool HandleNull => true;

        public override long? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            switch (reader.TokenType)
            {
                case JsonTokenType.Number:
                    return reader.TryGetInt64(out var number) ? number : null;
                case JsonTokenType.String:
                    return long.TryParse(reader.GetString(), out var parsed) ? parsed : null;
                default:
                    reader.Skip();
                    return null;
            }
        }

        public override void Write(Utf8JsonWriter writer, long? value, JsonSerializerOptions options)
        {
            if (value.HasValue) writer.WriteNumberValue(value.Value); else writer.WriteNullValue();
        }
    }
}
