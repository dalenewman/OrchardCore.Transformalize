using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using OrchardCore.Alias.Models;
using OrchardCore.ContentManagement;
using OrchardCore.Data;
using OrchardCore.Title.Models;
using System.Net;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Transformalize.Configuration;
using Transformalize.Extensions;
using TransformalizeModule.Models;
using TransformalizeModule.Services.Contracts;
using YesSql;

namespace TransformalizeModule.Services {

   public class ReportService : IReportService {

      private readonly IArrangementLoadService _loadService;
      private readonly IArrangementStreamService _streamService;
      private readonly IArrangementService _arrangementService;
      private readonly IHttpContextAccessor _httpContextAccessor;
      private readonly ISettingsService _settings;
      private readonly ISchemaService _schemaService;
      private readonly IContentManager _contentManager;
      private readonly IDictionary<string, string> _parameters;
      private readonly IDbConnectionAccessor _dbConnectionAccessor;
      private readonly IStore _store;

      public ReportService(
         IArrangementLoadService loadService,
         IArrangementStreamService streamService,
         IArrangementService arrangementService,
         IHttpContextAccessor httpContextAccessor,
         ISettingsService settings,
         IParameterService parameterService,
         ISchemaService schemaService,
         IContentManager contentManager,
         IDbConnectionAccessor dbConnectionAccessor,
         IStore store
      ) {
         _loadService = loadService;
         _streamService = streamService;
         _arrangementService = arrangementService;
         _httpContextAccessor = httpContextAccessor;
         _settings = settings;
         _schemaService = schemaService;
         _contentManager = contentManager;
         _parameters = parameterService.GetParameters();
         _dbConnectionAccessor = dbConnectionAccessor;
         _store = store;
      }

      public async Task<bool> CanAccess(ContentItem contentItem) {
         return await _arrangementService.CanAccess(contentItem);
      }

      public async Task<ContentItem?> GetByIdOrAliasAsync(string? idOrAlias) {
         return await _arrangementService.GetByIdOrAliasAsync(idOrAlias);
      }

      public async Task<Process> LoadForStreamAsync(ContentItem contentItem) {
         return await _loadService.LoadForStreamAsync(contentItem);
      }

      public async Task<Process> LoadForReportAsync(ContentItem contentItem, string? format = null) {
         return await _loadService.LoadForReportAsync(contentItem, format);
      }

      public async Task<Process> LoadForBatchAsync(ContentItem contentItem) {
         return await _loadService.LoadForBatchAsync(contentItem);
      }

      public async Task<Process> LoadForMapAsync(ContentItem contentItem) {
         return await _loadService.LoadForMapAsync(contentItem);
      }

      public async Task<Process> LoadForMapStreamAsync(ContentItem contentItem) {
         return await _loadService.LoadForMapStreamAsync(contentItem);
      }

      public async Task<Process> LoadForChartAsync(ContentItem contentItem) {
         return await _loadService.LoadForChartAsync(contentItem);
      }

      public async Task<Process> LoadForCalendarAsync(ContentItem contentItem) {
         return await _loadService.LoadForCalendarAsync(contentItem);
      }

      public async Task<Process> LoadForCalendarStreamAsync(ContentItem contentItem) {
         return await _loadService.LoadForCalendarStreamAsync(contentItem);
      }

      public async Task RunAsync(Process process, StreamWriter? streamWriter, CancellationToken token = default) {
         await _streamService.RunAsync(process, streamWriter, token);
      }

