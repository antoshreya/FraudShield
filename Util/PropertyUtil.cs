using Microsoft.Extensions.Configuration;

namespace FraudShield.Util
{
    public class PropertyUtil
    {
        private static string? _cachedConnectionString;
        private static readonly object _configLock = new object();

        public static string GetPropertyString()
        {
            if (_cachedConnectionString != null)
            {
                return _cachedConnectionString;
            }

            lock (_configLock)
            {
                if (_cachedConnectionString != null)
                {
                    return _cachedConnectionString;
                }

                IConfiguration configuration = new ConfigurationBuilder()
                    .SetBasePath(AppContext.BaseDirectory)
                    .AddJsonFile("appsettings.json", optional: false, reloadOnChange: false)
                    .Build();

                string? connectionString =
                    configuration.GetConnectionString("FraudShieldDB");

                if (string.IsNullOrWhiteSpace(connectionString))
                {
                    throw new InvalidOperationException(
                        "FraudShieldDB connection string not found."
                    );
                }

                _cachedConnectionString = connectionString;
                return _cachedConnectionString;
            }
        }
    }
}
