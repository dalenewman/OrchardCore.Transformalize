using System.Net;
using System.Text.Json;
using Elastic.Transport;
using Transformalize.Configuration;

namespace TransformalizeModule.Services {
   internal sealed class ElasticsearchIndexSchemaReader(Connection connection, ITransport transport) {
      internal static bool IsConcreteIndex(string index) {
         return !string.IsNullOrWhiteSpace(index) &&
            index is not ("." or "..") && index[0] is not ('_' or '-' or '+') &&
            index.IndexOfAny(['*', '?', ',', ':', '/', '\\', '#', '%', '<', '>', '|', '"', ' ']) < 0;
      }

      public async Task<Schema> ReadAsync(CancellationToken token) {
         var schema = new Schema { Connection = connection };
         var index = connection.Index;
         // Resolve the exact index before handing its name to the document reader.
         if (!IsConcreteIndex(index)) {
            return schema;
         }

         using var mapping = await GetAsync($"/{Uri.EscapeDataString(index)}/_mapping?expand_wildcards=none", token);
         if (mapping.RootElement.TryGetProperty(index, out var definition)) {
            var entity = new Entity { Name = index, Input = connection.Name };
            var properties = definition.GetProperty("mappings");
            if (properties.TryGetProperty("properties", out var fields)) {
               entity.Fields.AddRange(CreateFields(fields));
            }
            schema.Entities.Add(entity);
         }
         return schema;
      }

      private async Task<JsonDocument> GetAsync(string path, CancellationToken token) {
         var endpoint = new EndpointPath(Elastic.Transport.HttpMethod.GET, path);
         var response = await transport.RequestAsync<StringResponse>(in endpoint, null, token);
         token.ThrowIfCancellationRequested();
         if (!response.ApiCallDetails.HasSuccessfulStatusCode) {
            var status = response.ApiCallDetails.HttpStatusCode;
            throw new HttpRequestException(status.HasValue
               ? $"Elasticsearch returned HTTP {status} while reading index metadata."
               : "Could not connect to Elasticsearch to read index metadata.", null, (HttpStatusCode?)status);
         }
         return JsonDocument.Parse(response.Body);
      }

      private static List<Field> CreateFields(JsonElement properties) {
         var fields = new List<Field>();
         var textFields = new List<Field>();
         foreach (var property in properties.EnumerateObject()) {
            var type = property.Value.TryGetProperty("type", out var mappedType) ? mappedType.GetString() : null;
            if (type == "alias" || Transformalize.Constants.InvalidFieldNames.Contains(property.Name)) {
               continue;
            }

            var field = CreateField(property, type);
            fields.Add(field);
            if (type is "text" or "match_only_text" or "search_as_you_type") {
               textFields.Add(field);
            }
         }

         var sortable = fields.Where(field => field.Sortable == "true").ToDictionary(field => field.Name, StringComparer.Ordinal);
         foreach (var field in textFields) {
            if (sortable.TryGetValue(field.Name + "_sort", out var sortField)) {
               field.Sortable = "true";
               field.SortField = sortField.Name;
               // The query sorts by this field, so it only needs to be defined in the arrangement.
               sortField.Input = false;
               sortField.Output = false;
               sortField.Export = "false";
            }
         }
         return fields;
      }

      private static Field CreateField(JsonProperty field, string? type) {
         var mapping = field.Value;
         var sortable = type is "keyword" or "constant_keyword" or "wildcard" or "ip"
            or "boolean" or "byte" or "short" or "integer" or "long" or "unsigned_long"
            or "half_float" or "float" or "double" or "scaled_float" or "date" or "date_nanos";
         return new Field {
            Name = field.Name,
            Type = type switch {
               "boolean" => "bool",
               "byte" or "short" => "short",
               "integer" => "int",
               "long" => "long",
               "half_float" or "float" or "double" or "scaled_float" => "double",
               _ => "string"
            },
            Sortable = sortable && !(mapping.TryGetProperty("doc_values", out var docValues) && docValues.ValueKind == JsonValueKind.False)
               ? "true" : "false"
         };
      }
   }
}
