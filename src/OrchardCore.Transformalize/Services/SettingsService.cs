using TransformalizeModule.Models;
using TransformalizeModule.Services.Contracts;
using TransformalizeModule.Services.Modifiers;
using OrchardCore.Settings;
using Transformalize.Configuration;
using StackExchange.Profiling;
using TransformalizeModule.Ext;
using OrchardCore.Data;
using YesSql;
using Cfg.Net.Ext;

namespace TransformalizeModule.Services {

   /// <summary>
   /// This provides module-wide Transformalize settings.
   /// This is created once per request and currently nothing is cached.
   /// </summary>
   public class SettingsService : ISettingsService {

      public TransformalizeSettings Settings { get; }
      private readonly IDbConnectionAccessor _dbConnectionAccessor;
      private readonly IStore _store;
      private readonly CombinedLogger<SettingsService> _logger;

      public Process Process { get; set; }
      public Transformalize.ConfigurationFacade.Process ProcessFacade { get; set; }

      public Dictionary<string, Parameter> Parameters { get; } = new Dictionary<string, Parameter>();
      private readonly Dictionary<string, Transformalize.ConfigurationFacade.Parameter> ParametersFacade = new Dictionary<string, Transformalize.ConfigurationFacade.Parameter>(StringComparer.OrdinalIgnoreCase);

      public Dictionary<string, Map> Maps { get; } = new Dictionary<string, Map>();
      private readonly Dictionary<string, Transformalize.ConfigurationFacade.Map> MapsFacade = new Dictionary<string, Transformalize.ConfigurationFacade.Map>(StringComparer.OrdinalIgnoreCase);

      public Dictionary<string, Transformalize.Configuration.Action> Actions { get; } = new Dictionary<string, Transformalize.Configuration.Action>();
      private readonly Dictionary<string, Transformalize.ConfigurationFacade.Action> ActionsFacade = new Dictionary<string, Transformalize.ConfigurationFacade.Action>(StringComparer.OrdinalIgnoreCase);

      public Dictionary<string, Connection> Connections { get; } = new Dictionary<string, Connection>();
      private readonly Dictionary<string, Transformalize.ConfigurationFacade.Connection> ConnectionsFacade = new Dictionary<string, Transformalize.ConfigurationFacade.Connection>(StringComparer.OrdinalIgnoreCase);

      public Dictionary<string, Field> Fields { get; } = new Dictionary<string, Field>();
      private readonly Dictionary<string, Transformalize.ConfigurationFacade.Field> FieldsFacade = new Dictionary<string, Transformalize.ConfigurationFacade.Field>(StringComparer.OrdinalIgnoreCase);

      public SettingsService(
         ISiteService siteService, 
         IDbConnectionAccessor dbConnectionAccessor,
         IStore store,
         CombinedLogger<SettingsService> logger
      ) {

         _dbConnectionAccessor = dbConnectionAccessor;
         _store = store;
         _logger = logger;

         using (MiniProfiler.Current.Step("Common Settings Setup")) {

            var result = siteService.GetSiteSettingsAsync().Result;
            Settings = result.GetOrCreate<TransformalizeSettings>();

            if (Settings.CommonArrangement == string.Empty) {
               Process = new Process();
               ProcessFacade = new Transformalize.ConfigurationFacade.Process();
            } else {
               var modifier = new ParameterModifier(new Cfg.Net.Environment.PlaceHolderReplacer(Common.PlaceHolderMarker, Common.PlaceHolderOpen, Common.PlaceHolderClose));
               Process = new Process(Settings.CommonArrangement, modifier);
               ProcessFacade = new Transformalize.ConfigurationFacade.Process(Settings.CommonArrangement, dependencies: [modifier]);
            }

            // parameters
            foreach (var parameter in Process.Parameters) {
               Parameters.Add(parameter.Name, parameter);
            }
            foreach (var parameter in ProcessFacade.Parameters) {
               ParametersFacade.Add(parameter.Name, parameter);
            }

            // maps
            foreach (var map in Process.Maps) {
               Maps.Add(map.Name, map);
            }
            foreach (var map in ProcessFacade.Maps) {
               MapsFacade.Add(map.Name, map);
            }

            // actions
            foreach (var action in Process.Actions) {
               Actions.Add(action.Name, action);
            }
            foreach (var action in ProcessFacade.Actions) {
               ActionsFacade.Add(action.Name, action);
            }

            // connections
            foreach (var connection in Process.Connections) {
               Connections.Add(connection.Name, connection);
            }
            foreach (var connection in ProcessFacade.Connections) {
               ConnectionsFacade.Add(connection.Name, connection);
            }

            // fields
            if (Process.Entities.Any()) {
               foreach (var field in Process.Entities.First().Fields) {
                  Fields.Add(field.Name, field);
               }
            }
            if (ProcessFacade.Entities.Any()) {
               foreach (var field in ProcessFacade.Entities.First().Fields) {
                  FieldsFacade.Add(field.Name, field);
               }
            }

         }

      }

