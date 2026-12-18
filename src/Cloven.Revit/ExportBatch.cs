using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

namespace Cloven.Revit
{
    internal enum ExportKind { Nwc, Dwg, Ifc2x3, Ifc4, Rvt }
    internal enum ViewMode { SingleNavisworks, AllNavis }

    internal static class ExportBatch
    {
        public static Result Run(Autodesk.Revit.ApplicationServices.Application app, ExportKind kind, ViewMode mode)
        {
            List<string> files = CloverDialogs.SelectModels();
            if (files.Count == 0) return Result.Cancelled;

            string outFolder = PickFolder(kind);
            if (string.IsNullOrEmpty(outFolder)) return Result.Cancelled;
            Directory.CreateDirectory(outFolder);

            var report = new StringBuilder();
            int ok = 0, fail = 0;
            using (var progress = new BatchProgress("Batch " + kind + " Export"))
            {
                Action<string> log = line => { report.AppendLine(line); progress.Write(line); };
                foreach (string file in files)
                {
                    log("[ABRINDO] " + file);
                    foreach (ExportResult r in RunFile(app, file, outFolder, kind, mode, log: log))
                    {
                        if (r.Success) ok++; else fail++;
                        string line = (r.Success ? "[OK] " : "[ERRO] ") + file + " | " + r.Name + " | " + r.Message;
                        log(line);
                    }
                }
            }

            CloverDialogs.Report("Batch " + kind + " Export", "Processo finalizado.\r\nSucessos: " + ok + "\r\nFalhas: " + fail + "\r\n\r\n" + report);
            return Result.Succeeded;
        }

        private static List<ExportResult> RunFile(Autodesk.Revit.ApplicationServices.Application app,
            string file, string folder, ExportKind kind, ViewMode mode, string atlasName = null, Action<string> log = null)
        {
            Document doc = null;
            try
            {
                bool manual = atlasName == null;
                if (manual && (kind == ExportKind.Dwg || (kind == ExportKind.Nwc && mode == ViewMode.AllNavis)) &&
                    new[] { "onedrive", "sharepoint", "office.com", "https://", "http://" }.Any(s => file.IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0))
                    return One(file, false, "Arquivo em OneDrive/SharePoint não suportado - baixe localmente primeiro");
                if (!File.Exists(file)) return One(file, false, "arquivo nao encontrado");
                file = Path.GetFullPath(file);
                string extension = Path.GetExtension(file);
                if (!extension.Equals(".rvt", StringComparison.OrdinalIgnoreCase) &&
                    !extension.Equals(".rfa", StringComparison.OrdinalIgnoreCase))
                    return One(file, false, "entrada nao suportada pelo Cloven; use RVT/RFA");
                foreach (Document opened in app.Documents)
                    if (string.Equals(opened.PathName, file, StringComparison.OrdinalIgnoreCase))
                        return One(file, false, "arquivo ja aberto no Revit; feche o modelo antes de processar");
                Directory.CreateDirectory(folder);
                doc = OpenDocument(app, file);
                if (doc == null) return One(file, false, "nao foi possivel abrir; confira a versao e o acesso ao modelo");
                if (log != null) log("[PROCESSANDO] " + doc.Title);
                return Export(doc, file, folder, kind, mode, atlasName);
            }
            catch (Exception ex) { return One(file, false, ex.Message); }
            finally
            {
                if (doc != null)
                {
                    bool closed = CloseDocument(doc);
                    if (log != null) log((closed ? "[FECHADO] " : "[DOCUMENTO NÃO FECHADO] ") + file);
                }
            }
        }

