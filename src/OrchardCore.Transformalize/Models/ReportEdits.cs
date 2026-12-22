using Microsoft.AspNetCore.Http;
using System.Text.RegularExpressions;

namespace TransformalizeModule.Models {
   internal static class ReportEdits {
      public const string QueryName = "t-edit";
      public const string Empty = "1";

      private static readonly string[] Operations = ["h", "s", "f1", "f2", "ta", "e", "r", "o"];

      public static bool IsQueryName(string name) => QueryName.Equals(name, StringComparison.OrdinalIgnoreCase);

      public static (string Value, Dictionary<string, string[]> Groups)? Read(IQueryCollection query) {
         var values = query[QueryName];
         var value = values.Count == 1 ? values[0]?.Trim() : null;
         if (string.IsNullOrEmpty(value)) {
            return null;
         }
         if (value == Empty) {
            return (value, []);
         }

         var edits = new Dictionary<string, string[]>();
         foreach (var group in value.Split('~')) {
            var parts = group.Split('.');
            if (parts.Length < 2 || !Operations.Contains(parts[0])
               || parts.Skip(1).Any(field => !Regex.IsMatch(field, @"\A(?:[A-Za-z0-9_]|-[0-9a-f]{4})+\z"))
               || !edits.TryAdd(parts[0], parts.Skip(1).Select(Unescape).ToArray())) {
               return null;
            }
         }
         return (value, edits);
      }

      // Field IDs use letters, digits, underscores, and hyphen-prefixed hex escapes.
      private static string Unescape(string field) => Regex.Replace(field, "-([0-9a-f]{4})",
         match => ((char)Convert.ToUInt16(match.Groups[1].Value, 16)).ToString());
   }
}