      public async Task<TransformalizeResponse<TransformalizeReportPart>> Validate(TransformalizeRequest request) {

         var response = new TransformalizeResponse<TransformalizeReportPart>(request.Format) {
            ContentItem = await GetByIdOrAliasAsync(request.ContentItemId)
         };

         bool authorized = false;

         if (response.ContentItem == null) {

            if (_httpContextAccessor.HttpContext!.User.IsInRole("Administrator")) {

               var req = _httpContextAccessor.HttpContext.Request;
               var browsePath = req.PathBase.Add(req.Path).ToString();

               if (TryConnection(out Connection connection)) {

                  response.BreadCrumbs.Add(new BreadCrumb("Browse", browsePath));

                  if (connection.Provider is "elasticsearch" or "solr") {
                     if (!await PrepareSearchReportAsync(request, response, connection)) {
                        return response;
                     }
                  } else if (TryTable(out string schema, out string table)) {
                     if (TryBrowseReturnUrl(out string returnUrl)) {
                        response.BreadCrumbs.Add(new BreadCrumb(connection.Name, returnUrl));
                     } else {
                        response.BreadCrumbs.Add(new BreadCrumb(connection.Name, QueryHelpers.AddQueryString(browsePath, ReportQuery.BrowseConnection, connection.Name)));
                     }
                     await PrepareTableAsync(response, connection, schema, table, fields: null);
                     response.Editable = true;
                  } else {
                     PrepareTables(response, connection, $"{browsePath}{req.QueryString}");
                  }

               } else {
                  response.BreadCrumbs.Add(new BreadCrumb("Browse", browsePath));
                  PrepareConnections(response, $"{browsePath}{req.QueryString}");
               }

            } else {
               SetupNotFoundResponse(request, response);
               return response;
            }

         } else {

            authorized = await CanAccess(response.ContentItem);
            if (request.Secure && !authorized) {
               SetupPermissionsResponse(request, response);
               return response;
            }

            response.Part = response.ContentItem.Get<TransformalizeReportPart>(nameof(TransformalizeReportPart));
            if (response.Part == null) {
               SetupWrongTypeResponse(request, response);
               return response;
            }

         }

         // allow authorized users to mess with existing reports, but not save their edits (yet)
         if (authorized && !response.BreadCrumbs.Any() && request.Mode.In("default", "stream")) {
            response.Editable = true;
            var part = response.Part!;
            var process = new Transformalize.ConfigurationFacade.Process(part.Arrangement.Text);
            ModifyProcess(process);
            part.Arrangement.Text = process.Serialize();
         }

         var contentItem = response.ContentItem ?? throw new InvalidOperationException("A report content item is required to load the arrangement.");
         switch (request.Mode) {
            case "chart":
               response.Process = await LoadForChartAsync(contentItem);
               break;
            case "calendar":
               response.Process = await LoadForCalendarAsync(contentItem);
               break;
            case "stream-calendar":
               response.Process = await LoadForCalendarStreamAsync(contentItem);
               break;
            case "map":
               response.Process = await LoadForMapAsync(contentItem);
               break;
            case "stream-map":
               response.Process = await LoadForMapStreamAsync(contentItem);
               break;
            case "stream":
               response.Process = await LoadForStreamAsync(contentItem);
               break;
            default:
               response.Process = await LoadForReportAsync(contentItem, request.Format);
               break;
         }

         if (response.Process.Status != 200) {
            SetupLoadErrorResponse(request, response);
            return response;
         }

         if (request.ValidateParameters && !response.Process.Parameters.All(p => p.Valid)) {
            SetupInvalidParametersResponse(request, response);
            return response;
         }

         response.Valid = true;
         return response;
      }

      private bool TryTable(out string schema, out string table) {
         schema = string.Empty;
         table = string.Empty;
         if (_parameters.TryGetValue(ReportQuery.BrowseTable, out var selection) && !string.IsNullOrWhiteSpace(selection)) {
            table = selection.Trim();
            if (table.Contains('.')) {
               // handle schema.table format
               var parts = table.Split('.');
               if (parts.Length == 2) {
                  schema = parts[0].Trim(); // take the schema name
                  table = parts[1].Trim(); // take the table/view name
               }
            }
            return true;
         }
         return false;
      }

      private bool TryConnection(out Connection connection) {
         connection = new Connection();
         if (_parameters.TryGetValue(ReportQuery.BrowseConnection, out var name)) {
            if (_settings.Connections.TryGetValue(name, out var configuredConnection)) {
               connection = configuredConnection;
            } else if (name == Common.OrchardConnectionName) {
               using (var cn = _dbConnectionAccessor.CreateConnection()) {
                  connection.ConnectionString = cn.ConnectionString;
                  connection.Name = Common.OrchardConnectionName;
                  connection.Provider = _store.Configuration.SqlDialect.Name.ToLower();
                  if (connection.Provider == "sqlite") {
                     connection.File = cn.Database;
                  } else if (connection.Provider == "postgresql") {
                     connection.Enclose = true; // orchard encloses it's objects, requiring case sensativity and double quotes
                  }
               }
            } else {
               return false;
            }
            return true;
         }
         return false;
      }

      public void SetupInvalidParametersResponse<TPart>(TransformalizeRequest request, TransformalizeResponse<TPart> response) {
         _arrangementService.SetupInvalidParametersResponse(request, response);
      }

