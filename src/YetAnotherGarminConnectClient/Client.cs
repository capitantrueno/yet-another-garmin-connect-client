using Flurl.Http;
using NLog;
using System.Net;
using YetAnotherGarminConnectClient.Dto;
using YetAnotherGarminConnectClient.Dto.Garmin;
using YetAnotherGarminConnectClient.Dto.Garmin.Fit;

namespace YetAnotherGarminConnectClient
{
    internal partial class Client : IClient
    {
        private readonly string _domain = URLs.GARMIN_DOMAIN_GLOBAL;
        private AuthStatus _authStatus;
        private string _mfaMethod = "email";
        CookieJar _cookieJar = null;

        private ILogger _logger => NLog.LogManager.GetLogger("Client");
        public OAuth2Token OAuth2Token { get; private set; }
        public DateTime _oAuth2TokenValidUntil { get; private set; }

        // Returned to the caller as AccessToken / TokenSecret so it can skip the login next time.
        private string _diRefreshToken = string.Empty;
        private string _diClientId = string.Empty;


        private Client() { }
        internal Client(string domain)
        {
            _domain = domain;
        }

        public bool IsOAuthValid
        {
            get
            {
                if (this.OAuth2Token == null)
                {
                    return false;
                }

                return DateTime.UtcNow < _oAuth2TokenValidUntil;
            }
        }

        public async Task<UploadResponse> UploadActivity(string format, byte[] file)
        {
            UploadResponse response = null;

            try
            {
                using (var stream = new MemoryStream(file))
                {
                    response = await $"{URLs.UPLOAD_URL(_domain)}/{format}"
                 .WithHeaders(MagicStrings.NativeApiHeaders())
                 .WithOAuthBearerToken(OAuth2Token.Access_Token)
                 .WithHeader("Accept", "application/json")
                 .AllowHttpStatus("2xx,409")
                 .PostMultipartAsync((data) =>
                 {
                     var fileName = $"{DateTime.UtcNow.ToShortDateString()}_YAGCC.fit";
                     data.AddFile("\"file\"", stream, contentType: "application/octet-stream", fileName: $"\"{fileName}\"");

                 })
                 .ReceiveJson<UploadResponse>();
                }
            }


            catch (FlurlHttpException ex)
            {
                var body = await ex.GetResponseStringAsync() ?? string.Empty;
                if (body.Length > 300) body = body[..300];
                this._logger.Error(ex, $"Failed to upload activity to Garmin: HTTP {ex.StatusCode?.ToString() ?? "no answer"} {body}".TrimEnd());
            }
            catch (Exception ex)
            {
                this._logger.Error(ex, $"Failed to upload activity to Garmin: {ex.Message}");
            }
            finally
            {
                if (response != null)
                {
                    var result = response.DetailedImportResult;

                    if (result?.failures?.Any() == true)
                    {
                        foreach (var failure in result.failures)
                        {
                            if (failure.Messages?.Any() == true)
                            {
                                foreach (var message in failure.Messages)
                                {
                                    if (message.Code == 202)
                                    {
                                        _logger.Info("Activity already uploaded", result.fileName);
                                    }
                                    else
                                    {
                                        _logger.Error("Failed to upload activity to Garmin. Message:", message);
                                    }
                                }
                            }
                        }
                    }
                }

            }
            return response;
        }

        private async Task<UploadResult> TryToAuthenticate(string email, string password, string? mfaCode = "")
        {
            var result = new UploadResult();
            try
            {
                if (!IsOAuthValid)
                {

                    var authResult = string.IsNullOrEmpty(mfaCode)
                        ? await this.Authenticate(email, password)
                        : await this.CompleteMFAAuthAsync(mfaCode);

                    result.AccessToken = this._diRefreshToken;
                    result.TokenSecret = this._diClientId;

                    if (!authResult.IsSuccess)
                    {
                        result.MFACodeRequested = authResult.MFACodeRequested;
                        result.AuthStatus = _authStatus;
                        result.Logs = Logger.GetLogs();
                        result.ErrorLogs = Logger.GetErrorLogs();
                        return result;
                    }
                }
            }
            catch (GarminClientException ex)
            {
                result.AuthStatus = _authStatus;
                _logger.Error(ex, ex.Message);
                result.Logs = Logger.GetLogs();
                result.ErrorLogs = Logger.GetErrorLogs();
            }
            catch (Exception ex)
            {
                result.AuthStatus = _authStatus;
                _logger.Error(ex, ex.Message);
                result.Logs = Logger.GetLogs();
                result.ErrorLogs = Logger.GetErrorLogs();
            }

            return result;
        }

        private async Task<UploadResult> TryToUploadActivity(UploadResult result, byte[] file)
        {
            if (IsOAuthValid)
            {
                try
                {
                    if (file == null)
                    {
                        _logger.Error("Problem with creating fit file. File empty");
                    }
                    else
                    {
                        var response = await UploadActivity(".fit", file);
                        if (response != null && response.DetailedImportResult != null)
                        {
                            result.UploadId = response.DetailedImportResult.uploadId ?? 0;
                            result.IsSuccess = true;
                        }
                    }

                }
                catch (GarminClientException ex)
                {
                    result.AuthStatus = _authStatus;
                    _logger.Error(ex, ex.Message);
                }
                catch (Exception ex)
                {
                    result.AuthStatus = _authStatus;
                    _logger.Error(ex, ex.Message);
                }
            }

            result.AuthStatus = _authStatus;
            result.Logs = Logger.GetLogs();
            result.ErrorLogs = Logger.GetErrorLogs();

            return result;
        }
    }
}
