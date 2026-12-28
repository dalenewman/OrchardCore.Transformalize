using Autofac;
using Elastic.Transport;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Modules.Services;
using OrchardCore.Title.Models;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Transformalize.Configuration;
using Transformalize.Context;
using Transformalize.Impl;
using Transformalize.Logging;
using Transformalize.Providers.Elasticsearch;
using TransformalizeModule.Controllers;
using TransformalizeModule.Models;
using TransformalizeModule.Services;
using TransformalizeModule.Services.Contracts;
using TransformalizeModule.ViewModels;

namespace OrchardCore.Transformalize.Tests;

[TestClass]
public class ReportInteractivityTests {
   [DataTestMethod]
   [DataRow(false, false, false, false)]
   [DataRow(true, false, false, true)]
   [DataRow(true, true, false, false)]
   [DataRow(true, false, true, false)]
   public async Task IndexReturnsFragmentsOnlyForReportUpdates(bool hxRequest, bool historyRestore, bool otherTarget, bool partial) {
      var report = CreateReport();
      var service = new Mock<IReportService>();
      service.Setup(s => s.Validate(It.IsAny<TransformalizeRequest>())).ReturnsAsync(report);
      var context = new DefaultHttpContext();
      context.Request.PathBase = "/tenant";
      context.Request.Path = "/t/report/demo";
      context.Request.QueryString = new QueryString("?Name=Ada&t-page=2&log=true");
      if (hxRequest) context.Request.Headers["HX-Request"] = "true";
      context.Request.Headers["HX-Target"] = otherTarget ? "other" : "tfl-report";
      if (historyRestore) context.Request.Headers["HX-History-Restore-Request"] = "true";
      var controller = CreateController(service, context);

      var result = await controller.Index("demo");

      if (partial) {
         Assert.IsInstanceOfType<PartialViewResult>(result);
         Assert.AreEqual("_Report", ((PartialViewResult)result).ViewName);
         Assert.AreEqual("true", context.Response.Headers["X-Transformalize-Report"].ToString());
      } else {
         Assert.IsInstanceOfType<ViewResult>(result);
      }
      var model = partial ? ((PartialViewResult)result).Model : ((ViewResult)result).Model;
      Assert.AreEqual("/tenant/t/report/demo", ((ReportViewModel)model!).ReportPath);
      Assert.AreEqual("Ada", ((ReportViewModel)model).QueryValue("Name"));
      Assert.AreEqual("true", ((ReportViewModel)model).QueryValue("log"));
      service.Verify(s => s.RunAsync(report.Process, null, context.RequestAborted), Times.Once);
      Assert.IsTrue(context.Response.Headers.Vary.ToString().Contains("HX-History-Restore-Request"));
   }

   [TestMethod]
   public async Task LogRouteStillRendersDiagnostics() {
      var service = new Mock<IReportService>();
      service.Setup(s => s.Validate(It.IsAny<TransformalizeRequest>())).ReturnsAsync(CreateReport());
      var context = new DefaultHttpContext();

      var result = (ViewResult)await CreateController(service, context).Log("demo");

      Assert.AreEqual("Log", result.ViewName);
   }