      public void SetupPermissionsResponse<TPart>(TransformalizeRequest request, TransformalizeResponse<TPart> response) {
         _arrangementService.SetupPermissionsResponse(request, response);
      }

      public void SetupNotFoundResponse<TPart>(TransformalizeRequest request, TransformalizeResponse<TPart> response) {
         _arrangementService.SetupNotFoundResponse(request, response);
      }

      public void SetupLoadErrorResponse<TPart>(TransformalizeRequest request, TransformalizeResponse<TPart> response) {
         _arrangementService.SetupLoadErrorResponse(request, response);
      }

      public void SetupWrongTypeResponse<T1>(TransformalizeRequest request, TransformalizeResponse<T1> response) {
         _arrangementService.SetupWrongTypeResponse(request, response);
      }

      public void SetupCustomErrorResponse<TPart>(TransformalizeRequest request, TransformalizeResponse<TPart> response, string error) {
         _arrangementService.SetupCustomErrorResponse(request, response, error);
      }

      private void PrepareConnections(TransformalizeResponse<TransformalizeReportPart> response, string currentUrl) {

         currentUrl = new Flurl.Url(currentUrl)
            .RemoveQueryParams(ReportQuery.BrowseConnection, ReportQuery.BrowseTable, Common.ReturnUrlName, ReportQuery.BrowseSave);

         // Create Connections Browser
         response.ContentItem = new ContentItem();
         response.Part = new TransformalizeReportPart();

         // Create a connections arrangement from settings
         var process = new Process { Name = "Connections", ReadOnly = true };
         process.Connections.Add(new Connection {
            Name = "input",
            Provider = "internal"
         });
         process.Connections.Add(new Connection {
            Name = "output",
            Provider = "internal"
         });
         process.Entities.Add(new Entity {
            Name = "Connections",
            Alias = "Browse",
            Input = "input",
            Fields = new List<Field> {
               new Field {
                  Name = "Name",
                  Type = "string",
                  Length= "128",
                  Sortable = "false",
                  Raw = true,
               },
               new Field {
                  Name = "Provider",
                  Type = "string",
                  Length = "128",
                  Sortable = "false"
               },
               new Field {
                  Name = "Database",
                  Label = "Database, File, Index, or Core",
                  Type = "string",
                  Length = "128",
                  Sortable = "false"
               }
            }
         });

         process.Load();

         foreach (var c in _settings.Process.Connections.Where(c => c.Browse).OrderBy(c => c.Name)) {

            var newUrl = QueryHelpers.AddQueryString(currentUrl, ReportQuery.BrowseConnection, c.Name);

            var target = c.Provider switch {
               "sqlite" => c.File,
               "elasticsearch" => c.Index,
               "solr" => c.Core,
               _ => c.Database
            };
            var name = HtmlEncoder.Default.Encode(c.Name);
            if (CanBrowseTarget(c)) {
               name = $"<a href=\"{HtmlEncoder.Default.Encode(newUrl)}\">{name}</a>";
            }
            process.Entities[0].Rows.Add(new Transformalize.Impl.CfgRow(["Name", "Provider", "Database"]) {
               Map = new Dictionary<string, short> {
                        { "Name", 0 },
                        { "Provider", 1 },
                        { "Database", 2 }
                     },
               Storage = [name, c.Provider, target]
            });
         }

         AddOrchardConnection(currentUrl, process);

         response.Part.Arrangement.Text = process.Serialize();
         response.ContentItem.Weld(response.Part);
         response.ContentItem.Weld(new TitlePart { Title = "Connections" });
      }

      private static void AddOrchardConnection(string currentUrl, Process process) {
         if (!process.Connections.Exists(c => c.Name == Common.OrchardConnectionName)) {

            var newUrl = QueryHelpers.AddQueryString(currentUrl, ReportQuery.BrowseConnection, Common.OrchardConnectionName);

            process.Entities[0].Rows.Add(new Transformalize.Impl.CfgRow(["Name", "Provider", "Database"]) {
               Map = new Dictionary<string, short> {
                        { "Name", 0 },
                        { "Provider", 1 },
                        { "Database", 2 }
                     },
               Storage = [$"<a href=\"{newUrl}\">{Common.OrchardConnectionName}</a>", Common.OrchardConnectionName, Common.OrchardConnectionName]
            });
         }
      }

