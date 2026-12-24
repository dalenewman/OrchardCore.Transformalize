using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Primitives;
using OrchardCore.ContentManagement;
using OrchardCore.Title.Models;
using System.Diagnostics.CodeAnalysis;
using Transformalize.Configuration;
using TransformalizeModule.Models;

namespace TransformalizeModule.ViewModels {
   public class ReportViewModel {

      public const string EditQueryName = ReportQuery.Edit;

      private Dictionary<string, Parameter>? _parameterLookup;
      private Dictionary<string, Parameter>? _inlines;
      private Process _process;
      private HashSet<string>? _topParameters;
      private readonly IQueryCollection _queryCollection;

      public TransformalizeSettings Settings { get; set; } = new();
      public ReportPaging Paging => ReportPaging.For(Part, Settings, Process.Mode);
      public int PageSize => Paging.NormalizeSize(QueryValue(ReportQuery.Size));

      // temps
      public bool EnableInlineParameters { get; set; } = true;

      public bool Editable { get; set; } = false;
      public bool IsEditing => Editable && EditState.Length > 0;
      public string EditState { get; }
      public string EditUrl => NavigationUrl(EditQueryName, ReportEdits.Empty, resetPage: true);
      public bool CalendarEnabled { get; set; }
      public string IdOrAlias { get; set; }
      public string Title { get; set; }

      public string ReportPath { get; set; } = string.Empty;

      public string NavigationUrl(string name, string value, bool resetPage = false) {
         var query = _queryCollection.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.OrdinalIgnoreCase);
         if (resetPage) query.Remove(ReportQuery.Page);
         if (name == ReportQuery.Page && value == "1") {
            query.Remove(name);
         } else {
            query[name] = new StringValues(value);
         }
         return CleanUrl(ReportPath, query, Process.Mode);
      }

      public string ViewUrl(string path, string mode) {
         var query = _queryCollection.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.OrdinalIgnoreCase);
         if (mode != Process.Mode) query.Remove(ReportQuery.Page);
         if (mode != "chart") {
            foreach (var name in new[] { ReportQuery.ChartType, ReportQuery.ChartLegend, ReportQuery.ChartPercentage }) query.Remove(name);
         }
         if (mode != "chart" && !ReportPaging.For(Part, Settings, mode).FetchPaged) query[ReportQuery.Page] = "0";
         return CleanUrl(path, query, mode);
      }

      private string CleanUrl(string path, Dictionary<string, StringValues> query, string mode) {
         var size = ReportPaging.For(Part, Settings, mode).SizeParameter(query.GetValueOrDefault(ReportQuery.Size).ToString());
         if (size.Length == 0) query.Remove(ReportQuery.Size);
         else query[ReportQuery.Size] = size;
         if (mode == "chart" || query.GetValueOrDefault(ReportQuery.Page) == "1") query.Remove(ReportQuery.Page);
         // Wildcards mean no filtering, including when copied from an older URL.
         var cleaned = query.ToDictionary(pair => pair.Key,
            pair => new StringValues(pair.Value.Where(v => !string.IsNullOrWhiteSpace(v) && v.Trim() != "*").ToArray()));
         return QueryHelpers.AddQueryString(path, cleaned.Where(pair => pair.Value.Count > 0));
      }

      public Process Process {
         get {
            return _process;
         }

         set {
            _process = value;
            _topParameters = null;
            _inlines = null;
         }
      }

      public ContentItem Item { get; set; }
      public TransformalizeReportPart Part { get; set; }

      public List<BreadCrumb> BreadCrumbs { get; set; } = new List<BreadCrumb>();

      public ReportViewModel(
         Process process,
         ContentItem item,
         IQueryCollection queryCollection,
         string idOrAlias
      ) {
         _process = process;
         Item = item;
         Part = item.Get<TransformalizeReportPart>(nameof(TransformalizeReportPart));
         IdOrAlias = idOrAlias;
         Title = item.Get<TitlePart>(nameof(TitlePart)).Title;
         _queryCollection = queryCollection;
         EditState = ReportEdits.Read(queryCollection)?.Value ?? string.Empty;
      }

      public Dictionary<string, Parameter> InlineParameters {
         get {
            if (_inlines != null) {
               return _inlines;
            }
            CalculateWhereParametersGo();
            return _inlines;
         }
      }

      [MemberNotNull(nameof(_inlines), nameof(_topParameters))]
      private void CalculateWhereParametersGo() {

         _inlines = new Dictionary<string, Parameter>();
         _topParameters = new HashSet<string>();
         foreach (var parameter in Process.Parameters.Where(p => p.Prompt)) {
            TopParameters.Add(parameter.Name);
         }

         foreach (var field in Process.Entities.First().GetAllFields().Where(f => !f.System && f.Output)) {

            // opt out of inline field consideration
            if (field.Parameter != null && field.Parameter.Equals("None", StringComparison.OrdinalIgnoreCase)) {
               continue;
            }

            if (field.Parameter != null && ParameterLookup.TryGetValue(field.Parameter, out Parameter? v1) && v1.Prompt && !v1.Required) {
               _inlines[field.Alias] = v1;
               _topParameters.Remove(field.Parameter);
            } else if (ParameterLookup.TryGetValue(field.Alias, out Parameter? v2) && v2.Prompt && !v2.Required) {
               _inlines[field.Alias] = v2;
               _topParameters.Remove(field.Alias);
            } else if (ParameterLookup.TryGetValue(field.SortField, out Parameter? v3) && v3.Prompt && !v3.Required) {
               _inlines[field.Alias] = v3;
               _topParameters.Remove(field.SortField);
            }
         }
      }

      public HashSet<string> TopParameters {
         get {
            if (_topParameters != null) {
               return _topParameters;
            }
            CalculateWhereParametersGo();
            return _topParameters;
         }
      }

      public Parameter GetParameterByName(string name) {
         return ParameterLookup[name];
      }

      public Dictionary<string, Parameter> ParameterLookup {
         get {
            if (_parameterLookup != null) {
               return _parameterLookup;
            }

            _parameterLookup = new Dictionary<string, Parameter>();
            foreach (var parameter in Process.Parameters) {
               _parameterLookup[parameter.Name] = parameter;
            }

            return _parameterLookup;
         }
      }

      public string QueryValue(string key) {
            return _queryCollection[key].ToString() ?? string.Empty;
      }

   }
}
