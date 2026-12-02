using NUnit.Framework;
using System.Text.Json;
using YetAnotherGarminConnectClient.Dto.Garmin;

namespace YetAnotherGarminConnectClient.Tests
{
    // Offline tests: the upload answer must be read even when Garmin leaves numeric fields empty.
    public class UploadResponseParsingTests
    {
        private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

        [Test]
        public void ReadsANumericUploadId()
        {
            var response = JsonSerializer.Deserialize<UploadResponse>(
                "{\"detailedImportResult\":{\"uploadId\":123456789012,\"owner\":42,\"fileSize\":100,\"processingTime\":7,\"successes\":[],\"failures\":[]}}", Options);

            Assert.That(response!.DetailedImportResult!.uploadId, Is.EqualTo(123456789012));
            Assert.That(response.DetailedImportResult.owner, Is.EqualTo(42));
        }

        [Test]
        public void ToleratesEmptyAndNullNumbers()
        {
            var response = JsonSerializer.Deserialize<UploadResponse>(
                "{\"detailedImportResult\":{\"uploadId\":\"\",\"uploadUuid\":{\"uuid\":\"u\"},\"owner\":null,\"fileSize\":\"0\",\"processingTime\":{},\"successes\":[],\"failures\":[]}}", Options);

            var result = response!.DetailedImportResult!;
            Assert.That(result.uploadId, Is.Null);
            Assert.That(result.owner, Is.Null);
            Assert.That(result.fileSize, Is.EqualTo(0));
            Assert.That(result.processingTime, Is.Null);
            Assert.That(result.uploadUuid.uuid, Is.EqualTo("u"));
        }

        [Test]
        public void ToleratesMissingLists()
        {
            var response = JsonSerializer.Deserialize<UploadResponse>("{\"detailedImportResult\":{\"uploadId\":1}}", Options);

            Assert.That(response!.DetailedImportResult!.failures, Is.Null);
        }
    }
}