      private static bool CanBrowseTarget(Connection connection) => connection.Provider switch {
         "elasticsearch" => ElasticsearchIndexSchemaReader.IsConcreteIndex(connection.Index),
         "solr" => connection.Core is { Length: > 0 } core && core is not ("." or "..") && Regex.IsMatch(core, @"\A[A-Za-z0-9_.-]+\z"),
         _ => true
      };

      private async Task<bool> PrepareSearchReportAsync(TransformalizeRequest request,
         TransformalizeResponse<TransformalizeReportPart> response, Connection connection) {
         var solr = connection.Provider == "solr";
         var target = solr ? connection.Core : connection.Index;
         if (!connection.Browse || !CanBrowseTarget(connection) ||
            (_parameters.TryGetValue(ReportQuery.BrowseTable, out var selection) && !string.IsNullOrEmpty(selection) && selection != target)) {
            SetupNotFoundResponse(request, response);
            return false;
         }

         Schema schema;
         try {
            var token = _httpContextAccessor.HttpContext!.RequestAborted;
            schema = solr ? await _schemaService.GetSolrCoreSchemaAsync(connection, token)
               : await _schemaService.GetElasticsearchIndexSchemaAsync(connection, token);
         } catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.NotFound) {
            SetupNotFoundResponse(request, response);
            return false;
         } catch (HttpRequestException ex) {
            response.ContentItem = new ContentItem { DisplayText = connection.Name };
            SetupCustomErrorResponse(request, response, ex.Message);
            return false;
         } catch (JsonException) {
            response.ContentItem = new ContentItem { DisplayText = connection.Name };
            SetupCustomErrorResponse(request, response, solr ? "Solr returned invalid core metadata." : "Elasticsearch returned invalid index metadata.");
            return false;
         }
         if (schema.Entities.Count == 0) {
            SetupNotFoundResponse(request, response);
            return false;
         }

         var fields = schema.Entities[0].Fields;
         if (solr) {
            fields = fields.Where(field => !Transformalize.Constants.InvalidFieldNames.Contains(field.Name) &&
               field.Name is not ("_root_" or "_nest_path_" or "_version_" or "_text_")).ToList();
         }
         await PrepareTableAsync(response, connection, string.Empty, target, fields);
         response.Editable = true;
         return true;
      }

      private void PrepareTables(TransformalizeResponse<TransformalizeReportPart> response, Connection connection, string currentUrl) {

         response.ContentItem = new ContentItem();
         response.Part = new TransformalizeReportPart();

         var process = new Process { Name = "Tables", ReadOnly = true };
         process.Connections.Add(connection);
         var originalName = connection.Name;
         process.Connections.First().Name = "input";

         var tablesUrl = new Flurl.Url(currentUrl).RemoveQueryParams(ReportQuery.BrowseTable, Common.ReturnUrlName, ReportQuery.BrowseSave);
         var returnUrl = Uri.EscapeDataString(tablesUrl.ToString());
         var modifiedUrl = tablesUrl.RemoveQueryParams(ReportQuery.Size, ReportQuery.Sort, ReportQuery.Page).ToString();

         var separator = modifiedUrl.Contains('?') ? "&" : "?";

         if (connection.Provider.Equals("sqlite")) {
            process.Entities.Add(new Entity {
               Name = "sqlite_master",
               Alias = originalName,
               Input = "input",
               Filter = new List<Filter> {
                  new Filter {
                     Expression = "type IN ('table', 'view') AND name NOT LIKE 'sqlite_%'"
                  }
               },
               Fields = new List<Field> {
                  new Field {
                     Name = "name",
                     Label="Name",
                     Type = "string",
                     Length= "128",
                     Raw = true,
                     T = $"format(<a href=\"{modifiedUrl}{separator}{ReportQuery.BrowseTable}={{name}}&{Common.ReturnUrlName}={returnUrl}\">{{name}}</a>)",
                     Parameter = "search"
                  },
                  new Field {
                     Name = "type",
                     Label="Type",
                     Type = "string",
                     Length = "128",
                     Parameter = "facet"
                  }
               }
            });

         } else {
            // PostgreSQL, MySQL, SQL Server, etc.

            process.Entities.Add(new Entity {
               Name = "tables",
               Alias = originalName,
               Schema = "information_schema",
               Input = "input",
               Filter = new List<Filter> {
               new Filter {
                  Expression = "table_type IN ('BASE TABLE','VIEW','FOREIGN', 'FOREIGN TABLE') AND table_schema NOT IN ('information_schema', 'mysql', 'performance_schema', 'pg_catalog', 'sys')"
               },
               new Filter {
                  Expression = connection.Provider.Equals("mysql") ? $"table_schema = '{connection.Database}'" : "1=1"
               }
            },
               Fields = new List<Field> {
               new Field {
                  Name = "table_schema",
                  Label="Schema",
                  Type = "string",
                  Length= "128",
                  Parameter = "facet"
               },
               new Field {
                  Name = "table_name",
                  Label="Name",
                  Type = "string",
                  Length= "128",
                  Raw = true,
                  T = $"copy(table_schema,table_name).format(<a href=\"{modifiedUrl}{separator}{ReportQuery.BrowseTable}={{table_schema}}.{{table_name}}&{Common.ReturnUrlName}={returnUrl}\">{{table_name}}</a>)",
                  Parameter = "search"
               },
               new Field {
                  Name = "table_type",
                  Label="Type",
                  Type = "string",
                  Length = "128",
                  Parameter = "facet"
               }
            }
            });
         }

         process.Load();

         response.Part.Arrangement.Text = process.Serialize();
         response.ContentItem.Weld(response.Part);
         response.ContentItem.Weld(new TitlePart { Title = "Tables or Views" });
      }

