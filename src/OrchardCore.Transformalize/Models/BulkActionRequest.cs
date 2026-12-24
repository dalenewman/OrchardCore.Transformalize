namespace TransformalizeModule.Models {

   public class BulkActionRequest {
      // ASP.NET Core populates these properties during model binding.
      public string ContentItemId { get; set; } = null!;
      public string ActionName { get; set; } = null!;
      public int ActionCount { get; set; }
      public IEnumerable<string> Records { get; set; } = null!;
   }

}
