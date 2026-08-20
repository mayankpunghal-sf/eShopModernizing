namespace eShopWCFService.Data
{
    /// <summary>
    /// Provides the resolved, immutable database provider for this process.
    /// Registered as a singleton. Never call connection-string sniffing or
    /// runtime type checks in query paths; use this accessor instead.
    /// </summary>
    public interface IDatabaseProviderAccessor
    {
        DatabaseProvider Provider { get; }
    }
}
