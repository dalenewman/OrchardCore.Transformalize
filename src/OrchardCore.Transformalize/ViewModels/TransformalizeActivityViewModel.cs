using System.ComponentModel.DataAnnotations;

namespace TransformalizeModule.ViewModels {
   public class TransformalizeActivityViewModel {
      // Orchard sets this value when editing or binding the activity.
      [Required]
      public string AliasExpression { get; set; } = null!;
   }
}
