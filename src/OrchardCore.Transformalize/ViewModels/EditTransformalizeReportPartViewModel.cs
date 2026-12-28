using Microsoft.AspNetCore.Mvc.ModelBinding;
using OrchardCore.ContentFields.Fields;
using TransformalizeModule.Models;

namespace TransformalizeModule.ViewModels {
   public class EditTransformalizeReportPartViewModel {

      // The display driver sets the part and populates the fields with the model binder.
      [BindNever]
      public TransformalizeReportPart TransformalizeReportPart { get; set; } = null!;
      
      public TextField Arrangement { get; set; } = null!;
      public TextField PageSizes { get; set; } = null!;
      public TextField PageSizesExtended { get; set; } = null!;

      public BooleanField BulkActions { get; set; } = null!;
      public TextField BulkActionValueField { get; set; } = null!;
      public TextField BulkActionCreateTask { get; set; } = null!;
      public TextField BulkActionWriteTask { get; set; } = null!;
      public TextField BulkActionSummaryTask { get; set; } = null!;
      public TextField BulkActionRunTask { get; set; } = null!;
      public TextField BulkActionSuccessTask { get; set; } = null!;
      public TextField BulkActionFailTask { get; set; } = null!;

      public BooleanField Map { get; set; } = null!;
      public TextField MapColorField { get; set; } = null!;
      public TextField MapDescriptionField { get; set; } = null!;
      public TextField MapLatitudeField { get; set; } = null!;
      public TextField MapLongitudeField { get; set; } = null!;
      public TextField MapRadiusField { get; set; } = null!;
      public TextField MapOpacityField { get; set; } = null!;

      public BooleanField Calendar { get; set; } = null!;
      public TextField CalendarIdField { get; set; } = null!;
      public TextField CalendarTitleField { get; set; } = null!;
      public TextField CalendarUrlField { get; set; } = null!;
      public TextField CalendarClassField { get; set; } = null!;
      public TextField CalendarStartField { get; set; } = null!;
      public TextField CalendarEndField { get; set; } = null!;

   }
}