      private async Task PrepareTableAsync(TransformalizeResponse<TransformalizeReportPart> response, Connection connection, string schema, string table, List<Field>? fields) {

         // Create a views arrangement for connection
         var process = new Process { Name = table, ReadOnly = true };
         if (fields != null && process.Output == connection.Name) {
            process.Output = "report-output";
         }
         process.Connections.Add(fields == null ? connection : new Connection {
            Name = connection.Name,
            Core = connection.Provider == "solr" ? table : string.Empty,
            Index = connection.Provider == "elasticsearch" ? table : string.Empty
         });

         process.Entities.Add(new Entity {
            Name = table,
            Schema = schema,
            Input = connection.Name,
            Fields = fields ?? []
         });

         process.Actions.Add(new Transformalize.Configuration.Action() {
            Type = "humanize-labels"
         });

         process.Load();

         if (Requested(ReportQuery.BrowseSave, "true")) {
            var httpContext = _httpContextAccessor.HttpContext ?? throw new InvalidOperationException("An active HTTP request is required to save and edit a report.");

            response.ContentItem = new ContentItem();
            process = await ComposeArrangementAsync(response, process, table, fields == null);

            var contentItem = await _contentManager.NewAsync("TransformalizeReport");
            contentItem.Apply(new TitlePart { Title = table });
            contentItem.Apply(new AliasPart { Alias = contentItem.ContentItemId });
            await _contentManager.CreateAsync(contentItem);

            process.Name = contentItem.ContentItemId;
            if (fields == null) {
               ClearConnectionDetails(process);
            }
            process.Connections.RemoveAt(1);

            var entity = process.Entities[0];
            foreach (var field in entity.Fields) {
               field.Src = string.Empty;
               if(field.Input) {
                  field.Label = null;
                  if (fields == null || (field.Sortable == "true" && entity.Sortable != "false")) {
                     field.Sortable = null;
                  }
                  if (fields == null || field.SortField == field.Name) {
                     field.SortField = null;
                  }
                  if (field.Alias != null && !field.Alias.EndsWith("Alias")) {
                     field.Alias = null;
                  }
               } else {
                  field.Alias = null;
                  field.Label = null;
               }
            }

            process.SearchTypes.Clear();

            string xml = RemoveXmlProperty(process.Serialize(), "provider");

            // do some fancy replacements to make the transforms more readable
            xml = Regex.Replace(xml, @" t=""(.*?)"" ", match => {
               string attributeValue = match.Groups[1].Value;

               // replace basic entities *only within the match*
               attributeValue = attributeValue.Replace("&lt;", "<").Replace("&gt;", ">").Replace("&quot;", "\"");

               return $" t='{attributeValue}' "; // switch to single quotes
            });

            contentItem.Alter<TransformalizeReportPart>(part => { part.Arrangement.Text = xml; });
            await _contentManager.UpdateAsync(contentItem);

            var editUrl = $"/Admin/Contents/ContentItems/{contentItem.ContentItemId}/Edit";
            httpContext.Response.Redirect(editUrl);

         } else {
            response.ContentItem = new ContentItem();
            await ComposeArrangementAsync(response, process, table, fields == null);
         }
      }

