#region license
// Transformalize
// Configurable Extract, Transform, and Load
// Copyright 2013-2017 Dale Newman
//  
// Licensed under the Apache License, Version 2.0 (the "License");
// you may not use this file except in compliance with the License.
// You may obtain a copy of the License at
//   
//       http://www.apache.org/licenses/LICENSE-2.0
//   
// Unless required by applicable law or agreed to in writing, software
// distributed under the License is distributed on an "AS IS" BASIS,
// WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
// See the License for the specific language governing permissions and
// limitations under the License.
#endregion
using Cfg.Net.Contracts;
using Jint;
using Microsoft.Extensions.Caching.Memory;
using OrchardCore.Environment.Cache;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using Transformalize;
using Transformalize.Configuration;
using Transformalize.Contracts;
using Transformalize.Transforms;
using Transformalize.Transforms.Jint;
using TransformalizeModule.Models;

namespace TransformalizeModule.Services.Transforms {

   public class OrchardJintTransform : BaseTransform {

      private readonly Engine _jint = new Engine();
      private readonly ParameterMatcher _parameterMatcher = new ParameterMatcher();
      // Signature discovery and failed validation can leave execution state unset.
      private readonly IMemoryCache _memoryCache = null!;
      private readonly ISignal _signal = null!;
      private readonly IReader _reader = null!;

      public bool TryFirst { get; set; } = true;

      // The return type is taken from the field when this transform runs.
      public OrchardJintTransform(IContext? context = null, IReader? reader = null, IMemoryCache? memoryCache = null, ISignal? signal = null) : base(context, null!) {

         if (IsMissingContext()) {
            return;
         }

         Returns = Context.Field.Type;

         if (IsMissing(Context.Operation.Script)) {
            return;
         }

         // The container supplies these services for executable instances.
         _memoryCache = memoryCache!;
         _signal = signal!;
         _reader = reader!;

      }

      public override IRow Operate(IRow row) {
         throw new NotImplementedException();
      }

      /// <summary>
      /// implementing operate on rows (instead of row) to allow loading of external (file based) scripts to load first
      /// </summary>
      /// <param name="rows"></param>
      /// <returns></returns>
      public override IEnumerable<IRow> Operate(IEnumerable<IRow> rows) {

         if (!Run)
            yield break;

         var transform = PrepareTransform();
         if (!Run || transform == null)
            yield break;

         foreach (var row in rows) {
            foreach (var field in transform.Input) {
               _jint.SetValue(field.Alias, row[field]);
            }
            OperateRow(row, transform);
            yield return row;
         }
      }

      public override async IAsyncEnumerable<IRow> OperateAsync(
         IAsyncEnumerable<IRow> rows,
         [EnumeratorCancellation] CancellationToken token = default) {

         token.ThrowIfCancellationRequested();
         if (!Run)
            yield break;

         var transform = PrepareTransform();
         if (!Run || transform == null)
            yield break;

         await foreach (var row in rows.WithCancellation(token).ConfigureAwait(false)) {
            token.ThrowIfCancellationRequested();
            foreach (var field in transform.Input) {
               _jint.SetValue(field.Alias, row[field]);
            }
            OperateRow(row, transform);
            yield return row;
         }
      }

