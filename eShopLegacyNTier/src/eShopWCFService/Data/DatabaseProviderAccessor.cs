namespace eShopWCFService.Data
{
    /// <summary>
    /// Singleton implementation. The provider value is set once at startup
    /// and never changes during the lifetime of the process.
    /// </summary>
    internal sealed class DatabaseProviderAccessor : IDatabaseProviderAccessor
    {
        public DatabaseProviderAccessor(DatabaseProvider provider)
        {
            Provider = provider;
        }

        public DatabaseProvider Provider { get; }
    }
}