      /// <summary>
      /// Get page sizes from module settings unless overridden by report settings
      /// </summary>
      /// <param name="part">the report part being displayed</param>
      /// <returns>a list of available page sizes</returns>
      public IEnumerable<int> GetPageSizes(TransformalizeReportPart part) {
         return ReportPaging.ReportSizes(part, Settings);
      }

      /// <summary>
      /// Get extended page sizes from module settings unless overridden by report settings
      /// </summary>
      /// <param name="part">the report part being displayed</param>
      /// <returns>a list of available page sizes</returns>
      public IEnumerable<int> GetPageSizesExtended(TransformalizeReportPart part) {
         return ReportPaging.ExtendedSizes(part, Settings);
      }

      /// <summary>
      /// Get bulk action tasks from module settings unless overridden by report settings
      /// </summary>
      /// <param name="part">the report part being displayed</param>
      /// <returns>bulk action tasks</returns>
      public BulkActionTaskNames GetBulkActionTaskNames(TransformalizeReportPart part) {

         var names = new BulkActionTaskNames();

         if (string.IsNullOrWhiteSpace(part.BulkActionCreateTask.Text)) {
            names.Create = Settings.BulkActionCreateTask;
         }
         if (string.IsNullOrWhiteSpace(part.BulkActionWriteTask.Text)) {
            names.Write = Settings.BulkActionWriteTask;
         }
         if (string.IsNullOrWhiteSpace(part.BulkActionSummaryTask.Text)) {
            names.Summary = Settings.BulkActionSummaryTask;
         }
         if (string.IsNullOrWhiteSpace(part.BulkActionRunTask.Text)) {
            names.Run = Settings.BulkActionRunTask;
         }
         if (string.IsNullOrWhiteSpace(part.BulkActionSuccessTask.Text)) {
            names.Success = Settings.BulkActionSuccessTask;
         }
         if (string.IsNullOrWhiteSpace(part.BulkActionFailTask.Text)) {
            names.Fail = Settings.BulkActionFailTask;
         }
         return names;
      }

      /// <summary>
      /// This method transfers module defined parameters, maps, connections, and actions into a process.
      /// This is used to consolidate such things for easier maintenance.
      /// </summary>
      /// <param name="process">the transformalize process</param>
      public void ApplyCommonSettings(Process process) {

         // common parameters
         for (int i = 0; i < process.Parameters.Count; i++) {
            var parameter = process.Parameters[i];
            if (Parameters.ContainsKey(parameter.Name) && string.IsNullOrEmpty(parameter.Value) && parameter.T == string.Empty && !parameter.Transforms.Any() && parameter.V == string.Empty && !parameter.Validators.Any()) {
               process.Parameters[0] = Parameters[parameter.Name];
            }
         }

         // common maps
         for (int i = 0; i < process.Maps.Count; i++) {
            var map = process.Maps[i];
            if (Maps.ContainsKey(map.Name) && !map.Items.Any() && map.Query == string.Empty) {
               process.Maps[i] = Maps[map.Name];
            }
         }

         // common actions
         for (int i = 0; i < process.Actions.Count; i++) {
            var action = process.Actions[i];
            if (action.Name != null && Actions.ContainsKey(action.Name) && action.Type == "internal") {
               var key = action.Key;
               process.Actions[i] = Actions[action.Name];
               process.Actions[i].Key = key;
            }
         }

         // common connections
         for (int i = 0; i < process.Connections.Count; i++) {
            var connection = process.Connections[i];
            if(connection.Provider == Transformalize.Constants.DefaultSetting) {
               if (Connections.TryGetValue(connection.Name, out var commonConnection)) {
                  var key = connection.Key;
                  var table = connection.Table;
                  if (commonConnection.Provider == "elasticsearch" && !string.IsNullOrEmpty(connection.Index)) {
                     commonConnection = commonConnection.Clone();
                     commonConnection.Index = connection.Index;
                  } else if (commonConnection.Provider == "solr" && !string.IsNullOrEmpty(connection.Core)) {
                     commonConnection = commonConnection.Clone();
                     commonConnection.Core = connection.Core;
                  }
                  process.Connections[i] = commonConnection;
                  process.Connections[i].Key = key;
                  process.Connections[i].Table = table;
               } else if (connection.Name == Common.OrchardConnectionName){
                  using(var cn = _dbConnectionAccessor.CreateConnection()) {
                     connection.ConnectionString = cn.ConnectionString;
                     connection.Provider = _store.Configuration.SqlDialect.Name.ToLower();
                  }
               } else {
                  _logger.Warn(() => $"Missing common connection \"{connection.Name}\".");
               }
            }
         }

         // common fields
         if (Fields.Any() && process.Entities.Any()) {

            for (int x = 0; x < process.Entities.Count; x++) {
               var entity = process.Entities[x];

               for (int y = 0; y < entity.Fields.Count; y++) {
                  var field = process.Entities[x].Fields[y];

                  if (Fields.ContainsKey(field.Name) && !field.System && !field.Input && !field.Transforms.Any() && !field.Validators.Any()) {

                     var index = field.Index;
                     var masterIndex = field.MasterIndex;
                     process.Entities[x].Fields[y] = Fields[field.Name];
                     process.Entities[x].Fields[y].Index = index;
                     process.Entities[x].Fields[y].MasterIndex = masterIndex;

                  }
               }

               for (int y = 0; y < entity.CalculatedFields.Count; y++) {
                  var field = process.Entities[x].CalculatedFields[y];

                  if (Fields.ContainsKey(field.Name) && !field.System && !field.Input && !field.Transforms.Any() && !field.Validators.Any()) {

                     var index = field.Index;
                     var masterIndex = field.MasterIndex;
                     process.Entities[x].CalculatedFields[y] = Fields[field.Name];
                     process.Entities[x].CalculatedFields[y].Index = index;
                     process.Entities[x].CalculatedFields[y].MasterIndex = masterIndex;

                  }
               }
            }
         }

      }