      /// <summary>
      /// Clears the connection details for the specified process, resetting all connection-specific properties to their
      /// default values.
      /// </summary>
      /// <remarks>This method resets the connection details of the first connection in the process's
      /// connection list.  All properties, such as connection string, server, port, and credentials, are set to their
      /// default or empty values.</remarks>
      /// <param name="process">The process whose connection details will be cleared. This parameter cannot be null.</param>
      private static void ClearConnectionDetails(Process process) {
         var cn = process.Connections[0];
         cn.ConnectionString = string.Empty;
         cn.Server = "localhost";
         cn.Port = 0;
         cn.Database = string.Empty;
         cn.File = string.Empty;
         cn.User = string.Empty;
         cn.Password = string.Empty;
         cn.Browse = false;
      }

      private bool Requested(string key, string value) {
         return _httpContextAccessor.HttpContext!.Request.Query.ContainsKey(key) && _httpContextAccessor.HttpContext.Request.Query[key].ToString() == value;
      }

      public void ModifyProcess(Transformalize.ConfigurationFacade.Process process) {

         if (!process.Entities.Any()) {
            return;
         }

         if (process.Entities[0].Fields.Any()) {
            var shortened = Common.GetShortestUniqueVersions(process.Entities[0].Fields.Select(f => f.Name).ToArray());
            for (int i = 0; i < shortened.Length; i++) {
               process.Entities[0].Fields[i].Src = shortened[i];
            }
         }

         var edits = ReportEdits.Read(_httpContextAccessor.HttpContext!.Request.Query)?.Groups;
         if (edits == null) {
            return;
         }

         IEnumerable<string> ReadFields(string name) => (edits.GetValueOrDefault(name) ?? []).Where(src => !string.IsNullOrEmpty(src));
         var hidden = ReadFields("h").ToHashSet();
         IEnumerable<string> VisibleEdits(string name) => ReadFields(name).Where(src => !hidden.Contains(src));

         AddSearch(process, VisibleEdits("s"));
         AddSingleFacet(process, VisibleEdits("f1"));
         AddMultipleFacet(process, VisibleEdits("f2"));
         AddRaw(process, VisibleEdits("r"));
         AddTimeAgo(process, VisibleEdits("ta"));
         AddEllipse(process, VisibleEdits("e"));
         Hide(process, hidden);

         if (process.Entities[0].Fields.Any()) {
            var order = VisibleEdits("o").ToArray();
            process.Entities[0].Fields = process.Entities[0].Fields.OrderBy(f => Array.IndexOf(order, f.Src)).ToList();
         }

      }

      public Task<Process> ComposeArrangementAsync(TransformalizeResponse<TransformalizeReportPart> response, Process process, string table) {
         return ComposeArrangementAsync(response, process, table, discoverFields: true);
      }

      private async Task<Process> ComposeArrangementAsync(TransformalizeResponse<TransformalizeReportPart> response, Process process, string table, bool discoverFields) {

         response.ContentItem.Weld(new TitlePart { Title = table });
         response.Part = new TransformalizeReportPart();
         response.Part.Arrangement.Text = process.Serialize();
         response.ContentItem.Weld(response.Part);

         if (discoverFields) {
            process = await _schemaService.LoadForSchemaAsync(response.ContentItem!, "xml");
            process = await _schemaService.GetSchemaAsync(process);
         }

         var facade = new Transformalize.ConfigurationFacade.Process(process.Serialize());
         ModifyProcess(facade);

         var xml = facade.Serialize();
         response.Part.Arrangement.Text = xml;
         response.ContentItem.Weld(response.Part);
         process = new Process(xml);

         return process;
      }

      private static void AddRaw(Transformalize.ConfigurationFacade.Process process, IEnumerable<string> sources) {
         var selected = sources.ToHashSet();
         foreach (var field in process.Entities[0].Fields.Where(f => selected.Contains(f.Src))) {
            field.Raw = "true";
         }
      }

