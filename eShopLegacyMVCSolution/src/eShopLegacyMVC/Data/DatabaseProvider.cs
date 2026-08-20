namespace eShopLegacyMVC.Data
{
    /// <summary>
    /// The active database engine for this process. Resolved once at startup from configuration
    /// and immutable for the process lifetime.
    /// </summary>
    public enum DatabaseProvider
    {
        SqlServer,
        PostgreSql
    }
}
