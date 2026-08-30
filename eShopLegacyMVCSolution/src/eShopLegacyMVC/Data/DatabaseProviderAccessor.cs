using Microsoft.Extensions.Configuration;
using System;

namespace eShopLegacyMVC.Data
{
    /// <summary>
    /// Reads the <see cref="DatabaseProvider"/> from configuration exactly once at startup.
    /// Fails fast with a descriptive message if the key is missing or has an unknown value.
    /// </summary>
    public sealed class DatabaseProviderAccessor : IDatabaseProviderAccessor
    {
        /// <summary>The configuration key that selects the active provider.</summary>
        public const string ConfigKey = "DatabaseProvider";

        public DatabaseProvider Provider { get; }

        public DatabaseProviderAccessor(IConfiguration configuration)
        {
            var raw = configuration[ConfigKey];

            if (string.IsNullOrWhiteSpace(raw))
                throw new InvalidOperationException(
                    $"Required configuration key '{ConfigKey}' is missing or empty. " +
                    $"Allowed values: {string.Join(", ", Enum.GetNames(typeof(DatabaseProvider)))}.");

            if (!Enum.TryParse<DatabaseProvider>(raw, ignoreCase: true, out var provider))
                throw new InvalidOperationException(
                    $"Configuration key '{ConfigKey}' has unrecognised value '{raw}'. " +
                    $"Allowed values: {string.Join(", ", Enum.GetNames(typeof(DatabaseProvider)))}.");

            Provider = provider;
        }
    }
}
