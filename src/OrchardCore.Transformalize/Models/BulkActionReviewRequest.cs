namespace TransformalizeModule.Models {
   public class BulkActionReviewRequest {
      // ASP.NET Core populates these properties during model binding.
      public string TaskContentItemId { get; set; } = null!;
      public string ReportContentItemId { get; set; } = null!;
      public string TaskReferrer { get; set; } = null!;
   }

}
