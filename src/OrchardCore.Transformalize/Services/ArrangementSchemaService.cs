using TransformalizeModule.Services.Contracts;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Transformalize.Configuration;
using Transformalize.Contracts;
using Autofac;
using Cfg.Net.Ext;
using Elastic.Transport;
using IContainer = TransformalizeModule.Services.Contracts.IContainer;

namespace TransformalizeModule.Services {
   public class ArrangementSchemaService : IArrangementSchemaService {

      private readonly IContainer _container;
      private readonly CombinedLogger<ArrangementSchemaService> _logger;

      public ArrangementSchemaService(
         IContainer container,
         CombinedLogger<ArrangementSchemaService> logger
      ) {
         _container = container;
         _logger = logger;
      }

      public async Task<Process> GetSchemaAsync(Process process) {

         var scope = await _container.CreateScopeAsync(process, _logger, null);
         var connectionReaders = new Dictionary<string, ISchemaReader>();
         var entityReaders = new Dictionary<Entity, ISchemaReader>();

         foreach (var connection in process.Connections) {
            if (process.Entities.Any(e => e.Input == connection.Name) && !connectionReaders.ContainsKey(connection.Name)) {
               connectionReaders.Add(connection.Name, scope.ResolveNamed<ISchemaReader>(connection.Key));
            }
         }
         foreach (var entity in process.Entities.Where(e => connectionReaders.ContainsKey(e.Input))) {
            entityReaders.Add(entity, connectionReaders[entity.Input]);
         }

         var schemas = new List<Schema>();

         foreach (var reader in entityReaders) {
            schemas.Add(await reader.Value.ReadAsync(reader.Key));
         }
         foreach (var schema in schemas) {
            foreach (var schemaEntity in schema.Entities) {
               var entity = process.Entities.FirstOrDefault(e => e.Name == schemaEntity.Name);
               if (entity != null) {
                  foreach (var schemaField in schemaEntity.Fields) {
                     if (!entity.Fields.Any(f => f.Name == schemaField.Name)) {
                        entity.Fields.Add(schemaField);
                     }
                  }
               }
            }
         }

         // remove some of the cfg-net transformations that are not meant to be seen
         foreach (var entity in process.Entities) {
            
            entity.Fields.RemoveAll(f => f.System);

            if(entity.Alias == entity.Name) {
               entity.Alias = null;
            }

            foreach(var field in entity.Fields) {
               if (field.Alias == field.Name) {
                  field.Alias = null;
               }
               if (field.Label == field.Name) {
                  field.Label = null;
               }
               if(field.SortField == field.Name) {
                  field.SortField = null;
               }
               field.Sortable = null;
            }
         }

         return process;
      }

      public async Task<Schema> GetElasticsearchIndexSchemaAsync(Connection connection, CancellationToken token) {
         var process = new Process { Name = "Index Schema", ReadOnly = true };
         process.Connections.Add(connection.Clone());
         process.Load();

         await using var scope = await _container.CreateScopeAsync(process, _logger, null);
         var input = process.Connections.First(c => c.Name == connection.Name);
         var reader = new ElasticsearchIndexSchemaReader(input, scope.ResolveNamed<ITransport>(input.Key));
         return await reader.ReadAsync(token);
      }

      public async Task<Schema> GetSolrCoreSchemaAsync(Connection connection, CancellationToken token) {
         var process = new Process { Name = "Core Schema", ReadOnly = true };
         if (connection.Name == process.Output) {
            process.Output = "schema-output";
         }
         process.Connections.Add(connection.Clone());
         process.Load();

         await using var scope = await _container.CreateScopeAsync(process, _logger, null);
         var input = process.Connections.First(c => c.Name == connection.Name);
         var reader = scope.ResolveNamed<ISchemaReader>(input.Key);
         return await reader.ReadAsync(new Entity { Name = input.Core, Input = input.Name }, token);
      }
   }
}
