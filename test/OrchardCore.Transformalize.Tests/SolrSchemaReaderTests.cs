using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using Moq.Protected;
using System.Net;
using Transformalize.Configuration;
using Transformalize.Contracts;
using Transformalize.Providers.Solr;

namespace OrchardCore.Transformalize.Tests;

[TestClass]
public class SolrSchemaReaderTests {
   [TestMethod]
   public async Task ProviderDiscoversStoredAndConcreteDynamicFields() {
      using var cancellation = new CancellationTokenSource();
      var transport = new Mock<HttpMessageHandler>(MockBehavior.Strict);

      void Setup(string path, string response) {
         transport.Protected().Setup<Task<HttpResponseMessage>>("SendAsync",
            ItExpr.Is<HttpRequestMessage>(request => request.RequestUri!.AbsolutePath == "/solr/crime" + path),
            ItExpr.IsAny<CancellationToken>())
            .ReturnsAsync(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(response) });
      }

      Setup("/schema", """
         { "schema": {
           "uniqueKey": "id",
           "fieldTypes": [
             {"name":"string", "class":"solr.StrField"},
             {"name":"integer", "class":"solr.IntPointField"},
             {"name":"text", "class":"solr.TextField"}
           ],
           "dynamicFields": [{"name":"*_s", "type":"string"}]
         } }
         """);
      Setup("/schema/fields", """
         { "fields": [
           {"name":"id", "type":"string", "stored":true, "docValues":true},
           {"name":"year", "type":"integer", "docValues":true},
           {"name":"summary", "type":"text", "stored":true, "multiValued":true},
           {"name":"indexed_only", "type":"text", "indexed":true}
         ] }
         """);
      Setup("/admin/luke", """
         { "fields": {
           "id":{"type":"string", "schema":"I-SD"},
           "category_s":{"type":"string", "schema":"I-SD", "dynamicBase":"*_s"}
         } }
         """);
      using var client = new HttpClient(transport.Object, disposeHandler: false);
      ISchemaReader reader = new SolrSchemaReader(new Connection { Name = "solr", Path = "solr", Core = "crime" }, null!, client);
      var input = new Entity { Name = "crime", Input = "solr", Fields = [new Field { Name = "existing" }] };

      var schema = await reader.ReadAsync(input, cancellation.Token);

      var entity = schema.Entities.Single();
      Assert.AreEqual("crime", entity.Name);
      Assert.AreEqual("solr", entity.Input);
      CollectionAssert.AreEqual(new[] { "id", "year", "summary", "category_s" }, entity.Fields.Select(field => field.Name).ToArray());
      Assert.IsTrue(entity.Fields[0].PrimaryKey);
      Assert.AreEqual("int", entity.Fields[1].Type);
      Assert.AreEqual("true", entity.Fields[1].Sortable);
      Assert.AreEqual("object", entity.Fields[2].Type);
      Assert.AreEqual("false", entity.Fields[2].Sortable);
      Assert.AreEqual("existing", input.Fields.Single().Name);
   }

   [TestMethod]
   public async Task MissingCoreReturnsAnEmptySchema() {
      var transport = new Mock<HttpMessageHandler>(MockBehavior.Strict);
      transport.Protected().Setup<Task<HttpResponseMessage>>("SendAsync",
         ItExpr.Is<HttpRequestMessage>(request => request.RequestUri!.PathAndQuery == "/solr/missing/schema?wt=json"),
         ItExpr.IsAny<CancellationToken>())
         .ReturnsAsync(new HttpResponseMessage(HttpStatusCode.NotFound));
      using var client = new HttpClient(transport.Object, disposeHandler: false);
      ISchemaReader reader = new SolrSchemaReader(new Connection { Name = "solr", Path = "solr", Core = "missing" }, null!, client);

      var schema = await reader.ReadAsync();

      Assert.AreEqual(0, schema.Entities.Count);
   }
}
