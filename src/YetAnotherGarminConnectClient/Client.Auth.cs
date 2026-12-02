using Flurl;
using Flurl.Http;
using System.Net;
using System.Text;
using System.Text.Json;
using YetAnotherGarminConnectClient.Dto;

namespace YetAnotherGarminConnectClient
{
    // Login flow of the Garmin Connect iOS app, ported from python-garminconnect 0.3.21
    // (https://github.com/cyberjunky/python-garminconnect, MIT):
    //   1. GET the mobile sign-in page (sets the SSO and Cloudflare cookies).
    //   2. POST the credentials to /mobile/api/login -> CAS service ticket (or MFA_REQUIRED).
    //   3. Exchange the ticket at diauth for a DI OAuth2 token + refresh token.
    // The old flow (sso/embed -> oauth/preauthorized OAuth1 -> OAuth2) is answered with 429 from
    // data-center IPs since 2026.
    internal partial class Client : IClient
    {
        public async Task<GarminAuthenciationResult> Authenticate(string email, string password)
        {
            var result = new GarminAuthenciationResult();
            _cookieJar = new CookieJar();
            _authStatus = AuthStatus.PreInitCookies;

            try
            {
                var signIn = await URLs.MOBILE_SIGNIN_URL(_domain)
                    .SetQueryParams(MobileSignInParams())
                    .WithHeader("User-Agent", MagicStrings.IOS_LOGIN_USER_AGENT)
                    .WithHeader("Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8")
                    .WithHeader("Accept-Language", "en-US,en;q=0.9")
                    .WithCookies(_cookieJar)
                    .AllowAnyHttpStatus()
                    .GetAsync();

                if (signIn.StatusCode is 429 or 427)
                {
                    _authStatus = AuthStatus.AuthBlockedByCloudFlare;
                    throw new GarminClientException(_authStatus, $"Mobile sign-in page returned {signIn.StatusCode} (Too Many Requests).");
                }
                if (signIn.StatusCode >= 400)
                {
                    _authStatus = AuthStatus.InitCookiesError;
                    throw new GarminClientException(_authStatus, $"Mobile sign-in page returned HTTP {signIn.StatusCode}.");
                }
            }
            catch (FlurlHttpException ex)
            {
                _authStatus = AuthStatus.InitCookiesError;
                _logger.Error(ex, "Failed to load the mobile sign-in page.");
                throw new GarminClientException(_authStatus, ex.Message, ex);
            }
            _authStatus = AuthStatus.InitCookiesSuccessful;

            // Garmin answers 429 to a credential POST that follows the page load too quickly.
            await Task.Delay(Random.Shared.Next(2000, 5001));

            var login = await PostMobileJsonAsync(URLs.MOBILE_LOGIN_URL(_domain), new
            {
                username = email,
                password = password,
                rememberMe = true,
                captchaToken = "",
            });
            var outcome = ParseSsoResponse(login.statusCode, login.body);

            switch (outcome.Kind)
            {
                case SsoOutcomeKind.Success:
                    _authStatus = AuthStatus.InitialAuthSuccessful;
                    await ExchangeServiceTicketAsync(outcome.Value);
                    result.IsSuccess = true;
                    return result;

                case SsoOutcomeKind.MfaRequired:
                    _mfaMethod = outcome.Value;
                    _authStatus = AuthStatus.MFARedirected;
                    result.MFACodeRequested = true;
                    return result;

                case SsoOutcomeKind.InvalidCredentials:
                    _authStatus = AuthStatus.AuthenticationFailedCheckCredencials;
                    break;

                case SsoOutcomeKind.RateLimited:
                    _authStatus = AuthStatus.AuthBlockedByCloudFlare;
                    break;

                default:
                    _authStatus = AuthStatus.AuthenticationFailed;
                    break;
            }

            var message = $"Mobile login failed: {outcome.Value}";
            _logger.Error(message);
            throw new GarminClientException(_authStatus, message);
        }

        public async Task<GarminAuthenciationResult> CompleteMFAAuthAsync(string mfaCode)
        {
            if (_authStatus != AuthStatus.MFARedirected)
            {
                var message = "Not Redirected to MFA";
                _logger.Error(message);
                throw new GarminClientException(_authStatus, message);
            }

            var response = await PostMobileJsonAsync(URLs.MOBILE_MFA_URL(_domain), new
            {
                mfaMethod = _mfaMethod,
                mfaVerificationCode = mfaCode,
                rememberMyBrowser = true,
                reconsentList = Array.Empty<string>(),
                mfaSetup = false,
            });
            var outcome = ParseSsoResponse(response.statusCode, response.body);

            if (outcome.Kind == SsoOutcomeKind.Success)
            {
                _authStatus = AuthStatus.InitialAuthSuccessful;
                await ExchangeServiceTicketAsync(outcome.Value);
                return new GarminAuthenciationResult { IsSuccess = true };
            }

            _authStatus = outcome.Kind == SsoOutcomeKind.RateLimited
                ? AuthStatus.MFAAuthBlockedByCloudFlare
                : AuthStatus.InvalidMFACode;
            var error = $"MFA verification failed: {outcome.Value}";
            _logger.Error(error);
            throw new GarminClientException(_authStatus, error);
        }

