using Flurl;
using TransformalizeModule.Services.Contracts;
using System.Linq;
using Microsoft.AspNetCore.Html;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Extensions;
using TransformalizeModule.Models;

namespace TransformalizeModule.Services {
   public class LinkService : ILinkService {
      private readonly IHttpContextAccessor _contextAccessor;

      public LinkService(IHttpContextAccessor contextAccessor) {
         _contextAccessor = contextAccessor;
      }

      public HtmlString Create(string contentItemId, string? actionUrl, bool everything, ReportPaging? paging = null) {

         var request = _contextAccessor.HttpContext?.Request ?? throw new InvalidOperationException("An active HTTP request is required to create report links.");
         var url = RemoveNoiseFromUrl(request.GetDisplayUrl());
         url.Path = actionUrl;

         if (paging != null) {
            var size = paging.SizeParameter(request.Query[ReportQuery.Size].ToString());
            if (size.Length == 0) url.RemoveQueryParam(ReportQuery.Size);
            else url.SetQueryParam(ReportQuery.Size, size);
         }

         if (everything) {
            url.SetQueryParam(ReportQuery.Page, 0);
         } else {
            if (request.Query.ContainsKey(ReportQuery.Size)) {
               var qSize = request.Query[ReportQuery.Size].ToString() ?? string.Empty;
               if (!int.TryParse(qSize, out _)) {
                  url.RemoveQueryParam(ReportQuery.Size);
               }
            }
            if (request.Query.ContainsKey(ReportQuery.Page)) {
               var qPage = request.Query[ReportQuery.Page].ToString() ?? string.Empty;
               if (int.TryParse(qPage, out int page)) {
                  if(page <= 1) {
                     url.RemoveQueryParam(ReportQuery.Page);
                  }
               } else {
                  url.RemoveQueryParam(ReportQuery.Page);
               }
            }
         }

         return new HtmlString(url);

      }

      internal static Url RemoveNoiseFromUrl(Url url) {

         foreach (var group in url.QueryParams.GroupBy(param => param.Name).ToArray()) {
            var kept = group.Where(param => !string.IsNullOrWhiteSpace(param.Value?.ToString())
               && param.Value.ToString()!.Trim() != "*").ToArray();
            if (kept.Length == group.Count()) continue;
            url.QueryParams.Remove(group.Key);
            foreach (var param in kept) url.QueryParams.Add(param.Name, param.Value);
         }

         return url;
      }
   }
}
