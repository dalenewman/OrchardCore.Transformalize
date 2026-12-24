namespace TransformalizeModule.ViewModels {
   public class TransformalizeSettingsViewModel {
      // The display driver or model binder populates these properties.
      public string CommonArrangement { get; set; } = null!;
      public string DefaultPageSizes { get; set; } = null!;
      public string DefaultPageSizesExtended { get; set; } = null!;
      public string MapBoxToken { get; set; } = null!;
      public string GoogleApiKey { get; set; } = null!;

      public string BulkActionCreateTask { get; set; } = null!;
      public string BulkActionWriteTask { get; set; } = null!;
      public string BulkActionSummaryTask { get; set; } = null!;
      public string BulkActionRunTask { get; set; } = null!;
      public string BulkActionSuccessTask { get; set; } = null!;
      public string BulkActionFailTask { get; set; } = null!;
   }
}