        /// <summary>
        /// Gets a new DI OAuth2 token from a saved refresh token, without logging in again.
        /// </summary>
        public async Task RefreshOAuth2Token(string refreshToken, string diClientId)
        {
            var response = await PostDiTokenAsync(diClientId, "application/json", new Dictionary<string, string>
            {
                ["grant_type"] = "refresh_token",
                ["client_id"] = diClientId,
                ["refresh_token"] = refreshToken,
            });

            if (response.statusCode is >= 200 and < 300 && TryParseToken(response.body, out var token))
            {
                SetOAuth2Token(token, diClientId);
                _authStatus = AuthStatus.Authenticated;
                return;
            }

            _authStatus = AuthStatus.DiTokenRefreshFailed;
            _logger.Error($"DI token refresh failed: HTTP {response.statusCode}");
        }

        private async Task ExchangeServiceTicketAsync(string ticket)
        {
            foreach (var clientId in MagicStrings.DI_CLIENT_IDS)
            {
                var response = await PostDiTokenAsync(clientId, "application/json,text/html;q=0.9,*/*;q=0.8", new Dictionary<string, string>
                {
                    ["client_id"] = clientId,
                    ["service_ticket"] = ticket,
                    ["grant_type"] = MagicStrings.DI_GRANT_TYPE,
                    ["service_url"] = URLs.IOS_SERVICE_URL(_domain),
                });

                if (response.statusCode == (int)HttpStatusCode.TooManyRequests)
                {
                    _authStatus = AuthStatus.DiTokenExchangeFailed;
                    var message = "DI token exchange returned 429 (Too Many Requests).";
                    _logger.Error(message);
                    throw new GarminClientException(_authStatus, message);
                }

                if (response.statusCode is >= 200 and < 300 && TryParseToken(response.body, out var token))
                {
                    SetOAuth2Token(token, ClientIdFromJwt(token.Access_Token) ?? clientId);
                    _authStatus = AuthStatus.Authenticated;
                    return;
                }

                _logger.Debug($"DI token exchange failed for {clientId}: HTTP {response.statusCode}");
            }

            _authStatus = AuthStatus.DiTokenExchangeFailed;
            var error = "DI token exchange failed for all client IDs.";
            _logger.Error(error);
            throw new GarminClientException(_authStatus, error);
        }

        private void SetOAuth2Token(OAuth2Token token, string diClientId)
        {
            OAuth2Token = token;
            _oAuth2TokenValidUntil = token.Expires_In > 0
                ? DateTime.UtcNow.AddSeconds(token.Expires_In)
                : ExpiryFromJwt(token.Access_Token) ?? DateTime.UtcNow;
            // Garmin may rotate the refresh token; keep the previous one when it does not.
            if (!string.IsNullOrEmpty(token.Refresh_Token))
            {
                _diRefreshToken = token.Refresh_Token;
            }
            _diClientId = diClientId;
        }

        private object MobileSignInParams() => new
        {
            clientId = MagicStrings.IOS_SSO_CLIENT_ID,
            service = URLs.IOS_SERVICE_URL(_domain),
        };

        private async Task<(int statusCode, string body)> PostMobileJsonAsync(string url, object body)
        {
            var referer = new Flurl.Url(URLs.MOBILE_SIGNIN_URL(_domain)).SetQueryParams(MobileSignInParams()).ToString();
            try
            {
                var response = await url
                    .SetQueryParams(new
                    {
                        clientId = MagicStrings.IOS_SSO_CLIENT_ID,
                        locale = "en-US",
                        service = URLs.IOS_SERVICE_URL(_domain),
                    })
                    .WithHeader("User-Agent", MagicStrings.IOS_LOGIN_USER_AGENT)
                    .WithHeader("Accept", "application/json, text/plain, */*")
                    .WithHeader("Accept-Language", "en-US,en;q=0.9")
                    .WithHeader("Origin", URLs.ORIGIN(_domain))
                    .WithHeader("Referer", referer)
                    .WithCookies(_cookieJar)
                    .AllowAnyHttpStatus()
                    .PostJsonAsync(body);

                return (response.StatusCode, await response.GetStringAsync());
            }
            catch (FlurlHttpException ex)
            {
                _authStatus = AuthStatus.AuthenticationFailed;
                _logger.Error(ex, $"Request to {new Flurl.Url(url).Path} failed.");
                throw new GarminClientException(_authStatus, ex.Message, ex);
            }
        }