        internal static AtlasResult RunAtlasJob(Autodesk.Revit.ApplicationServices.Application app,
            AtlasJob job, HashSet<string> destinations)
        {
            if (job == null || !Path.IsPathRooted(job.file) || !Path.IsPathRooted(job.folder))
                return new AtlasResult { success = false, message = "caminhos invalidos" };
            ExportKind kind;
            switch ((job.format ?? "").ToLowerInvariant())
            {
                case "nwc": kind = ExportKind.Nwc; break;
                case "dwg": kind = ExportKind.Dwg; break;
                case "ifc": case "ifc2x3": kind = ExportKind.Ifc2x3; break;
                case "ifc4": kind = ExportKind.Ifc4; break;
                case "rvt": kind = ExportKind.Rvt; break;
                default: return new AtlasResult { success = false, message = "formato nao suportado: " + job.format };
            }
            string name = job.name ?? SafeName(BaseName(job.file));
            if (string.IsNullOrWhiteSpace(name) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                return new AtlasResult { success = false, message = "Nome de saída inválido." };

            string source = Path.GetFullPath(job.file);
            string folder = Path.GetFullPath(job.folder);
            string staging = Path.Combine(folder, ".cloven-" + Guid.NewGuid().ToString("N"));
            ViewMode mode = job.multiple && (kind == ExportKind.Nwc || kind == ExportKind.Dwg)
                ? ViewMode.AllNavis : ViewMode.SingleNavisworks;
            try
            {
                List<ExportResult> exported = RunFile(app, source, staging, kind, mode, name);
                var failures = exported.Where(r => !r.Success).Select(r => r.Message).ToArray();
                if (failures.Length > 0)
                    return new AtlasResult { success = false, message = string.Join(" | ", failures) };

                string[] files = exported.Select(r => r.OutputPath).ToArray();
                if (files.Length == 0 || files.Any(file => !File.Exists(file)))
                    return new AtlasResult { success = false, message = "O Revit não gravou todos os arquivos esperados." };
                string[] targets = files.Select(file => Path.Combine(folder, Path.GetFileName(file))).ToArray();
                foreach (string target in targets)
                {
                    if (string.Equals(source, target, StringComparison.OrdinalIgnoreCase))
                        return new AtlasResult { success = false, message = "O destino coincide com o arquivo de entrada." };
                    if (destinations.Contains(target))
                        return new AtlasResult { success = false, message = "Outro arquivo do lote usa o mesmo destino: " + target };
                }
                for (int i = 0; i < targets.Length; i++)
                {
                    if (kind != ExportKind.Rvt && File.Exists(targets[i]))
                        File.Replace(files[i], targets[i], null);
                    else
                        File.Move(files[i], targets[i]);
                    destinations.Add(targets[i]);
                }
                return new AtlasResult { success = true, message = string.Join(" | ", targets) };
            }
            finally
            {
                try { if (Directory.Exists(staging)) Directory.Delete(staging, true); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        private static List<ExportResult> Export(Document doc, string file, string outFolder, ExportKind kind, ViewMode mode, string atlasName)
        {
            if (kind == ExportKind.Rvt)
            {
                string destination = Path.Combine(outFolder, Path.GetFileName(file));
                if (File.Exists(destination))
                    return One(Path.GetFileName(file), false, "destino ja existe; arquivo nao sobrescrito: " + destination);
                using (var options = new SaveAsOptions { OverwriteExistingFile = false })
                    doc.SaveAs(destination, options);
                return One(Path.GetFileName(file), true, destination, destination);
            }

            if (doc.IsFamilyDocument && kind != ExportKind.Dwg)
                return One(doc.Title, false, "familia nao exportada para " + kind);

            bool atlas = atlasName != null;
            List<View3D> views = FindViews(doc, mode, atlas);
            if (views.Count == 0)
                return One("Vista 3D", false, mode == ViewMode.SingleNavisworks ? "Navisworks nao encontrada" : "nenhuma vista com Navis");

            View3D primary = views.FirstOrDefault(v => v.Name.Equals("Navisworks", StringComparison.OrdinalIgnoreCase))
                ?? views.OrderBy(v => v.Name, StringComparer.OrdinalIgnoreCase).First();
            string documentName = string.IsNullOrEmpty(doc.PathName) ? doc.Title : doc.PathName;
            Func<View3D, string> exportName = view => atlasName == null
                ? ExportName(documentName, view, mode == ViewMode.AllNavis)
                : atlasName + (view == primary ? "" : "_" + SafeName(view.Name));
            if (atlas)
            {
                if (views.Select(exportName).Distinct(StringComparer.OrdinalIgnoreCase).Count() != views.Count)
                    return One("Vista 3D", false, "Os nomes das vistas geram o mesmo arquivo de saída.");
                // Publique a saída que o ATLAS verifica só depois das demais vistas.
                views = views.OrderBy(view => view == primary).ToList();
            }

            if (kind == ExportKind.Nwc) return ExportNwc(doc, outFolder, views, exportName, atlas, mode);
            if (kind == ExportKind.Dwg) return ExportDwg(doc, outFolder, views, exportName, atlas);
            return ExportIfc(doc, outFolder, views[0], exportName(views[0]) + ".ifc", kind == ExportKind.Ifc4, atlas);
        }

        private static List<View3D> FindViews(Document doc, ViewMode mode, bool atlas)
        {
            IEnumerable<View3D> views = new FilteredElementCollector(doc)
                .OfClass(typeof(View3D))
                .WhereElementIsNotElementType()
                .Cast<View3D>()
                .Where(v => !v.IsTemplate);

            if (mode == ViewMode.SingleNavisworks)
                return views.Where(v => string.Equals(v.Name, "Navisworks", atlas ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)).Take(1).ToList();
            return views.Where(v => v.Name.IndexOf("navis", StringComparison.OrdinalIgnoreCase) >= 0).ToList();
        }

        private static List<ExportResult> ExportNwc(Document doc, string outFolder, List<View3D> views, Func<View3D, string> exportName, bool atlas, ViewMode mode)
        {
            var results = new List<ExportResult>();
            MethodInfo export = FindExportOverload(doc, typeof(NavisworksExportOptions));
            if (export == null)
                return One("NWC", false, "API NWC indisponivel; confira Navisworks Exporter da versao do Revit");

            foreach (View3D view in views)
            {
                try
                {
                    string name = exportName(view);
                    var opts = new NavisworksExportOptions();
                    SetEnumProperty(opts, "Coordinates", "Shared");
                    SetProperty(opts, "ExportRoomAsAttribute", true);
                    SetProperty(opts, "ExportLinks", !atlas && mode == ViewMode.SingleNavisworks);
                    SetProperty(opts, "ExportElementIds", true);
                    SetEnumProperty(opts, "ExportScope", "View");
                    SetProperty(opts, "ViewId", view.Id);

                    if (atlas) HideExternalRefsInView(doc, view);
                    bool success = InvokeExport(doc, export, outFolder, name, opts, atlas || mode == ViewMode.AllNavis ? view : null);
                    string expected = Path.Combine(outFolder, name + ".nwc");
                    results.Add(new ExportResult(view.Name, success && File.Exists(expected),
                        File.Exists(expected) ? expected : "O exportador NWC não gravou o arquivo.", expected));
                }
                catch (Exception ex) { results.Add(new ExportResult(view.Name, false, ex.GetBaseException().Message, null)); }
            }
            return results;
        }

        private static List<ExportResult> ExportDwg(Document doc, string outFolder, List<View3D> views,
            Func<View3D, string> exportName, bool atlas)
        {
            var results = new List<ExportResult>();
            DWGExportOptions opts = GetDwgOptions(doc);
            opts.FileVersion = ACADVersion.R2013;
            opts.ExportingAreas = false;
            opts.ExportOfSolids = SolidGeometry.ACIS;
            if (atlas) opts.MergedViews = true;

            foreach (View3D view in views)
            {
                try
                {
                    var ids = new List<ElementId> { view.Id };
                    string name = exportName(view);
                    if (atlas) HideExternalRefsInView(doc, view);
                    bool exported = doc.Export(outFolder, name, ids, opts);
                    results.Add(new ExportResult(view.Name, exported, exported ? "Exportado" : "falha no Export",
                        Path.Combine(outFolder, name + ".dwg")));
                }
                catch (Exception ex) { results.Add(new ExportResult(view.Name, false, ex.Message, null)); }
            }
            return results;
        }

        private static List<ExportResult> ExportIfc(Document doc, string outFolder, View3D view, string name, bool ifc4, bool atlas)
        {
            var opts = new IFCExportOptions();
            opts.FileVersion = (IFCVersion)Enum.Parse(typeof(IFCVersion), ifc4 ? "IFC4" : "IFC2x3");
            opts.FilterViewId = view.Id;
            try { SetProperty(opts, "SpaceBoundaries", 1); } catch { }
            try { SetProperty(opts, "ExportBaseQuantities", true); } catch { }
            if (atlas) HideExternalRefsInView(doc, view);

            using (Transaction tx = new Transaction(doc, "Export IFC"))
            {
                tx.Start();
                try
                {
                    bool ok = doc.Export(outFolder, name, opts);
                    if (ok) tx.Commit(); else tx.RollBack();
                    string path = Path.Combine(outFolder, name);
                    return One(view.Name, ok, ok ? path : "falha no Export", path);
                }
                catch (Exception ex)
                {
                    tx.RollBack();
                    return One(view.Name, false, ex.Message);
                }
            }
        }

        private static void HideExternalRefsInView(Document doc, View3D view)
        {
            using (Transaction tx = new Transaction(doc, "Ocultar imports e vinculos"))
            {
                tx.Start();
                HideExternalRefs(doc, view);
                tx.Commit();
            }
        }

        private static void HideExternalRefs(Document doc, View3D view)
        {
            List<ElementId> ids = new FilteredElementCollector(doc)
                .WhereElementIsNotElementType()
                .Where(e => e is RevitLinkInstance || e is ImportInstance)
                .Select(e => e.Id)
                .ToList();
            if (ids.Count > 0) view.HideElements(ids);
        }

        private static DWGExportOptions GetDwgOptions(Document doc)
        {
            ExportDWGSettings settings = new FilteredElementCollector(doc).OfClass(typeof(ExportDWGSettings)).FirstElement() as ExportDWGSettings;
            MethodInfo method = settings == null ? null : settings.GetType().GetMethod("GetDWGExportOptions");
            if (method != null)
            {
                DWGExportOptions options = method.Invoke(settings, null) as DWGExportOptions;
                if (options != null) return options;
            }
            return new DWGExportOptions();
        }

        internal static Document OpenDocument(Autodesk.Revit.ApplicationServices.Application app, string file, bool closeWorksets = true)
        {
            try
            {
                ModelPath path = ModelPathUtils.ConvertUserVisiblePathToModelPath(file);
                var opts = new OpenOptions();
                opts.DetachFromCentralOption = DetachFromCentralOption.DetachAndDiscardWorksets;
                SetProperty(opts, "Audit", false);
                if (closeWorksets) opts.SetOpenWorksetsConfiguration(new WorksetConfiguration(WorksetConfigurationOption.CloseAllWorksets));
                return app.OpenDocumentFile(path, opts);
            }
            catch
            {
                try
                {
                    BasicFileInfo info = BasicFileInfo.Extract(file);
                    if (info.IsWorkshared) return null;
                    return app.OpenDocumentFile(file);
                }
                catch { return null; }
            }
        }

        private static bool CloseDocument(Document doc)
        {
            try { return doc.Close(false); } catch { return false; }
        }

        private static MethodInfo FindExportOverload(Document doc, Type optionsType)
        {
            foreach (MethodInfo method in doc.GetType().GetMethods().Where(m => m.Name == "Export"))
                if (method.GetParameters().Any(p => p.ParameterType == optionsType))
                    return method;
            return null;
        }

        private static bool InvokeExport(Document doc, MethodInfo method, string folder, string name, NavisworksExportOptions opts, View3D view)
        {
            ParameterInfo[] parameters = method.GetParameters();
            object[] args = new object[parameters.Length];
            int strings = 0;
            for (int i = 0; i < parameters.Length; i++)
            {
                Type t = parameters[i].ParameterType;
                if (t == typeof(NavisworksExportOptions)) args[i] = opts;
                else if (t == typeof(string)) args[i] = strings++ == 0 ? folder : name;
                else if (t == typeof(ViewSet) && view != null)
                {
                    var set = new ViewSet();
                    set.Insert(view);
                    args[i] = set;
                }
                else if (t == typeof(bool)) args[i] = false;
                else args[i] = t.IsValueType ? Activator.CreateInstance(t) : null;
            }

            object result = method.Invoke(doc, args);
            return result == null || (result is bool && (bool)result);
        }

        private static void SetProperty(object target, string property, object value)
        {
            PropertyInfo prop = target.GetType().GetProperty(property);
            if (prop != null && prop.CanWrite) prop.SetValue(target, value, null);
        }

        private static void SetEnumProperty(object target, string property, string value)
        {
            PropertyInfo prop = target.GetType().GetProperty(property);
            if (prop != null && prop.CanWrite)
                prop.SetValue(target, Enum.Parse(prop.PropertyType, value), null);
        }

        private static string PickFolder(ExportKind kind)
        {
            return CloverDialogs.SelectFolder("Selecione o diretório de saída para " + kind);
        }

        private static string BaseName(string file)
        {
            return RemoveDesanexado(Path.GetFileNameWithoutExtension(file));
        }

        private static string RemoveDesanexado(string value)
        {
            return Regex.Replace(value, @"_desanexado - Navisworks|[_ ]desanexado|- desanexado|desanexado", "", RegexOptions.IgnoreCase).Trim(' ', '_', '-');
        }

        private static string SafeName(string value)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) value = value.Replace(c, '_');
            return string.IsNullOrWhiteSpace(value) ? "export" : value.Trim();
        }

        private static string ExportName(string file, View3D view, bool includeView)
        {
            string name = BaseName(file);
            string viewName = Regex.Replace(RemoveDesanexado(view.Name), @" - Navisworks|[_ ]Navisworks|Navisworks - |Navisworks_|Navisworks", "", RegexOptions.IgnoreCase).Trim(' ', '_', '-');
            return SafeName(includeView && viewName.Length > 0 ? name + " - " + viewName : name);
        }

        private static List<ExportResult> One(string name, bool success, string message, string outputPath = null)
        {
            return new List<ExportResult> { new ExportResult(name, success, message, outputPath) };
        }

    }

    internal class ExportResult
    {
        public string Name { get; private set; }
        public bool Success { get; private set; }
        public string Message { get; private set; }
        public string OutputPath { get; private set; }

        public ExportResult(string name, bool success, string message, string outputPath)
        {
            Name = name;
            Success = success;
            Message = message;
            OutputPath = outputPath;
        }
    }
}
