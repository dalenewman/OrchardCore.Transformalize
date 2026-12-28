using Microsoft.AspNetCore.Mvc.ModelBinding;
using OrchardCore.ContentFields.Fields;
using TransformalizeModule.Models;

namespace TransformalizeModule.ViewModels {
   public class EditTransformalizeFilePartViewModel {

      // The display driver sets the part and populates the fields with the model binder.
      [BindNever]
      public TransformalizeFilePart TransformalizeFilePart { get; set; } = null!;
      public TextField OriginalName { get; set; } = null!;
      public TextField FullPath { get; set; } = null!;
   }
}