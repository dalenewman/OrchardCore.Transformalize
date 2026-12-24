using Microsoft.AspNetCore.Mvc.ModelBinding;
using OrchardCore.ContentFields.Fields;
using TransformalizeModule.Models;

namespace TransformalizeModule.ViewModels {
   public class EditTransformalizeTaskPartViewModel {

      // The display driver sets the part and populates the fields with the model binder.
      [BindNever]
      public TransformalizeTaskPart TransformalizeTaskPart { get; set; } = null!;
      public TextField Arrangement { get; set; } = null!;
   }
}