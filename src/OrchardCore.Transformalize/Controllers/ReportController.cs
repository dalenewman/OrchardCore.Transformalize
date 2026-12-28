using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using OrchardCore.ContentManagement;
using OrchardCore.Modules.Services;
using OrchardCore.Title.Models;
using TransformalizeModule.Models;
using TransformalizeModule.Services;
using TransformalizeModule.Services.Contracts;
using TransformalizeModule.ViewModels;

namespace TransformalizeModule.Controllers {

   [Authorize]
   public class ReportController : Controller {

      private readonly IReportService _reportService;
      private readonly ISlugService _slugService;
      private readonly CombinedLogger<ReportController> _logger;
      private readonly ISettingsService _settings;

      public ReportController(
         IReportService reportService,
         ISlugService slugService,
         CombinedLogger<ReportController> logger,
         ISettingsService settings
      ) {
         _reportService = reportService;
         _slugService = slugService;
         _logger = logger;
         _settings = settings;
      }

      [HttpGet]
      public Task<ActionResult> Index(string contentItemId) => RenderAsync(contentItemId, log: false);

      [HttpGet]
      public Task<ActionResult> Log(string contentItemId) => RenderAsync(contentItemId, log: true);

      private async Task<ActionResult> RenderAsync(string contentItemId, bool log) {

         Response.Headers.Append("Vary", "HX-Request, HX-Target, HX-History-Restore-Request");

         var report = await _reportService.Validate(new TransformalizeRequest(contentItemId));

         if (report.Fails()) {
            return report.ActionResult!;
         }

         await _reportService.RunAsync(report.Process, null, HttpContext.RequestAborted);
         if (report.Process.Status != 200) {
            return View("Log", new LogViewModel(_logger.Log, report.Process, report.ContentItem));
         }

         if (log) {
            return View("Log", new LogViewModel(_logger.Log, report.Process, report.ContentItem));
         }

         var model = new ReportViewModel(report.Process, report.ContentItem!, Request.Query, contentItemId) {
            Settings = _settings.Settings,
            BreadCrumbs = report.BreadCrumbs,
            Editable = report.Editable,
            ReportPath = Request.PathBase.Add(Request.Path).Value ?? string.Empty
         };

         // History restoration and direct navigation need the complete Orchard page.
         if (Request.Headers["HX-Request"] == "true"
            && Request.Headers["HX-Target"] == "tfl-report"
            && Request.Headers["HX-History-Restore-Request"] != "true") {
            Response.Headers["X-Transformalize-Report"] = "true";
            return PartialView("_Report", model);
         }

         return View(model);

      }

      [HttpGet]
      public async Task<ActionResult> Run(string contentItemId, string format = "json") {

         var request = new TransformalizeRequest(contentItemId) { Format = format };
         var report = await _reportService.Validate(request);

         if (report.Fails()) {
            return report.ActionResult!;
         }

         await _reportService.RunAsync(report.Process, null, HttpContext.RequestAborted);

         report.Process.Connections.Clear();

         return new ContentResult { 
            Content = report.Process.Serialize(), 
            ContentType = request.ContentType 
         };
      }

      [HttpGet]
      public async Task<ActionResult> StreamJson(string contentItemId) {

         var request = new TransformalizeRequest(contentItemId) { Mode = "stream" };
         var stream = await _reportService.Validate(request).ConfigureAwait(false);

         if (stream.Fails()) {
            return stream.ActionResult!;
         }

         var o = stream.Process.GetOutputConnection();
         o.Stream = true;
         o.Provider = "json";
         o.File = _slugService.Slugify(stream.ContentItem.Get<TitlePart>(nameof(TitlePart)).Title) + ".json";

         Response.ContentType = "application/json";
         Response.Headers["content-disposition"] = "attachment; filename=" + o.File;

         StreamWriter sw;
         await using (sw = new StreamWriter(Response.Body)) {
            await _reportService.RunAsync(stream.Process, sw, HttpContext.RequestAborted);
         }

         return new EmptyResult();

      }

      [HttpGet]
      public async Task<ActionResult> StreamGeoJson(string contentItemId) {

         var request = new TransformalizeRequest(contentItemId) { Mode = "stream" };
         var stream = await _reportService.Validate(request).ConfigureAwait(false);

         if (stream.Fails()) {
            return stream.ActionResult!;
         }

         var o = stream.Process.GetOutputConnection();
         o.Stream = true;
         o.Provider = "geojson";
         // o.Use = "geo"; // use geo attribute (e.g. latitude, longitude, altitude, property, id)
         o.File = _slugService.Slugify(stream.ContentItem.Get<TitlePart>(nameof(TitlePart)).Title) + ".geo.json";

         var part = stream.Part!;

         // todo: these will have to be put in report part
         var suppress = new HashSet<string>() { part.BulkActionValueField.Text, part.MapColorField.Text, part.MapDescriptionField.Text };
         var coordinates = new HashSet<string>() { part.MapLatitudeField.Text, part.MapLongitudeField.Text };

         foreach (var entity in stream.Process.Entities) {
            foreach (var field in entity.GetAllFields()) {
               if (suppress.Contains(field.Alias)) {
                  field.Output = false;
                  field.Property = false;
                  field.Alias += "Suppressed";
               } else if (coordinates.Contains(field.Alias)) {
                  field.Property = field.Export == "true";
               } else {
                  field.Property = field.Property || field.Output && field.Export == "defer" || field.Export == "true";
               }
            }
         }

         Response.ContentType = "application/vnd.geo+json";
         Response.Headers["content-disposition"] = "attachment; filename=" + o.File;

         StreamWriter sw;
         await using (sw = new StreamWriter(Response.Body)) {
            await _reportService.RunAsync(stream.Process, sw, HttpContext.RequestAborted);
         }

         return new EmptyResult();

      }

      [HttpGet]
      public async Task<ActionResult> StreamCsv(string contentItemId) {

         var request = new TransformalizeRequest(contentItemId) { Mode = "stream" };
         var stream = await _reportService.Validate(request).ConfigureAwait(false);

         if (stream.Fails()) {
            return stream.ActionResult!;
         }

         var o = stream.Process.GetOutputConnection();
         o.Stream = true;
         o.Provider = "file";
         o.Delimiter = ",";
         o.TextQualifier = "\"";
         o.File = _slugService.Slugify(stream.ContentItem.Get<TitlePart>(nameof(TitlePart)).Title) + ".csv";

         Response.ContentType = "application/csv";
         Response.Headers.Add("content-disposition", "attachment; filename=" + o.File);

         StreamWriter sw;
         await using (sw = new StreamWriter(Response.Body)) {
            await _reportService.RunAsync(stream.Process, sw, HttpContext.RequestAborted);
         }

         return new EmptyResult();

      }

   }
}