   [DataTestMethod]
   [DataRow("sqlite", "t-tab={name}")]
   [DataRow("sqlserver", "t-tab={table_schema}.{table_name}")]
   public async Task BrowseLinksCarryNamespacedSelectionsAndKeepTheTableListFilters(string provider, string tableLink) {
      var context = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, "Administrator")])) };
      context.Request.PathBase = "/tenant";
      context.Request.Path = "/t/report/browse";
      var connection = new Connection { Name = "warehouse", Provider = provider, Database = "warehouse", Browse = true };
      var settings = new Mock<ISettingsService>();
      settings.SetupGet(s => s.Process).Returns(new Process { Connections = [connection] });
      settings.SetupGet(s => s.Connections).Returns(new Dictionary<string, Connection> { ["warehouse"] = connection });
      var loader = new Mock<IArrangementLoadService>();
      loader.Setup(s => s.LoadForReportAsync(It.IsAny<ContentItem>(), It.IsAny<string>())).ReturnsAsync(new Process { Status = 200 });
      var schema = new Mock<ISchemaService>();
      schema.Setup(s => s.LoadForSchemaAsync(It.IsAny<ContentItem>(), "xml"))
         .ReturnsAsync((ContentItem item, string _) =>
            new Process(item.Get<TransformalizeReportPart>(nameof(TransformalizeReportPart)).Arrangement.Text));
      schema.Setup(s => s.GetSchemaAsync(It.IsAny<Process>())).ReturnsAsync((Process process) => process);
      var accessor = new HttpContextAccessor { HttpContext = context };
      ReportService CreateService() => new(loader.Object, null!, Mock.Of<IArrangementService>(), accessor,
         settings.Object, new ParameterService(accessor), schema.Object, null!, null!, null!);

      var connections = await CreateService().Validate(new TransformalizeRequest("browse"));
      Assert.IsNotNull(connections.Part);
      StringAssert.Contains(connections.Part.Arrangement.Text, "/tenant/t/report/browse?t-con=warehouse");

      const string selection = "?t-con=warehouse&t-page=3&name=A%26B";
      context.Request.QueryString = new QueryString(selection);
      var tables = await CreateService().Validate(new TransformalizeRequest("browse"));
      var tableListUrl = "/tenant/t/report/browse" + selection;
      Assert.IsNotNull(tables.Part);
      StringAssert.Contains(tables.Part.Arrangement.Text, $"name=A%26B&amp;{tableLink}");
      StringAssert.Contains(tables.Part.Arrangement.Text, $"ReturnUrl={Uri.EscapeDataString(tableListUrl)}");
      Assert.AreEqual("/tenant/t/report/browse", tables.BreadCrumbs.Single().Url);

      var tableName = provider == "sqlite" ? "Orders" : "dbo.Orders";
      context.Request.QueryString = QueryString.Create("t-con", "warehouse").Add("t-tab", tableName).Add("ReturnUrl", tableListUrl);
      var table = await CreateService().Validate(new TransformalizeRequest("browse"));
      Assert.IsTrue(table.Editable);
      Assert.IsNotNull(table.Part);
      Assert.AreEqual("Orders", new Process(table.Part.Arrangement.Text).Entities.Single().Name);
      Assert.AreEqual(tableListUrl, table.BreadCrumbs[1].Url);
   }

   [DataTestMethod]
   [DataRow("elasticsearch", "search")]
   [DataRow("elasticsearch", "output")]
   [DataRow("solr", "search")]
   [DataRow("solr", "output")]
   public async Task SearchBrowseOpensAndSavesTheConfiguredTarget(string provider, string connectionName) {
      const string target = "orders.2026";
      var context = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, "Administrator")])) };
      context.Request.PathBase = "/tenant";
      context.Request.Path = "/t/report/browse";
      var connection = new Connection {
         Name = connectionName, Provider = provider, Password = "test-password", Browse = true,
         Index = provider == "elasticsearch" ? target : string.Empty,
         Core = provider == "solr" ? target : string.Empty
      };
      var settings = new Mock<ISettingsService>();
      settings.SetupGet(s => s.Process).Returns(new Process { Connections = [connection] });
      settings.SetupGet(s => s.Connections).Returns(new Dictionary<string, Connection> { [connection.Name] = connection });
      var loader = new Mock<IArrangementLoadService>();
      loader.Setup(s => s.LoadForReportAsync(It.IsAny<ContentItem>(), null!)).ReturnsAsync((ContentItem item, string _) =>
         new Process(item.Get<TransformalizeReportPart>(nameof(TransformalizeReportPart)).Arrangement.Text) { Status = 200 });
      var schema = new Mock<ISchemaService>();
      var targetSchema = new Schema {
         Entities = [new Entity { Name = target, Fields = [
            new Field { Name = "message", Sortable = "true", SortField = "message_sort" },
            new Field { Name = "message_sort", Input = false, Output = false, Export = "false", Sortable = "true" },
            new Field { Name = "score", Type = "int", Sortable = "true" },
            new Field { Name = "notes", Sortable = "false" }
         ] }]
      };
      if (provider == "solr") {
         targetSchema.Entities[0].Fields.Add(new Field { Name = "_version_" });
         schema.Setup(s => s.GetSolrCoreSchemaAsync(connection, context.RequestAborted)).ReturnsAsync(targetSchema);
      } else {
         schema.Setup(s => s.GetElasticsearchIndexSchemaAsync(connection, context.RequestAborted)).ReturnsAsync(targetSchema);
      }
      var savedItem = new ContentItem { ContentItemId = "saved-search-report" };
      var contentManager = new Mock<IContentManager>();
      contentManager.Setup(manager => manager.NewAsync("TransformalizeReport")).ReturnsAsync(savedItem);
      var accessor = new HttpContextAccessor { HttpContext = context };
      ReportService CreateService() => new(loader.Object, null!, Mock.Of<IArrangementService>(), accessor,
         settings.Object, new ParameterService(accessor), schema.Object, contentManager.Object, null!, null!);

      var connections = await CreateService().Validate(new TransformalizeRequest("browse"));
      Assert.IsTrue(connections.Valid);
      Assert.AreEqual("Connections", connections.Process.Name);
      var connectionList = connections.Process.Entities.Single();
      Assert.AreEqual("Database, File, Index, or Core", connectionList.Fields.Single(field => field.Name == "Database").Label);
      var row = connectionList.Rows.Single(row => (string)row["Provider"] == provider);
      Assert.AreEqual(target, row["Database"]);
      var link = (string)row["Name"];
      var listUrl = "/tenant/t/report/browse";
      Assert.AreEqual($"<a href=\"{listUrl}?t-con={connectionName}\">{connectionName}</a>", link);
      schema.VerifyNoOtherCalls();

      context.Request.QueryString = QueryString.Create(ReportQuery.BrowseConnection, connectionName);
      var selected = await CreateService().Validate(new TransformalizeRequest("browse"));
      Assert.IsTrue(selected.Valid);
      Assert.IsTrue(selected.Editable);
      var entity = selected.Process.Entities.Single();
      Assert.AreEqual(target, entity.Name);
      Assert.AreEqual("message_sort", entity.GetField("message").SortField);
      Assert.IsFalse(entity.GetField("message_sort").Output);
      var selectedConnection = selected.Process.Connections.Single(c => c.Name == connection.Name);
      Assert.AreEqual(target, provider == "solr" ? selectedConnection.Core : selectedConnection.Index);
      Assert.IsFalse(entity.Fields.Any(field => field.Name == "_version_"));
      Assert.AreEqual("internal", selected.Process.GetOutputConnection().Provider);
      Assert.IsFalse(selected.Part!.Arrangement.Text.Contains(connection.Password, StringComparison.Ordinal));
      Assert.AreEqual(listUrl, selected.BreadCrumbs.Single().Url);

      context.Request.QueryString = context.Request.QueryString.Add(ReportQuery.BrowseSave, "true");
      await CreateService().Validate(new TransformalizeRequest("browse"));
      var savedArrangement = savedItem.Get<TransformalizeReportPart>(nameof(TransformalizeReportPart)).Arrangement.Text;
      Assert.IsFalse(savedArrangement.Contains(connection.Password, StringComparison.Ordinal));
      var savedFields = XDocument.Parse(savedArrangement).Descendants("fields").Single().Elements("add")
         .ToDictionary(field => (string)field.Attribute("name")!);
      Assert.IsNull(savedFields["message"].Attribute("sortable"));
      Assert.IsNull(savedFields["score"].Attribute("sortable"));
      Assert.AreEqual("false", (string?)savedFields["notes"].Attribute("sortable"));
      Assert.AreEqual("true", (string?)savedFields["message_sort"].Attribute("sortable"));
      var savedProcess = new Process(savedArrangement);
      var savedConnection = savedProcess.Connections.Single(c => c.Name == connection.Name);
      Assert.AreEqual(target, provider == "solr" ? savedConnection.Core : savedConnection.Index);
      Assert.AreEqual(global::Transformalize.Constants.DefaultSetting, savedConnection.Provider);
      var savedEntity = savedProcess.Entities.Single();
      Assert.AreEqual("true", savedEntity.GetField("message").Sortable);
      Assert.AreEqual("message_sort", savedEntity.GetField("message").SortField);
      Assert.AreEqual("true", savedEntity.GetField("score").Sortable);
      Assert.AreEqual("false", savedEntity.GetField("notes").Sortable);
      Assert.IsFalse(savedEntity.GetField("message_sort").Output);
      Assert.AreEqual(target, provider == "solr" ? connection.Core : connection.Index);
   }

   [DataTestMethod]
   [DataRow("elasticsearch", true, "orders.2026", "other")]
   [DataRow("elasticsearch", true, "orders.2026", "*")]
   [DataRow("elasticsearch", false, "orders.2026", "orders.2026")]
   [DataRow("elasticsearch", true, "", null)]
   [DataRow("elasticsearch", true, "orders-*", null)]
   [DataRow("solr", true, "crime.2026", "other")]
   [DataRow("solr", false, "crime.2026", "crime.2026")]
   [DataRow("solr", true, "", null)]
   [DataRow("solr", true, "../crime", null)]
   public async Task SearchBrowseRejectsUnconfiguredTargetsBeforeReadingSchema(string provider, bool browse, string target, string? selection) {
      var context = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, "Administrator")])) };
      context.Request.QueryString = QueryString.Create(ReportQuery.BrowseConnection, "search");
      if (selection != null) {
         context.Request.QueryString = context.Request.QueryString.Add(ReportQuery.BrowseTable, selection);
      }
      var connection = new Connection { Name = "search", Provider = provider, Index = target, Core = target, Browse = browse };
      var settings = new Mock<ISettingsService>();
      settings.SetupGet(s => s.Connections).Returns(new Dictionary<string, Connection> { [connection.Name] = connection });
      var arrangements = new Mock<IArrangementService>();
      var schema = new Mock<ISchemaService>(MockBehavior.Strict);
      var accessor = new HttpContextAccessor { HttpContext = context };
      var service = new ReportService(null!, null!, arrangements.Object, accessor, settings.Object,
         new ParameterService(accessor), schema.Object, null!, null!, null!);
      var request = new TransformalizeRequest("browse");

      var response = await service.Validate(request);

      Assert.IsTrue(response.Fails());
      arrangements.Verify(s => s.SetupNotFoundResponse(request, response), Times.Once);
      schema.VerifyNoOtherCalls();
   }

   [TestMethod]
   public async Task EditorWithGlobalJavaScriptStillReturnsReportFragments() {
      var report = CreateReport();
      report.Editable = true;
      report.Process.Scripts.Add(new Script { Global = true, Language = "js", Content = "function lightbox() {}" });
      var service = new Mock<IReportService>();
      service.Setup(s => s.Validate(It.IsAny<TransformalizeRequest>())).ReturnsAsync(report);
      var context = new DefaultHttpContext();
      context.Request.Path = "/t/report/demo";
      context.Request.QueryString = QueryString.Create("t-edit", "h.order_id~r.T").Add("r", "Filter");
      context.Request.Headers["HX-Request"] = "true";
      context.Request.Headers["HX-Target"] = "tfl-report";

      var result = await CreateController(service, context).Index("demo");

      Assert.IsInstanceOfType<PartialViewResult>(result);
      var model = (ReportViewModel)((PartialViewResult)result).Model!;
      Assert.IsTrue(model.IsEditing);
      var nextPage = model.NavigationUrl("t-page", "2");
      StringAssert.Contains(nextPage, "t-edit=h.order_id~r.T");
      var query = QueryHelpers.ParseQuery(nextPage.Split('?')[1]);
      Assert.AreEqual("Filter", query["r"].ToString());
      Assert.AreEqual("true", context.Response.Headers["X-Transformalize-Report"].ToString());
   }

   [TestMethod]
   public void HideTakesPrecedenceOverStaleFieldEditsInTheQuery() {
      var context = new DefaultHttpContext();
      context.Request.QueryString = QueryString.Create("t-edit", "h.C.T~s.T.N~f1.T~f2.T~ta.C~e.T~o.N.T.C");
      var service = new ReportService(null!, null!, null!, new HttpContextAccessor { HttpContext = context },
         null!, Mock.Of<IParameterService>(), null!, null!, null!, null!);
      var process = new global::Transformalize.ConfigurationFacade.Process("""
         <cfg><entities><add name="rows"><fields>
            <add name="Created" type="datetime" />
            <add name="Title" type="string" />
            <add name="Name" type="string" />
         </fields></add></entities></cfg>
         """);

      service.ModifyProcess(process);

      var fields = process.Entities[0].Fields;
      CollectionAssert.AreEqual(new[] { "Created", "Title", "Name" }, fields.Select(field => field.Name).ToArray());
      foreach (var field in fields.Take(2)) {
         Assert.AreEqual("false", field.Output);
         Assert.AreEqual("false", field.Export);
         Assert.IsTrue(string.IsNullOrEmpty(field.Parameter));
      }
      Assert.AreEqual("search", fields[2].Parameter);
   }

   [DataTestMethod]
   [DataRow("r.T.H.Missing~h.H~o.T.N", true)]
   [DataRow("", false)]
   [DataRow("r.T~h.H..N", false)]
   public async Task OnlyTheEditorPayloadCanEditSelectedVisibleFields(string edits, bool applyingEdits) {
      var context = new DefaultHttpContext();
      context.Request.QueryString = new QueryString("?edit=1&r=N&h=N");
      if (edits.Length > 0) {
         context.Request.QueryString = context.Request.QueryString.Add("t-edit", edits);
      }
      var item = CreateReport().ContentItem;
      item.Alter<TransformalizeReportPart>(part => part.Arrangement.Text = """
         <cfg><entities><add name="rows"><fields>
            <add name="Title" raw="false" />
            <add name="Hidden" raw="false" />
            <add name="Name" raw="false" />
            <add name="Existing" raw="true" />
         </fields></add></entities></cfg>
         """);
      Assert.IsNotNull(item);
      var arrangements = new Mock<IArrangementService>();
      arrangements.Setup(service => service.GetByIdOrAliasAsync("demo")).ReturnsAsync(item);
      arrangements.Setup(service => service.CanAccess(item)).ReturnsAsync(true);
      var load = new Mock<IArrangementLoadService>();
      load.Setup(service => service.LoadForReportAsync(item, null!))
         .ReturnsAsync(() => new Process(item.Get<TransformalizeReportPart>(nameof(TransformalizeReportPart)).Arrangement.Text) { Status = 200 });
      var reportService = new ReportService(load.Object, null!, arrangements.Object, new HttpContextAccessor { HttpContext = context },
         null!, Mock.Of<IParameterService>(), null!, null!, null!, null!);

      var response = await reportService.Validate(new TransformalizeRequest("demo"));

      Assert.IsTrue(response.Valid);
      Assert.IsTrue(response.Editable);
      var names = response.Process.Entities[0].Fields.Where(field => !field.System).Select(field => field.Name).ToArray();
      var fields = response.Process.Entities[0].Fields.ToDictionary(field => field.Name);
      Assert.AreEqual(applyingEdits, fields["Title"].Raw);
      Assert.IsFalse(fields["Hidden"].Raw);
      Assert.AreEqual(!applyingEdits, fields["Hidden"].Output);
      Assert.IsFalse(fields["Name"].Raw);
      Assert.IsTrue(fields["Existing"].Raw);
      CollectionAssert.AreEqual(applyingEdits ? new[] { "Hidden", "Existing", "Title", "Name" }
         : new[] { "Title", "Hidden", "Name", "Existing" }, names);
   }

   [TestMethod]
   public void CompactEditorStateDecodesEscapedFieldIds() {
      var context = new DefaultHttpContext();
      context.Request.QueryString = QueryString.Create("t-edit", "r.A-002eB_C-002dD-007e-007c-0020-00e9-d83d-de80");

      var state = ReportEdits.Read(context.Request.Query);

      CollectionAssert.AreEqual(new[] { "A.B_C-D~| é🚀" }, state?.Groups["r"]);
   }

   [TestMethod]
   public async Task ReportParameterBindingSkipsReservedControlsAndKeepsFieldNames() {
      const string arrangement = """
         <cfg>
            <parameters><add name="r" /><add name="c" /><add name="t" /></parameters>
            <entities><add name="rows"><fields>
               <add name="size" parameter="search" />
               <add name="ReturnUrl" parameter="search" />
            </fields></add></entities>
         </cfg>
         """;
      var context = new DefaultHttpContext();
      context.Request.QueryString = new QueryString("?T-EDIT=r.T&t-size=50&t-con=warehouse&t-future=control&r=Filter&size=Large&c=Red&t=Orders&ReturnUrl=example");
      var accessor = new HttpContextAccessor { HttpContext = context };
      var parameters = new ParameterService(accessor).GetParameters();
      var modifier = new Mock<ITransformalizeParametersModifier>();
      modifier.Setup(service => service.ModifyAsync(arrangement, It.IsAny<long>(), It.Is<IDictionary<string, string>>(values =>
         values.Count == 5 && values["r"] == "Filter" && values["size"] == "Large" && values["c"] == "Red" &&
         values["t"] == "Orders" && values["ReturnUrl"] == "example"),
         It.IsAny<CancellationToken>())).ReturnsAsync(arrangement);
      var configuration = new OrchardConfigurationContainer(
         new CombinedLogger<OrchardConfigurationContainer>(NullLogger<OrchardConfigurationContainer>.Instance, new MemoryLogger(global::Transformalize.Contracts.LogLevel.Debug)),
         modifier.Object, null!, accessor);

      await using var scope = await configuration.CreateScopeAsync(arrangement, CreateReport().ContentItem!, parameters);
      var process = scope.Resolve<Process>();

      Assert.AreEqual("Filter", process.Parameters.Single(p => p.Name == "r").Value);
      Assert.AreEqual("Large", process.Parameters.Single(p => p.Name == "size").Value);
      Assert.AreEqual("Red", process.Parameters.Single(p => p.Name == "c").Value);
      Assert.AreEqual("Orders", process.Parameters.Single(p => p.Name == "t").Value);
      Assert.AreEqual("example", process.Parameters.Single(p => p.Name == "ReturnUrl").Value);
      Assert.AreEqual("50", parameters["t-size"]);
      modifier.VerifyAll();
   }

   [DataTestMethod]
   [DataRow("", "_term", "0")]
   [DataRow("5.6.16", "_term", "0")]
   [DataRow("6.0.0", "_key", "0")]
   [DataRow("8.12.0", "_key", "{\"value\":0}")]
   public async Task ElasticsearchReaderChoosesTheOrderForGeneratedFacets(string version, string expectedOrder, string totalHits) {
      var arrangement = $"""
         <cfg name="FacetOrder">
            <connections>
               <add name="input" provider="elasticsearch" index="orders" version="{version}" />
            </connections>
            <entities>
               <add name="Orders" page="1" size="5">
                  <fields>
                     <add name="category" parameter="facet" />
                     <add name="status" parameter="facets" />
                     <add name="priority" parameter="facet" />
                     <add name="title" parameter="search" />
                  </fields>
                  <filter><add field="priority" type="facet" value="*" order-by="_count" order="desc" /></filter>
               </add>
            </entities>
         </cfg>
         """;
      var memoryLogger = new MemoryLogger(global::Transformalize.Contracts.LogLevel.Debug);
      var logger = new CombinedLogger<OrchardConfigurationContainer>(NullLogger<OrchardConfigurationContainer>.Instance, memoryLogger);
      var configuration = new OrchardConfigurationContainer(logger, null!, null!, new HttpContextAccessor());

      await using var scope = await configuration.CreateScopeAsync(arrangement, CreateReport().ContentItem!,
         new Dictionary<string, string>(), validateParameters: false);
      var process = scope.Resolve<Process>();

      Assert.IsFalse(process.Errors().Any(), string.Join(System.Environment.NewLine, process.Errors()));
      var entity = process.Entities.Single();
      var category = entity.Filter.Single(filter => filter.Field == "category" && filter.Type == "facet");
      var status = entity.Filter.Single(filter => filter.Field == "status" && filter.Type == "facet");
      Assert.IsTrue(string.IsNullOrEmpty(category.OrderBy));
      Assert.IsTrue(string.IsNullOrEmpty(status.OrderBy));
      Assert.IsTrue(process.Parameters.Single(parameter => parameter.Name == "status").Multiple);
      var priority = entity.Filter.Single(filter => filter.Field == "priority" && filter.Type == "facet");
      Assert.IsTrue(string.IsNullOrEmpty(entity.Filter.Single(filter => filter.Field == "title" && filter.Type == "search").OrderBy));

      var response = $$$"""{"hits":{"total":{{{totalHits}}},"hits":[]}}""";
      var transport = new DistributedTransport(new TransportConfiguration(new SingleNodePool(new Uri("http://localhost:9200")),
         new InMemoryRequestInvoker(Encoding.UTF8.GetBytes(response))));
      var input = new InputContext(new PipelineContext(memoryLogger, process, entity));
      var reader = new ElasticReader(input, input.InputFields, transport, new RowFactory(input.RowCapacity, entity.IsMaster, false),
         global::Transformalize.ReadFrom.Input);

      Assert.AreEqual(0, (await reader.ReadAsync().ToArrayAsync()).Length);

      using var query = JsonDocument.Parse(entity.Query);
      var aggregations = query.RootElement.GetProperty("aggs");
      JsonElement Order(Filter filter) => aggregations.GetProperty(filter.Key).GetProperty("terms").GetProperty("order");
      Assert.AreEqual("asc", Order(category).GetProperty(expectedOrder).GetString());
      Assert.AreEqual("asc", Order(status).GetProperty(expectedOrder).GetString());
      Assert.AreEqual("desc", Order(priority).GetProperty("_count").GetString());
   }

   [DataTestMethod]
   [DataRow("""<parameters><add name="T-EDIT" /></parameters>""")]
   [DataRow("""<parameters><add name="t-future" /></parameters>""")]
   [DataRow("""<entities><add name="rows"><fields><add name="T-Tab" parameter="search" /></fields></add></entities>""")]
   [DataRow("""<entities><add name="rows"><fields><add name="t-custom" parameter="facets" /></fields></add></entities>""")]
   public async Task ReportArrangementValidationRejectsTheReservedParameterName(string configurationXml) {
      var context = new HttpContextAccessor { HttpContext = new DefaultHttpContext() };
      var configuration = new OrchardConfigurationContainer(
         new CombinedLogger<OrchardConfigurationContainer>(NullLogger<OrchardConfigurationContainer>.Instance, new MemoryLogger(global::Transformalize.Contracts.LogLevel.Debug)),
         null!, null!, context);

      await using var scope = await configuration.CreateScopeAsync($"<cfg>{configurationXml}</cfg>", CreateReport().ContentItem!,
         new Dictionary<string, string>(), validateParameters: false);

      StringAssert.Contains(string.Join(" ", scope.Resolve<Process>().Errors()), "uses the reserved 't-' prefix");
   }

   [DataTestMethod]
   [DataRow("map")]
   [DataRow("calendar")]
   public async Task DisplayModesRetainTenantPathsAndCanonicalFilters(string mode) {
      var report = CreateReport();
      report.Process.Mode = mode;
      var service = new Mock<IReportService>();
      service.Setup(s => s.Validate(It.IsAny<TransformalizeRequest>())).ReturnsAsync(report);
      var settings = new Mock<ISettingsService>();
      settings.SetupGet(s => s.Settings).Returns(new TransformalizeSettings { MapBoxToken = "fixture-token" });
      var logger = new CombinedLogger<ReportController>(NullLogger<ReportController>.Instance, new MemoryLogger(global::Transformalize.Contracts.LogLevel.Debug));
      var context = new DefaultHttpContext();
      context.Request.PathBase = "/tenant";
      context.Request.Path = $"/t/report/{mode}/demo";
      context.Request.QueryString = new QueryString("?Category=A&Category=B");
      Controller controller = mode == "map" ? new MapController(service.Object, settings.Object, logger)
         : new CalendarController(service.Object, settings.Object, logger);
      controller.ControllerContext = new ControllerContext { HttpContext = context };

      var result = mode == "map" ? await ((MapController)controller).Index("demo") : await ((CalendarController)controller).Index("demo");
      var model = (ReportViewModel)((ViewResult)result).Model!;

      Assert.AreEqual($"/tenant/t/report/{mode}/demo", model.ReportPath);
      var query = QueryHelpers.ParseQuery(model.NavigationUrl("t-page", "2").Split('?')[1]);
      CollectionAssert.AreEqual(new[] { "A", "B" }, query["Category"].ToArray());
      service.Verify(s => s.RunAsync(report.Process, null, context.RequestAborted), Times.Once);
   }

   [TestMethod]
   public async Task ChartsUseTheSameReportNavigationModel() {
      var model = CreateModel("?Category=A&Category=B");
      model.Process.Mode = "chart";
      var service = new Mock<IChartService>();
      service.Setup(s => s.GetReportViewModelAsync("demo")).ReturnsAsync(new ChartViewModel { ReportViewModel = model });
      var context = new DefaultHttpContext();
      context.Request.PathBase = "/tenant";
      context.Request.Path = "/t/report/chart/demo";
      var controller = new ChartController(service.Object) { ControllerContext = new ControllerContext { HttpContext = context } };

      var result = (ViewResult)await controller.Index("demo");

      Assert.AreSame(model, result.Model);
      Assert.AreEqual("/tenant/t/report/chart/demo", model.ReportPath);
      Assert.IsTrue(model.NavigationUrl("t-chart-type", "bar").Contains("Category=A&Category=B"));
   }

   [TestMethod]
   public void NavigationPreservesRepeatedFiltersAndTenantPath() {
      var model = CreateModel("?Category=A&Category=B&Name=A%26B&t-sort=0d&t-page=3");
      var url = model.NavigationUrl("t-page", "4");
      Assert.IsTrue(url.StartsWith("/tenant/t/report/demo?"));
      var query = QueryHelpers.ParseQuery(url[(url.IndexOf('?') + 1)..]);
      CollectionAssert.AreEqual(new[] { "A", "B" }, query["Category"].ToArray());
      Assert.AreEqual("A&B", query["Name"].ToString());
      Assert.AreEqual("0d", query["t-sort"].ToString());
      Assert.AreEqual("4", query["t-page"].ToString());
      Assert.IsFalse(QueryHelpers.ParseQuery(model.NavigationUrl("t-size", "50", true).Split('?')[1]).ContainsKey("t-page"));
      Assert.IsFalse(QueryHelpers.ParseQuery(model.NavigationUrl("t-page", "1").Split('?')[1]).ContainsKey("t-page"));
   }

   [TestMethod]
   public void NavigationDropsWildcardValuesFromExistingUrlsAndRetainsRealFilters() {
      var model = CreateModel("?t-sort=Id.d&t-size=25&day=*&dayofweek=%2A&hour=*&district=*&beat=*&grid=*&ucr_ncic_code=*&geojson-color=*&Category=A&Category=*&Category=B&Name=Ada%2A&Empty=");
      var query = QueryHelpers.ParseQuery(model.NavigationUrl("t-page", "2").Split('?')[1]);

      foreach (var name in new[] { "day", "dayofweek", "hour", "district", "beat", "grid", "ucr_ncic_code", "geojson-color", "Empty" }) {
         Assert.IsFalse(query.ContainsKey(name), name);
      }
      CollectionAssert.AreEqual(new[] { "A", "B" }, query["Category"].ToArray());
      Assert.AreEqual("Ada*", query["Name"].ToString());
      Assert.AreEqual("Id.d", query["t-sort"].ToString());
      Assert.AreEqual("25", query["t-size"].ToString());
      Assert.AreEqual("2", query["t-page"].ToString());
      Assert.IsFalse(QueryHelpers.ParseQuery(model.NavigationUrl("district", "*").Split('?')[1]).ContainsKey("district"));
   }

   [TestMethod]
   public async Task FailedValidationKeepsItsOriginalActionResult() {
      var report = CreateReport();
      report.Valid = false;
      report.ActionResult = new ForbidResult();
      var service = new Mock<IReportService>();
      service.Setup(s => s.Validate(It.IsAny<TransformalizeRequest>())).ReturnsAsync(report);
      var context = new DefaultHttpContext();
      context.Request.Headers["HX-Request"] = "true";
      var result = await CreateController(service, context).Index("demo");
      Assert.AreSame(report.ActionResult, result);
      service.Verify(s => s.RunAsync(It.IsAny<Process>(), It.IsAny<StreamWriter>(), It.IsAny<CancellationToken>()), Times.Never);
   }

   private static ReportController CreateController(Mock<IReportService> service, HttpContext context) =>
      new(service.Object, Mock.Of<ISlugService>(), new CombinedLogger<ReportController>(NullLogger<ReportController>.Instance, new MemoryLogger(global::Transformalize.Contracts.LogLevel.Debug)), Mock.Of<ISettingsService>(s => s.Settings == new TransformalizeSettings())) {
         ControllerContext = new ControllerContext { HttpContext = context }
      };

   private static ReportViewModel CreateModel(string query) {
      var report = CreateReport();
      var parameters = new QueryCollection(QueryHelpers.ParseQuery(query).ToDictionary(p => p.Key, p => p.Value));
      return new ReportViewModel(report.Process, report.ContentItem!, parameters, "demo") { ReportPath = "/tenant/t/report/demo", Settings = new TransformalizeSettings { DefaultPageSizes = "20,25,50,100" } };
   }

   private static TransformalizeResponse<TransformalizeReportPart> CreateReport() {
      var item = new ContentItem { ContentItemId = "demo" };
      item.Weld(new TitlePart { Title = "Demo" });
      item.Weld(new TransformalizeReportPart());
      var process = new Process { Name = "demo", Mode = "report", Status = 200 };
      process.Entities.Add(new Entity { Name = "rows" });
      return new TransformalizeResponse<TransformalizeReportPart> { ContentItem = item, Process = process, Valid = true };
   }
}
