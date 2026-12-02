using NUnit.Framework;
using System.Text;

namespace YetAnotherGarminConnectClient.Tests
{
    // Offline tests: they only parse sample answers, nothing is sent to Garmin.
    public class MobileAuthParsingTests
    {
        [Test]
        public void SuccessfulLoginReturnsTheServiceTicket()
        {
            var (kind, value) = Client.ParseSsoResponse(200,
                "{\"responseStatus\":{\"type\":\"SUCCESSFUL\"},\"serviceTicketId\":\"ST-123-abc-cas\"}");

            Assert.That(kind, Is.EqualTo(Client.SsoOutcomeKind.Success));
            Assert.That(value, Is.EqualTo("ST-123-abc-cas"));
        }

        [Test]
        public void SuccessfulLoginWithoutTicketIsAFailure()
        {
            var (kind, _) = Client.ParseSsoResponse(200, "{\"responseStatus\":{\"type\":\"SUCCESSFUL\"}}");

            Assert.That(kind, Is.EqualTo(Client.SsoOutcomeKind.Failed));
        }

        [Test]
        public void MfaRequiredReturnsTheLastMethodUsed()
        {
            var (kind, value) = Client.ParseSsoResponse(200,
                "{\"responseStatus\":{\"type\":\"MFA_REQUIRED\"},\"customerMfaInfo\":{\"mfaLastMethodUsed\":\"sms\"}}");

            Assert.That(kind, Is.EqualTo(Client.SsoOutcomeKind.MfaRequired));
            Assert.That(value, Is.EqualTo("sms"));
        }

        [Test]
        public void MfaRequiredDefaultsToEmail()
        {
            var (_, value) = Client.ParseSsoResponse(200, "{\"responseStatus\":{\"type\":\"MFA_REQUIRED\"}}");

            Assert.That(value, Is.EqualTo("email"));
        }

        [Test]
        public void InvalidCredentials()
        {
            var (kind, _) = Client.ParseSsoResponse(200, "{\"responseStatus\":{\"type\":\"INVALID_USERNAME_PASSWORD\"}}");

            Assert.That(kind, Is.EqualTo(Client.SsoOutcomeKind.InvalidCredentials));
        }

        [TestCase(429)]
        [TestCase(427)]
        public void RateLimitedByStatusCode(int status)
        {
            var (kind, value) = Client.ParseSsoResponse(status, "");

            Assert.That(kind, Is.EqualTo(Client.SsoOutcomeKind.RateLimited));
            Assert.That(value, Does.Contain("Too Many Requests"));
        }

        [Test]
        public void RateLimitedInJsonBody()
        {
            var (kind, _) = Client.ParseSsoResponse(200, "{\"error\":{\"status-code\":\"429\"}}");

            Assert.That(kind, Is.EqualTo(Client.SsoOutcomeKind.RateLimited));
        }

        [Test]
        public void HtmlChallengeIsAFailure()
        {
            var (kind, value) = Client.ParseSsoResponse(403, "<html>Just a moment...</html>");

            Assert.That(kind, Is.EqualTo(Client.SsoOutcomeKind.Failed));
            Assert.That(value, Does.Contain("HTTP 403"));
        }

        [Test]
        public void ParsesTheDiToken()
        {
            Assert.That(Client.TryParseToken(
                "{\"access_token\":\"a.b.c\",\"refresh_token\":\"r\",\"expires_in\":3600,\"token_type\":\"bearer\"}", out var token), Is.True);
            Assert.That(token.Access_Token, Is.EqualTo("a.b.c"));
            Assert.That(token.Refresh_Token, Is.EqualTo("r"));
            Assert.That(token.Expires_In, Is.EqualTo(3600));
        }

        [TestCase("{}")]
        [TestCase("not json")]
        public void RejectsAnswersWithoutAccessToken(string body)
        {
            Assert.That(Client.TryParseToken(body, out _), Is.False);
        }

        [Test]
        public void ReadsClientIdAndExpiryFromTheJwt()
        {
            var jwt = FakeJwt("{\"client_id\":\"GARMIN_CONNECT_MOBILE_ANDROID_DI_2025Q2\",\"exp\":1893456000}");

            Assert.That(Client.ClientIdFromJwt(jwt), Is.EqualTo("GARMIN_CONNECT_MOBILE_ANDROID_DI_2025Q2"));
            Assert.That(Client.ExpiryFromJwt(jwt), Is.EqualTo(new DateTime(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc)));
        }

        [TestCase("")]
        [TestCase("not-a-jwt")]
        [TestCase("a.%%%.c")]
        public void InvalidJwtGivesNothing(string jwt)
        {
            Assert.That(Client.ClientIdFromJwt(jwt), Is.Null);
            Assert.That(Client.ExpiryFromJwt(jwt), Is.Null);
        }

        private static string FakeJwt(string payload)
        {
            static string B64Url(string s) => Convert.ToBase64String(Encoding.UTF8.GetBytes(s)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            return $"{B64Url("{\"alg\":\"none\"}")}.{B64Url(payload)}.sig";
        }
    }
}
