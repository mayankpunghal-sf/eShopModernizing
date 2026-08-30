namespace eShopLegacyMVC.Data
{
    /// <summary>
    /// Exposes the resolved <see cref="DatabaseProvider"/> for the running process.
    /// Implementations must be registered as singletons.
    /// </summary>
    public interface IDatabaseProviderAccessor
    {
        DatabaseProvider Provider { get; }
    }
}
