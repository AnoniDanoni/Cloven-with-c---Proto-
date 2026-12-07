using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using Autodesk.Revit.UI;

namespace Cloven.Revit
{
    internal sealed class AtlasBridge : IExternalEventHandler, IDisposable
    {
        private readonly object sync = new object();
        private readonly ExternalEvent externalEvent;
        private readonly Thread listener;
        private readonly string version;
        private readonly Dictionary<string, Batch> batches = new Dictionary<string, Batch>();
        private readonly Queue<string> batchOrder = new Queue<string>();
        private NamedPipeServerStream pipe;
        private volatile bool stopped;
        private Batch active;

        private sealed class Batch
        {
            public AtlasJob[] Jobs;
            public string State = "pending";
            public readonly List<AtlasResult> Results = new List<AtlasResult>();
        }

        public AtlasBridge(string version)
        {
            this.version = version;
            externalEvent = ExternalEvent.Create(this);
            listener = new Thread(Listen) { IsBackground = true, Name = "Cloven - ATLAS" };
            listener.Start();
        }

        private void Listen()
        {
            var security = new PipeSecurity();
            security.SetAccessRuleProtection(true, false);
            security.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User,
                PipeAccessRights.FullControl, AccessControlType.Allow));
            while (!stopped)
            {
                try
                {
                    using (var connection = new NamedPipeServerStream(
                        "ClovenAtlas-" + Process.GetCurrentProcess().Id, PipeDirection.InOut, 1,
                        PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 65536, 65536, security))
                    {
                        lock (sync)
                        {
                            if (stopped) return;
                            pipe = connection;
                        }
                        connection.WaitForConnection();
                        var serializer = new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 };
                        using (var reader = new StreamReader(connection, new UTF8Encoding(false), false, 65536, true))
                        {
                            var incoming = reader.ReadLineAsync();
                            if (!incoming.Wait(5000)) continue;
                            object answer;
                            try { answer = Handle(serializer.Deserialize<AtlasRequest>(incoming.Result)); }
                            catch (Exception ex) { answer = new { result = "error", message = ex.Message }; }
                            byte[] bytes = Encoding.UTF8.GetBytes(serializer.Serialize(answer) + "\n");
                            var writing = connection.BeginWrite(bytes, 0, bytes.Length, null, null);
                            using (WaitHandle completed = writing.AsyncWaitHandle)
                            {
                                if (!completed.WaitOne(5000)) continue;
                                connection.EndWrite(writing);
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    if (!stopped)
                    {
                        Trace.WriteLine("Cloven ATLAS: " + ex);
                        Thread.Sleep(250);
                    }
                }
                finally { lock (sync) { pipe = null; } }
            }
        }

        private object Handle(AtlasRequest request)
        {
            lock (sync)
            {
                if (request == null) return Error("Pedido vazio.");
                if (request.command == "PING")
                    return new { result = "ok", protocol = 2, version = version, state = active == null ? "idle" : active.State };
                if (request.command == "STATUS")
                {
                    Batch batch;
                    if (request.id == null || !batches.TryGetValue(request.id, out batch)) return Error("Lote não encontrado.");
                    var results = request.offset.HasValue
                        ? batch.Results.Skip(request.offset.Value).Take(100).ToArray()
                        : batch.Results.ToArray();
                    return new { result = "ok", state = batch.State, results = results };
                }
                if (request.command != "RUN") return Error("Comando desconhecido.");
                Guid parsed;
                if (!Guid.TryParseExact(request.id, "N", out parsed)) return Error("Identificador invalido.");
                if (batches.ContainsKey(request.id)) return new { result = "ok" };
                if (active != null && active.State != "done") return Error("O Cloven já está processando outro lote.");
                if (request.jobs == null || request.jobs.Length == 0 || request.jobs.Length > 5000)
                    return Error("Informe de 1 a 5000 arquivos por lote.");
                if (externalEvent.Raise() != ExternalEventRequest.Accepted)
                    return Error("O Revit recusou o comando. Aguarde ficar disponível e repita.");
                active = new Batch { Jobs = request.jobs };
                batches.Add(request.id, active);
                batchOrder.Enqueue(request.id);
                if (batchOrder.Count > 8) batches.Remove(batchOrder.Dequeue());
                return new { result = "ok" };
            }
        }

        private static object Error(string message)
        {
            return new { result = "error", message = message };
        }

        public void Execute(UIApplication application)
        {
            Batch batch;
            lock (sync) { batch = active; batch.State = "running"; }
            try
            {
                var destinations = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (AtlasJob job in batch.Jobs)
                {
                    AtlasResult result;
                    try { result = ExportBatch.RunAtlasJob(application.Application, job, destinations); }
                    catch (Exception ex) { result = new AtlasResult { success = false, message = ex.Message }; }
                    lock (sync) { batch.Results.Add(result); }
                }
            }
            finally { lock (sync) { batch.Jobs = null; batch.State = "done"; } }
        }

        public string GetName() { return "Cloven - carregar arquivos do ATLAS"; }

        public void Dispose()
        {
            stopped = true;
            lock (sync) { if (pipe != null) pipe.Dispose(); }
            listener.Join(1500);
            externalEvent.Dispose();
        }
    }

    public class AtlasRequest
    {
        public string command { get; set; }
        public string id { get; set; }
        public AtlasJob[] jobs { get; set; }
        public int? offset { get; set; }
    }

    public class AtlasJob
    {
        public string file { get; set; }
        public string folder { get; set; }
        public string format { get; set; }
        public bool multiple { get; set; }
        public string name { get; set; }
    }

    public class AtlasResult
    {
        public bool success { get; set; }
        public string message { get; set; }
    }
}
