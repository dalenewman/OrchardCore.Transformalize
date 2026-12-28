namespace TransformalizeModule.Models {
   // Orchard compiles Razor views into a separate assembly at runtime.
   public static class ReportQuery {
      public const string Page = "t-page";
      public const string Size = "t-size";
      public const string Sort = "t-sort";
      public const string Last = "t-last";
      public const string Edit = "t-edit";
      public const string ChartType = "t-chart-type";
      public const string ChartLegend = "t-chart-legend";
      public const string ChartPercentage = "t-chart-pct";
      public const string Random = "t-random";
      public const string BrowseConnection = "t-con";
      public const string BrowseTable = "t-tab";
      public const string BrowseSave = "t-save";

      internal static bool IsReserved(string name) => name.StartsWith("t-", StringComparison.OrdinalIgnoreCase);
   }
}
