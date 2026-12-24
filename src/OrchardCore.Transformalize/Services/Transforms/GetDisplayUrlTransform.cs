using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Extensions;
using System.Collections.Generic;
using Transformalize;
using Transformalize.Contracts;
using Transformalize.Transforms;

namespace TransformalizeModule.Services.Transforms {
   public class GetDisplayUrlTransform : BaseTransform {

      // Signature discovery and failed validation can leave execution state unset.
      private readonly string _url = null!;

      public GetDisplayUrlTransform(
         IHttpContextAccessor? httpContext = null,
         IContext? context = null
      ) : base(context, "string") {

         if (IsMissingContext()) {
            return;
         }

         if (httpContext == null) {
            Run = false;
            Context.Error($"{nameof(GetDisplayUrlTransform)} requires an instance of IHttpContextAccessor");
         } else if (httpContext.HttpContext is { } requestContext) {
            _url = requestContext.Request.GetDisplayUrl();
         } else {
            Run = false;
            Context.Error($"{nameof(GetDisplayUrlTransform)} requires an active HTTP request");
         }

      }
      public override IRow Operate(IRow row) {
         row[Context.Field] = _url;
         return row;
      }

      public override IEnumerable<OperationSignature> GetSignatures() {
         yield return new OperationSignature("getdisplayurl");
      }
   }
}
