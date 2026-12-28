using System.Collections.Generic;
using Transformalize;
using Transformalize.Contracts;
using Transformalize.Transforms;
using Flurl;
using Transformalize.Configuration;
using System;

namespace TransformalizeModule.Services.Transforms {
   public class AddQueryParameterTransform : StringTransform {

      // Signature discovery and failed validation can leave execution state unset.
      private readonly Field _input = null!;
      private readonly Func<Url, IRow, string> _transform = null!;

      public AddQueryParameterTransform(
         IContext? context = null
      ) : base(context, "string") {

         if (IsMissingContext()) {
            return;
         }


         if (IsNotReceiving("string")) {
            return;
         }

         _input = SingleInput();

         if (Context.Entity.TryGetField(Context.Operation.Value, out var f1)) {
            // a single field argument, use field alias and value
            _transform = (url, row) => {
               url.QueryParams.Add(f1.Alias, GetString(row, f1), isEncoded: true);
               return url.ToString();
            };
         } else {
            if (Context.Operation.Value.Contains(",")) {
               var split = Context.Operation.Value.Split(',');
               var name = split[0];
               var value = split[1];
               if (Context.Entity.TryGetField(value, out var f2)) {
                  // second parameter is a field, use name and field
                  _transform = (url, row) => {
                     url.QueryParams.Add(name, GetString(row, f2), isEncoded: true);
                     return url.ToString();
                  };
               } else {
                  // neither parameter is a field, use name and value
                  _transform = (url, row) => {
                     url.QueryParams.Add(name, value, isEncoded: true);
                     return url.ToString();
                  };
               }
            } else {
               Run = false;
               Context.Error($"The {nameof(AddQueryParameterTransform)} expects a field, or a comma delimited name and field or value. The argument {Context.Operation.Value} in the {Context.Field.Alias} field is not valid.");
            }
         }

      }
      public override IRow Operate(IRow row) {
         var value = GetString(row, _input);
         if (Url.IsValid(value)) {
            var url = new Url(value);
            row[Context.Field] = _transform(url, row);
         } else {
            row[Context.Field] = value;
         }
         return row;
      }

      public override IEnumerable<OperationSignature> GetSignatures() {
         yield return new OperationSignature("addqueryparam") {
            Parameters = new List<OperationParameter> { new OperationParameter("value") }
         };
         yield return new OperationSignature("addqueryparameter") {
            Parameters = new List<OperationParameter> { new OperationParameter("value") }
         };
      }
   }
}