        private async Task<(int statusCode, string body)> PostDiTokenAsync(string clientId, string accept, Dictionary<string, string> data)
        {
            try
            {
                var response = await URLs.DI_TOKEN_URL(_domain)
                    .WithHeaders(MagicStrings.NativeApiHeaders())
                    .WithHeader("Authorization", "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes($"{clientId}:")))
                    .WithHeader("Accept", accept)
                    .WithHeader("Cache-Control", "no-cache")
                    .AllowAnyHttpStatus()
                    .PostUrlEncodedAsync(data);

                return (response.StatusCode, await response.GetStringAsync());
            }
            catch (FlurlHttpException ex)
            {
                _logger.Error(ex, "Request to the DI token endpoint failed.");
                return (0, string.Empty);
            }
        }

        internal enum SsoOutcomeKind { Success, MfaRequired, InvalidCredentials, RateLimited, Failed }

        /// <summary>
        /// Reads the JSON answer of /mobile/api/login and /mobile/api/mfa/verifyCode.
        /// Value: the service ticket on Success, the MFA method on MfaRequired, a description otherwise.
        /// </summary>
        internal static (SsoOutcomeKind Kind, string Value) ParseSsoResponse(int statusCode, string body)
        {
            if (statusCode is 429 or 427)
            {
                return (SsoOutcomeKind.RateLimited, $"HTTP {statusCode} (Too Many Requests)");
            }

            JsonElement root;
            try
            {
                root = JsonDocument.Parse(body).RootElement;
            }
            catch (JsonException)
            {
                // Cloudflare challenges come back as HTML.
                return (SsoOutcomeKind.Failed, $"HTTP {statusCode}, non-JSON answer");
            }

            if (root.TryGetProperty("error", out var err) && err.ValueKind == JsonValueKind.Object
                && err.TryGetProperty("status-code", out var code) && code.ToString() == "429")
            {
                return (SsoOutcomeKind.RateLimited, "429 (Too Many Requests) in JSON body");
            }

            var type = root.TryGetProperty("responseStatus", out var status) && status.ValueKind == JsonValueKind.Object
                && status.TryGetProperty("type", out var t) ? t.GetString() : null;

            switch (type)
            {
                case "SUCCESSFUL" when root.TryGetProperty("serviceTicketId", out var ticket) && !string.IsNullOrEmpty(ticket.GetString()):
                    return (SsoOutcomeKind.Success, ticket.GetString()!);
                case "MFA_REQUIRED":
                    var method = root.TryGetProperty("customerMfaInfo", out var info) && info.ValueKind == JsonValueKind.Object
                        && info.TryGetProperty("mfaLastMethodUsed", out var m) ? m.GetString() : null;
                    return (SsoOutcomeKind.MfaRequired, string.IsNullOrEmpty(method) ? "email" : method);
                case "INVALID_USERNAME_PASSWORD":
                    return (SsoOutcomeKind.InvalidCredentials, "invalid username or password");
                default:
                    return (SsoOutcomeKind.Failed, $"HTTP {statusCode}, responseStatus={type ?? "unknown"}");
            }
        }

        internal static bool TryParseToken(string body, out OAuth2Token token)
        {
            token = null!;
            try
            {
                var parsed = JsonSerializer.Deserialize<OAuth2Token>(body);
                if (parsed == null || string.IsNullOrEmpty(parsed.Access_Token))
                {
                    return false;
                }
                token = parsed;
                return true;
            }
            catch (JsonException)
            {
                return false;
            }
        }

        internal static string? ClientIdFromJwt(string jwt)
            => JwtPayload(jwt) is { } p && p.TryGetProperty("client_id", out var c) && c.ValueKind == JsonValueKind.String
                ? c.GetString()
                : null;

        internal static DateTime? ExpiryFromJwt(string jwt)
            => JwtPayload(jwt) is { } p && p.TryGetProperty("exp", out var e) && e.TryGetInt64(out var exp)
                ? DateTimeOffset.FromUnixTimeSeconds(exp).UtcDateTime
                : null;

        private static JsonElement? JwtPayload(string jwt)
        {
            var parts = jwt?.Split('.');
            if (parts == null || parts.Length < 2)
            {
                return null;
            }
            try
            {
                var payload = parts[1].Replace('-', '+').Replace('_', '/');
                payload = payload.PadRight(payload.Length + (4 - payload.Length % 4) % 4, '=');
                return JsonDocument.Parse(Convert.FromBase64String(payload)).RootElement;
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}