      private CachedJintTransform PrepareTransform() {
         var key = string.Join(':', Context.Process.Id, Context.Entity.Alias, Context.Field.Alias, Context.Operation.Method, Context.Operation.Index);

         if (!_memoryCache.TryGetValue(key, out CachedJintTransform? transform) || transform == null) {

            var scriptBuilder = new StringBuilder();
            var scriptReader = new ScriptReader(Context, _reader);

            // to support shorthand script (e.g. t="js(scriptName)")
            if (Context.Operation.Scripts.Count == 0) {
               var script = Context.Process.Scripts.FirstOrDefault(s => s.Name == Context.Operation.Script);
               if (script != null) {
                  Context.Operation.Script = scriptReader.Read(script);
               }
            }

            var tester = new ScriptTester(Context);

            if (tester.Passes(Context.Operation.Script)) {
               // automatic parameter binding
               if (!Context.Operation.Parameters.Any()) {
                  var parameters = _parameterMatcher.Match(Context.Operation.Script, Context.GetAllEntityFields());
                  foreach (var parameter in parameters) {
                     Context.Operation.Parameters.Add(new Parameter { Field = parameter, Entity = Context.Entity.Alias });
                  }
               }
            } else {
               Run = false;
            }

            // for js, always add the input parameter
            transform = new CachedJintTransform {
               Input = MultipleInput().Union(new[] { Context.Field }).Distinct().ToArray()
            };

            if (Context.Process.Scripts.Any(s => s.Global && (s.Language == "js" || s.Language == Constants.DefaultSetting && s.File != null && s.File.EndsWith(".js", StringComparison.OrdinalIgnoreCase)))) {
               // load any global scripts
               foreach (var sc in Context.Process.Scripts.Where(s => s.Global && (s.Language == "js" || s.Language == Constants.DefaultSetting && s.File != null && s.File.EndsWith(".js", StringComparison.OrdinalIgnoreCase)))) {
                  var content = scriptReader.Read(Context.Process.Scripts.First(s => s.Name == sc.Name));
                  if (tester.Passes(content)) {
                     scriptBuilder.AppendLine(content);
                  } else {
                     Run = false;
                  }
               }
            }

            // load any specified scripts
            if (Context.Operation.Scripts.Any()) {
               foreach (var sc in Context.Operation.Scripts) {
                  var content = scriptReader.Read(Context.Process.Scripts.First(s => s.Name == sc.Name));
                  if (tester.Passes(content)) {
                     scriptBuilder.AppendLine(content);
                  } else {
                     Run = false;
                  }
               }
            }

            if (scriptBuilder.Length > 0) {
               scriptBuilder.AppendLine(Context.Operation.Script);
            } else {
               scriptBuilder.Append(Context.Operation.Script);
            }

            try {
               transform.Script = Engine.PrepareScript(scriptBuilder.ToString());
            } catch (Exception ex) {
               Context.Error(ex.Message);
               Utility.CodeToError(Context, scriptBuilder.ToString());
               Run = false;
            }

            // any changes to content item will invalidate cache
            _memoryCache.Set(key, transform, _signal.GetToken(Common.GetCacheKey(Context.Process.Id)));

         }

         return transform;
      }

      private void OperateRow(IRow row, CachedJintTransform transform) {
         if (TryFirst) {
            try {
               TryFirst = false;
               var obj = _jint.Evaluate(transform.Script).ToObject();
               var value = obj == null ? null : Context.Field.Convert(obj);
               if (value == null) {
                  Context.Error($"Jint transform in {Context.Field.Alias} returns null!");
               } else {
                  row[Context.Field] = value;
               }
            } catch (Jint.Runtime.JavaScriptException jse) {

               Utility.CodeToError(Context, Context.Operation.Script);
               Context.Error(jse, "Error Message: " + jse.Message);
               Context.Error("Variables:");
               foreach (var field in transform.Input) {
                  Context.Error($"{field.Alias}:{row[field]}");
               }
            }
         } else {
            row[Context.Field] = Context.Field.Convert(_jint.Evaluate(transform.Script).ToObject());
         }
      }

      public override IEnumerable<OperationSignature> GetSignatures() {
         yield return new OperationSignature("jint") {
            Parameters = new List<OperationParameter> { new OperationParameter("script") }
         };
         yield return new OperationSignature("js") {
            Parameters = new List<OperationParameter> { new OperationParameter("script") }
         };
         yield return new OperationSignature("javascript") {
            Parameters = new List<OperationParameter> { new OperationParameter("script") }
         };
      }

   }
}
