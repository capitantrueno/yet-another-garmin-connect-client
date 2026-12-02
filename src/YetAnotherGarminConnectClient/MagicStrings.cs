using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace YetAnotherGarminConnectClient
{
    public class MagicStrings
    {
        // Identity of the Garmin Connect mobile apps, as used by python-garminconnect 0.3.21.
        public static string IOS_SSO_CLIENT_ID = "GCM_IOS_DARK";
        public static string IOS_LOGIN_USER_AGENT = "Mozilla/5.0 (iPhone; CPU iPhone OS 18_7 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Mobile/15E148";
        public static string DI_GRANT_TYPE = "https://connectapi.garmin.com/di-oauth2-service/oauth/grant/service_ticket";
        public static string[] DI_CLIENT_IDS = {
            "GARMIN_CONNECT_MOBILE_ANDROID_DI_2025Q2",
            "GARMIN_CONNECT_MOBILE_ANDROID_DI_2024Q4",
            "GARMIN_CONNECT_MOBILE_ANDROID_DI",
            "GARMIN_CONNECT_MOBILE_IOS_DI",
        };

        // Headers of the Android app for the DI token endpoint and connectapi.
        public static Dictionary<string, string> NativeApiHeaders() => new()
        {
            ["User-Agent"] = "GCM-Android-5.23",
            ["X-Garmin-User-Agent"] = "com.garmin.android.apps.connectmobile/5.23; ; Google/sdk_gphone64_arm64/google; Android/33; Dalvik/2.1.0",
            ["X-Garmin-Paired-App-Version"] = "10861",
            ["X-Garmin-Client-Platform"] = "Android",
            ["X-App-Ver"] = "10861",
            ["X-Lang"] = "en",
            ["X-GCExperience"] = "GC5",
            ["Accept-Language"] = "en-US,en;q=0.9",
        };
    }
}
