using System.Text;
using System.Text.Json;
using Elastic.Transport;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Transformalize.Configuration;
using Transformalize.Context;
using Transformalize.Impl;
using Transformalize.Logging;
using Transformalize.Providers.Elasticsearch;
using TransformalizeModule.Models;
using TransformalizeModule.Services;

namespace OrchardCore.Transformalize.Tests;

[TestClass]
public class ElasticsearchIndexSchemaReaderTests {
   [TestMethod]
   public async Task MappingProducesReportFieldsForTheSelectedIndex() {
      const string response = """
         {
            "orders.2026": {
               "mappings": {
                  "properties": {
                     "message": { "type": "text", "fields": { "keyword": { "type": "keyword" } } },
                     "customer": { "type": "keyword" },
                     "quantity": { "type": "integer" },
                     "total": { "type": "scaled_float" },
                     "tflkey": { "type": "long" },
                     "customer_alias": { "type": "alias", "path": "customer" }
                  }
               }
            }
         }
         """;
      var invoker = new InMemoryRequestInvoker(Encoding.UTF8.GetBytes(response));
      var pool = new SingleNodePool(new Uri("http://localhost:9200"));
      string? path = null;
      var transport = new DistributedTransport(new TransportConfigurationDescriptor(pool, invoker)
         .OnRequestCompleted(call => path = call.Uri?.PathAndQuery));
      var reader = new ElasticsearchIndexSchemaReader(new Connection { Name = "search", Index = "orders.2026" }, transport);

      var schema = await reader.ReadAsync(CancellationToken.None);

      var fields = schema.Entities.Single().Fields;
      CollectionAssert.AreEqual(new[] { "message", "customer", "quantity", "total" }, fields.Select(f => f.Name).ToArray());
      CollectionAssert.AreEqual(new[] { "string", "string", "int", "double" }, fields.Select(f => f.Type).ToArray());
      Assert.AreEqual("false", fields[0].Sortable);
      Assert.AreEqual("true", fields[1].Sortable);
      Assert.AreEqual("/orders.2026/_mapping?expand_wildcards=none", path);
   }

   [TestMethod]
   public async Task TextColumnSortsThroughItsCompanionWithoutReadingOrDisplayingIt() {
      const string mapping = """
         {
            "orders.2026": {
               "mappings": {
                  "properties": {
                     "message_sort": { "type": "keyword" },
                     "message": { "type": "text" },
                     "notes": { "type": "text" },
                     "notes_sort": { "type": "keyword", "doc_values": false },
                     "unrelated_sort": { "type": "keyword" }
                  }
               }
            }
         }
         """;
      var connection = new Connection { Name = "search", Provider = "elasticsearch", Index = "orders.2026", Version = "8.12.0" };
      var pool = new SingleNodePool(new Uri("http://localhost:9200"));
      var metadata = new DistributedTransport(new TransportConfigurationDescriptor(pool, new InMemoryRequestInvoker(Encoding.UTF8.GetBytes(mapping))));
      var schema = await new ElasticsearchIndexSchemaReader(connection, metadata).ReadAsync(CancellationToken.None);
      var arrangement = new Process { Name = "Orders", ReadOnly = true, Connections = [connection], Entities = schema.Entities };
      arrangement.Load();
      var process = new Process(arrangement.Serialize());
      Assert.IsFalse(process.Errors().Any(), string.Join(System.Environment.NewLine, process.Errors()));

      var entity = process.Entities.Single();
      var message = entity.GetField("message");
      Assert.AreEqual("true", message.Sortable);
      Assert.AreEqual("message_sort", message.SortField);
      var companion = entity.GetField("message_sort");
      Assert.IsFalse(companion.Input);
      Assert.IsFalse(companion.Output);
      Assert.AreEqual("false", companion.Export);
      Assert.AreEqual("false", entity.GetField("notes").Sortable);
      Assert.IsTrue(entity.GetField("notes_sort").Output);
      Assert.IsTrue(entity.GetField("unrelated_sort").Output);

      message.Src = "m";
      entity.Page = 1;
      entity.Size = 5;
      new SortService().AddSortToEntity(new TransformalizeReportPart(), entity, "ma");

      const string hits = """
         {"hits":{"total":{"value":1,"relation":"eq"},"hits":[{"_source":{"message":"A message","notes":"Notes","notes_sort":"Notes","unrelated_sort":"A"}}]}}
         """;
      byte[]? request = null;
      var transport = new DistributedTransport(new TransportConfigurationDescriptor(pool, new InMemoryRequestInvoker(Encoding.UTF8.GetBytes(hits)))
         .DisableDirectStreaming()
         .OnRequestCompleted(call => request = call.RequestBodyInBytes));
      var logger = new MemoryLogger(global::Transformalize.Contracts.LogLevel.Error);
      var input = new InputContext(new PipelineContext(logger, process, entity));
      var reader = new ElasticReader(input, input.InputFields, transport, new RowFactory(input.RowCapacity, entity.IsMaster, false),
         global::Transformalize.ReadFrom.Input);

      var rows = await reader.ReadAsync().ToArrayAsync();

      Assert.AreEqual("A message", rows.Single()[message]);
      Assert.IsNotNull(request);
      using var body = JsonDocument.Parse(request);
      Assert.AreEqual("asc", body.RootElement.GetProperty("sort")[0].GetProperty("message_sort").GetProperty("order").GetString());
      CollectionAssert.DoesNotContain(body.RootElement.GetProperty("_source").GetProperty("includes").EnumerateArray()
         .Select(field => field.GetString()).ToArray(), "message_sort");
   }
}