      /// <summary>
      /// This copies common arrangement settings into current process facade.
      /// All facade properties are strings without defaults, so they will be null if not provided.
      /// </summary>
      /// <param name="process">the transformalize report process</param>
      public void ApplyCommonSettings(Transformalize.ConfigurationFacade.Process process) {

         // common parameters
         for (int i = 0; i < process.Parameters.Count; i++) {
            var parameter = process.Parameters[i];
            if (parameter.Value == null && parameter.Name != null && ParametersFacade.ContainsKey(parameter.Name) && parameter.T == null && !parameter.Transforms.Any() && parameter.V == null && !parameter.Validators.Any()) {
               process.Parameters[0] = ParametersFacade[parameter.Name];
            }
         }

         // common maps
         for (int i = 0; i < process.Maps.Count; i++) {
            var map = process.Maps[i];
            if (map.Query == null && !map.Items.Any() && MapsFacade.ContainsKey(map.Name)) {
               process.Maps[i] = MapsFacade[map.Name];
            }
         }

         // common actions
         for (int i = 0; i < process.Actions.Count; i++) {
            var action = process.Actions[i];
            if (action.Type == null && action.Name != null && ActionsFacade.ContainsKey(action.Name)) {
               process.Actions[i] = ActionsFacade[action.Name];
            }
         }

         // common connections
         for (int i = 0; i < process.Connections.Count; i++) {
            var connection = process.Connections[i];
            if(connection.Provider == null) {
               if (ConnectionsFacade.TryGetValue(connection.Name, out var commonConnection)) {
                  var table = connection.Table;
                  if (commonConnection.Provider == "elasticsearch" && !string.IsNullOrEmpty(connection.Index)) {
                     commonConnection = commonConnection.Clone();
                     commonConnection.Index = connection.Index;
                  } else if (commonConnection.Provider == "solr" && !string.IsNullOrEmpty(connection.Core)) {
                     commonConnection = commonConnection.Clone();
                     commonConnection.Core = connection.Core;
                  }
                  process.Connections[i] = commonConnection;
                  process.Connections[i].Table = table;
               } else if(connection.Name == Common.OrchardConnectionName) {
                  using(var cn = _dbConnectionAccessor.CreateConnection()) {
                     connection.ConnectionString = cn.ConnectionString;
                     connection.Provider = _store.Configuration.SqlDialect.Name.ToLower();
                  }
               }
            }
         }

         // common fields
         if (FieldsFacade.Any() && process.Entities.Any()) {

            for (int x = 0; x < process.Entities.Count; x++) {
               var entity = process.Entities[x];

               for (int y = 0; y < entity.Fields.Count; y++) {
                  var field = process.Entities[x].Fields[y];

                  if (FieldsFacade.ContainsKey(field.Name) && field.System != "true" && field.Input != "true" && !field.Transforms.Any() && !field.Validators.Any()) {
                     process.Entities[x].Fields[y] = FieldsFacade[field.Name];
                  }
               }

               for (int y = 0; y < entity.CalculatedFields.Count; y++) {
                  var field = process.Entities[x].CalculatedFields[y];

                  if (FieldsFacade.ContainsKey(field.Name) && field.System != "true" && field.Input != "true" && !field.Transforms.Any() && !field.Validators.Any()) {
                     process.Entities[x].CalculatedFields[y] = FieldsFacade[field.Name];
                  }
               }
            }
         }

      }

   }
}
