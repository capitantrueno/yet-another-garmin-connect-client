using YetAnotherGarminConnectClient.Dto;

namespace YetAnotherGarminConnectClient
{
    public class ClientFactory
    {
        public static IClient Create(string domain)
        {
            Logger.CreateLogger();
            var client = new Client(domain);
            return client;
        }

        // Kept async so callers do not change; the OAuth1 consumer keys it used to download are no longer needed.
        public static Task<IClient> Create(GarminServer server = GarminServer.GLOBAL)
        {
            return Task.FromResult(Create(GetDomain(server)));
        }
        private static string GetDomain(GarminServer server)
        {
            return server switch
            {
                GarminServer.GLOBAL => URLs.GARMIN_DOMAIN_GLOBAL,
                GarminServer.CHINA => URLs.GARMIN_DOMAIN_CHINA,
                _ => URLs.GARMIN_DOMAIN_GLOBAL,
            };
        }


    }
}
