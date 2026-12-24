using Microsoft.AspNetCore.Http;
using OrchardCore.Alias.Models;
using OrchardCore.ContentManagement;
using TransformalizeModule.Models;
using TransformalizeModule.Services.Contracts;
using TransformalizeModule.ViewModels;

namespace TransformalizeModule.Services;

public class ChartService : IChartService {

   private readonly IReportService _reportService;
   private readonly ISettingsService _settings;
   private readonly IHttpContextAccessor _hca;
   private readonly CombinedLogger<ChartService> _logger;

   public ChartService(
      IReportService reportService,
      ISettingsService settings,
      IHttpContextAccessor httpContextAccessor,
      CombinedLogger<ChartService> logger) {
      _hca = httpContextAccessor;
      _reportService = reportService;
      _settings = settings;
      _logger = logger;
   }

   public async Task<ChartViewModel> GetReportViewModelAsync(string contentItemId) {

      var request = new TransformalizeRequest(contentItemId) { Mode = "chart" };
      var chart = await _reportService.Validate(request);

      var aliasPart = chart.ContentItem.Get<AliasPart>(nameof(AliasPart));

      if (chart.Fails()) {
         return new ChartViewModel {
            Failed = true,
            ActionResult = chart.ActionResult,
         };
      }

      await _reportService.RunAsync(chart.Process, null, _hca.HttpContext!.RequestAborted);

      if (chart.Process.Status != 200) {
         return new ChartViewModel {
            ShowLog = true,
            LogViewModel = new LogViewModel(_logger.Log, chart.Process, chart.ContentItem),
         };
      }

      var contentItem = chart.ContentItem!;
      var idOrAlias = aliasPart?.Alias ?? contentItem.ContentItemId;

      return new ChartViewModel {
         ReportViewModel = new ReportViewModel(chart.Process, contentItem, _hca.HttpContext!.Request.Query, idOrAlias) {
            Settings = _settings.Settings,
            IdOrAlias = idOrAlias,
            EnableInlineParameters = false,
         },
      };
   }
}
