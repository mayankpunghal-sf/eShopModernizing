namespace eShopWCFService.Data
{
    /// <summary>
    /// Identifies which relational engine the process is using.
    /// Resolved once at startup from configuration key "Data:Provider".
    /// Allowed values: "SqlServer" | "PostgreSql".
    /// Invalid or absent value causes fast-fail at startup.
    /// </summary>
    public enum DatabaseProvider
    {
        SqlServer,
        PostgreSql
    }
}
