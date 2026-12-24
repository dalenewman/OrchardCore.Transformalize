using OrchardCore.Modules;
using System;
using System.Collections.Generic;
using Transformalize;
using Transformalize.Contracts;
using Transformalize.Transforms;

namespace TransformalizeModule.Services.Transforms {
   public class ToLocalTimeTransform : BaseTransform {

      // Signature discovery and failed validation can leave execution state unset.
      private readonly IClock _clock = null!;
      private readonly Transformalize.Configuration.Field _input = null!;
      private readonly Func<DateTime, DateTime> _transform = null!;

      public ToLocalTimeTransform(
         IContext? context = null,
         IClock? clock = null,
         ILocalClock? localClock = null
      ) : base(context, "datetime") {

         if (IsMissingContext()) {
            return;
         }

         if (IsNotReceiving("date")) {
            return;
         }

         _input = SingleInput();

         // The container supplies both clocks when the transform runs.
         _clock = clock!;

         var localTimeZone = localClock!.GetLocalTimeZoneAsync().Result;

         _transform = (dt) => {
            if(dt.Kind != DateTimeKind.Utc) {
               dt = DateTime.SpecifyKind(dt, DateTimeKind.Utc);
            }
            return _clock.ConvertToTimeZone(dt, localTimeZone).DateTime;
         };

      }

      public override IRow Operate(IRow row) {
         var date = (DateTime)row[_input];
         row[Context.Field] = _transform(date);
         return row;
      }

      public override IEnumerable<OperationSignature> GetSignatures() {
         return new[] { new OperationSignature("tolocaltime") };
      }
   }
}