      private static void AddTimeAgo(Transformalize.ConfigurationFacade.Process process, IEnumerable<string> sources) {
         foreach (var src in sources) {
            var fieldIndex = process.Entities[0].Fields.FindIndex(f => f.Src == src);
            if (fieldIndex > -1) {
               var original = process.Entities[0].Fields[fieldIndex];
               if (original.Type == "datetime") {

                  original.Output = "false";
                  original.Export = "true";
                  original.Parameter = null;
                  original.Alias = original.Name + "Alias";

                  var timeAgo = new Transformalize.ConfigurationFacade.Field {
                     Name = original.Name,
                     Input = "false",
                     Length = "128",
                     Src = original.Src,
                     T = $"copy({original.Alias}).timeAgo().format(<span title=\"{{{original.Alias}:yyyy-MM-dd}}\">{{{original.Name}}}</span>)",
                     Raw = "true",
                     Export = "false",
                     SortField = original.Name,
                     Sortable = "true"
                  };
                  process.Entities[0].Fields.Insert(fieldIndex + 1, timeAgo);
               }
            }
         }
      }

      private static void AddEllipse(Transformalize.ConfigurationFacade.Process process, IEnumerable<string> sources) {
         foreach (var src in sources) {
            var fieldIndex = process.Entities[0].Fields.FindIndex(f => f.Src == src);
            if (fieldIndex > -1) {
               var original = process.Entities[0].Fields[fieldIndex];
               if (original.Type == "string" || original.Type == null) {
                  original.Alias = original.Name + "Alias";
                  original.Output = "false";
                  original.Export = "true";
                  if (original.Parameter != "search") {
                     original.Parameter = null;
                  }

                  var encoded = new Transformalize.ConfigurationFacade.Field {
                     Name = original.Name + "Encoded",
                     Input = "false",
                     Output = "false",
                     Length = "max",
                     Src = original.Src,
                     T = $"copy({original.Alias}).htmlEncode()"
                  };
                  process.Entities[0].Fields.Insert(fieldIndex + 1, encoded);

                  var ellipsis = new Transformalize.ConfigurationFacade.Field {
                     Name = original.Name,
                     Input = "false",
                     Length = "max",
                     Src = original.Src,
                     T = $"copy({original.Alias}).ellipsis(20).format(<span title=\"{{{encoded.Name}}}\">{{{original.Name}}}</span>)",
                     Raw = "true",
                     Export = "false",
                     SortField = string.IsNullOrEmpty(original.SortField) ? original.Name : original.SortField,
                     Sortable = "true"
                  };
                  process.Entities[0].Fields.Insert(fieldIndex + 2, ellipsis);

               }
            }
         }
      }

      private static void Hide(Transformalize.ConfigurationFacade.Process process, IEnumerable<string> sources) {
         foreach (var src in sources) {
            var field = process.Entities[0].Fields.FirstOrDefault(f => f.Src == src);
            if (field != null) {
               field.Output = "false";
               field.Export = "false";
               field.T = string.Empty;
            }
         }
      }

      private static void AddMultipleFacet(Transformalize.ConfigurationFacade.Process process, IEnumerable<string> sources) {
         foreach (var src in sources) {
            var field = process.Entities[0].Fields.FirstOrDefault(f => f.Src == src);
            if (field != null) {
               field.Parameter = "facets";
            }
         }
      }

      private static void AddSingleFacet(Transformalize.ConfigurationFacade.Process process, IEnumerable<string> sources) {
         foreach (var src in sources) {
            var field = process.Entities[0].Fields.FirstOrDefault(f => f.Src == src);
            if (field != null) {
               field.Parameter = "facet";
               if (field.Type == "bool") {
                  var input = process.Entities[0].Input;
                  if (process.Connections.First(c => c.Name == input).Provider == "postgresql") {
                     field.Map = "false:No,true:Yes";
                  } else {
                     field.Map = "0:No,1:Yes";
                  }
               }
            }
         }
      }

      private static void AddSearch(Transformalize.ConfigurationFacade.Process process, IEnumerable<string> sources) {
         foreach (var src in sources) {
            var field = process.Entities[0].Fields.FirstOrDefault(f => f.Src == src);
            if (field != null) {
               field.Parameter = "search";
            }
         }
      }

      public static string RemoveXmlProperty(string xml, string property) {
         var xDocument = XDocument.Parse(xml);

         foreach (var element in xDocument.Descendants()) {
            element.Attribute(property)?.Remove();
         }

         return xDocument.ToString();
      }

      private bool TryBrowseReturnUrl(out string returnUrl) {
         returnUrl = _httpContextAccessor.HttpContext!.Request.Query[Common.ReturnUrlName].ToString();
         return !string.IsNullOrWhiteSpace(returnUrl);
      }

   }
}
