using Microsoft.AspNetCore.Mvc.ModelBinding;
using OrchardCore.ContentFields.Fields;
using TransformalizeModule.Models;

namespace TransformalizeModule.ViewModels {
   public class EditTransformalizeFormPartViewModel {

      // The display driver sets the part and populates the fields with the model binder.
      [BindNever]
      public TransformalizeFormPart TransformalizeFormPart { get; set; } = null!;
      public TextField Arrangement { get; set; } = null!;
      public BooleanField LocationEnableHighAccuracy { get; set; } = null!;
      public NumericField LocationMaximumAge { get; set; } = null!;
      public NumericField LocationTimeout { get; set; } = null!;
      public string CreateCommand { get; set; } = string.Empty;
      public string InsertCommand { get; set; } = string.Empty;
      public string UpdateCommand { get; set; } = string.Empty;
      public string SelectCommand { get; set; } = string.Empty;
   }
}