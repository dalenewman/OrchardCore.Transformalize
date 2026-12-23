using Autofac;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Text;
using Transformalize.Configuration;
using Transformalize.Context;
using Transformalize.Contracts;
using Transformalize.Extensions;
using Transformalize.Impl;
using Transformalize.Logging;
using Transformalize.Providers.CsvHelper;
using Transformalize.Providers.CsvHelper.Autofac;
using Transformalize.Transforms;
using TransformalizeModule.Services;
using TransformalizeModule.Services.Transforms;
using TransformalizeModule.Services.Writers;

namespace OrchardCore.Transformalize.Tests;

[TestClass]
public class StreamingTests {

   [TestMethod]
   public void CustomSequenceTransformsProvideNativeStreamingImplementations() {
      var transformTypes = typeof(OrchardJintTransform).Assembly
         .GetTypes()
         .Where(type => !type.IsAbstract && typeof(BaseTransform).IsAssignableFrom(type));

      foreach (var type in transformTypes) {
         var sequenceMethod = type.GetMethod(nameof(BaseTransform.Operate), [typeof(IEnumerable<IRow>)]);
         if (sequenceMethod?.DeclaringType != type) {
            continue;
         }

         var streamMethod = type.GetMethod(
            nameof(IOperation.OperateAsync),
            [typeof(IAsyncEnumerable<IRow>), typeof(CancellationToken)]);

         Assert.AreEqual(
            type,
            streamMethod?.DeclaringType,
            $"{type.Name} overrides Operate(IEnumerable<IRow>) and must also override OperateAsync.");
      }
   }

   [TestMethod]
   [DataRow("warning", LogLevel.Warn)]
   [DataRow(null, LogLevel.Info)]
   public async Task CustomLogWriterWritesRowsFromAsyncSequence(string? level, LogLevel expectedLevel) {
      var process = new Process("""
         <cfg name="log" output="output">
           <connections>
             <add name="input" provider="internal" />
             <add name="output" provider="log" />
           </connections>
           <entities>
             <add name="rows" input="input">
               <fields>
                 <add name="level" />
                 <add name="message" />
               </fields>
             </add>
           </entities>
         </cfg>
         """);
      Assert.IsFalse(process.Errors().Any(), string.Join(System.Environment.NewLine, process.Errors()));
      var entity = process.Entities.Single();
      var logger = new MemoryLogger(LogLevel.Debug);
      var context = new OutputContext(new PipelineContext(logger, process, entity));
      IWrite writer = new LogWriter(context);
      var row = new RowFactory(new InputContext(context).RowCapacity, entity.IsMaster, false).Create();
      row[entity.GetField("level")] = level;
      row[entity.GetField("message")] = "Streamed log entry";

      await writer.WriteAsync(new[] { row }.AsAsyncEnumerable());

      var entry = logger.Log.Single(log => log.LogLevel == expectedLevel);
      Assert.AreEqual("Streamed log entry", entry.Message);
   }

   [TestMethod]
   public async Task CsvWriterStreamsRowsAndLeavesCallerOwnedStreamOpen() {
      var process = new Process("""
         <cfg name="csv" output="output" read-only="true">
           <connections>
             <add name="input" provider="internal" />
             <add name="output" provider="file" file="ignored.csv" delimiter="," stream="true" />
           </connections>
           <entities>
             <add name="rows" input="input">
               <fields>
                 <add name="id" type="int" primary-key="true" />
               </fields>
             </add>
           </entities>
         </cfg>
         """);
      Assert.IsFalse(process.Errors().Any(), string.Join(System.Environment.NewLine, process.Errors()));

      var entity = process.Entities.Single();
      var outputContext = new OutputContext(new PipelineContext(
         new MemoryLogger(LogLevel.Debug), process, entity));
      var responseBody = new AsyncOnlyStream();
      await using var streamWriter = new StreamWriter(responseBody);
      var builder = new ContainerBuilder();
      builder.RegisterModule(new CsvHelperProviderModule(process, streamWriter));
      builder.RegisterInstance(outputContext).Named<OutputContext>(entity.Key);

      await using var container = builder.Build();
      await using (var scope = container.BeginLifetimeScope()) {
         var writer = scope.ResolveNamed<IWrite>(entity.Key);

         Assert.IsInstanceOfType<CsvHelperStreamWriter>(writer);
         var row = new RowFactory(new InputContext(outputContext).RowCapacity, entity.IsMaster, false).Create();
         row[entity.GetField("id")] = 42;
         await writer.WriteAsync(new[] { row }.AsAsyncEnumerable());
      }

      await streamWriter.FlushAsync();
      Assert.IsTrue(responseBody.CanWrite);
      Assert.AreEqual("id\n42\n", Encoding.UTF8.GetString(responseBody.ToArray()).ReplaceLineEndings("\n"));
   }

   private sealed class AsyncOnlyStream : MemoryStream {
      public override void Flush() =>
         throw new InvalidOperationException("Synchronous operations are disallowed.");

      public override Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;
   }
}
