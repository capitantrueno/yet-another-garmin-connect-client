using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;

namespace YetAnotherGarminConnectClient
{
    public static class URLs
    {
        public static string ORIGIN(string domain) => $"https://sso.{domain}";
        public static string MOBILE_SIGNIN_URL(string domain) => $"https://sso.{domain}/mobile/sso/en_US/sign-in";
        public static string MOBILE_LOGIN_URL(string domain) => $"https://sso.{domain}/mobile/api/login";
        public static string MOBILE_MFA_URL(string domain) => $"https://sso.{domain}/mobile/api/mfa/verifyCode";
        public static string IOS_SERVICE_URL(string domain) => $"https://mobile.integration.{domain}/gcm/ios";
        public static string DI_TOKEN_URL(string domain) => $"https://diauth.{domain}/di-oauth2-service/oauth/token";
        public static string UPLOAD_URL(string domain) => $"https://connectapi.{domain}/upload-service/upload";
        public static string SOCIAL_PROFILE_URL(string domain) => $"https://connectapi.{domain}/userprofile-service/socialProfile";
        public static string GARMIN_DOMAIN_GLOBAL = "garmin.com";
        public static string GARMIN_DOMAIN_CHINA = "garmin.cn";
    }
}
