using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

namespace Cloven.Revit
{
    internal enum ExportKind { Nwc, Dwg, Ifc2x3, Ifc4, Rvt }
    internal enum ViewMode { SingleNavisworks, AllNavis }

    internal static class ExportBatch
    {
        public static Result Run(Autodesk.Revit.ApplicationServices.Application app, ExportKind kind, ViewMode mode)
        {
            List<string> files = PickFiles();
            if (files.Count == 0) return Result.Cancelled;

            string outFolder = PickFolder(kind);
            if (string.IsNullOrEmpty(outFolder)) return Result.Cancelled;
            Directory.CreateDirectory(outFolder);

            var report = new StringBuilder();
            int ok = 0, fail = 0;
            foreach (string file in files)
            {
                Document doc = OpenDocument(app, file);
                if (doc == null)
                {
                    fail++;
                    report.AppendLine("[ERRO] " + file + " | nao foi possivel abrir");
                    continue;
                }

                try
                {
                    List<ExportResult> results = Export(doc, file, outFolder, kind, mode);
                    foreach (ExportResult r in results)
                    {
                        if (r.Success) ok++; else fail++;
                        report.AppendLine((r.Success ? "[OK] " : "[ERRO] ") + doc.Title + " | " + r.Name + " | " + r.Message);
                    }
                }
                catch (Exception ex)
                {
                    fail++;
                    report.AppendLine("[ERRO] " + doc.Title + " | " + ex.Message);
                }
                finally
                {
                    CloseDocument(doc);
                }
            }

            TaskDialog.Show("Cloven Export", "Concluido.\nSucessos: " + ok + "\nFalhas: " + fail + "\n\n" + TrimReport(report.ToString()));
            return Result.Succeeded;
        }

        private static List<ExportResult> Export(Document doc, string file, string outFolder, ExportKind kind, ViewMode mode)
        {
            if (kind == ExportKind.Rvt)
            {
                string destination = Path.Combine(outFolder, Path.GetFileName(file));
                if (File.Exists(destination))
                    return One(Path.GetFileName(file), false, "destino ja existe; arquivo nao sobrescrito: " + destination);
                using (var options = new SaveAsOptions { OverwriteExistingFile = false })
                    doc.SaveAs(destination, options);
                return One(Path.GetFileName(file), true, destination);
            }

            if (doc.IsFamilyDocument && kind != ExportKind.Dwg)
                return One(doc.Title, false, "familia nao exportada para " + kind);

            List<View3D> views = FindViews(doc, mode);
            if (views.Count == 0)
                return One("Vista 3D", false, mode == ViewMode.SingleNavisworks ? "Navisworks nao encontrada" : "nenhuma vista com Navis");

            if (kind == ExportKind.Nwc) return ExportNwc(doc, file, outFolder, views);
            if (kind == ExportKind.Dwg) return ExportDwg(doc, file, outFolder, views);
            return ExportIfc(doc, file, outFolder, views[0], kind == ExportKind.Ifc4);
        }

        private static List<View3D> FindViews(Document doc, ViewMode mode)
        {
            IEnumerable<View3D> views = new FilteredElementCollector(doc)
                .OfClass(typeof(View3D))
                .Cast<View3D>()
                .Where(v => !v.IsTemplate);

            if (mode == ViewMode.SingleNavisworks)
                return views.Where(v => string.Equals(v.Name, "Navisworks", StringComparison.OrdinalIgnoreCase)).Take(1).ToList();
            return views.Where(v => v.Name.IndexOf("navis", StringComparison.OrdinalIgnoreCase) >= 0).ToList();
        }

        private static List<ExportResult> ExportNwc(Document doc, string file, string outFolder, List<View3D> views)
        {
            var results = new List<ExportResult>();
            MethodInfo export = FindExportOverload(doc, typeof(NavisworksExportOptions));
            if (export == null)
                return One("NWC", false, "API NWC indisponivel; confira Navisworks Exporter da versao do Revit");

            foreach (View3D view in views)
            {
                string name = ExportName(file, view, views.Count > 1);
                var opts = new NavisworksExportOptions();
                SetEnumProperty(opts, "Coordinates", "Shared");
                SetProperty(opts, "ExportRoomAsAttribute", true);
                SetProperty(opts, "ExportLinks", false);
                SetProperty(opts, "ExportElementIds", true);
                SetEnumProperty(opts, "ExportScope", "View");
                SetProperty(opts, "ViewId", view.Id);

                bool success = WithLinksHidden(doc, view, () => InvokeExport(doc, export, outFolder, name, opts, view));
                string expected = Path.Combine(outFolder, name + ".nwc");
                results.Add(new ExportResult(view.Name, success || File.Exists(expected), File.Exists(expected) ? expected : "export chamado"));
            }
            return results;
        }

        private static List<ExportResult> ExportDwg(Document doc, string file, string outFolder, List<View3D> views)
        {
            var results = new List<ExportResult>();
            DWGExportOptions opts = GetDwgOptions(doc);
            opts.FileVersion = ACADVersion.R2013;
            opts.ExportingAreas = false;
            opts.ExportOfSolids = SolidGeometry.ACIS;

            foreach (View3D view in views)
            {
                var ids = new List<ElementId> { view.Id };
                string name = ExportName(file, view, views.Count > 1);
                bool exported = WithLinksHidden(doc, view, () => doc.Export(outFolder, name, ids, opts));
                results.Add(new ExportResult(view.Name, exported, exported ? "Exportado" : "falha no Export"));
            }
            return results;
        }

        private static List<ExportResult> ExportIfc(Document doc, string file, string outFolder, View3D view, bool ifc4)
        {
            string name = SafeName(BaseName(file)) + ".ifc";
            var opts = new IFCExportOptions();
            opts.FileVersion = (IFCVersion)Enum.Parse(typeof(IFCVersion), ifc4 ? "IFC4" : "IFC2x3");
            opts.FilterViewId = view.Id;
            SetProperty(opts, "SpaceBoundaries", 1);
            SetProperty(opts, "ExportBaseQuantities", true);
            HideExternalRefsInView(doc, view);

            using (Transaction tx = new Transaction(doc, "Export IFC"))
            {
                tx.Start();
                try
                {
                    bool ok = doc.Export(outFolder, name, opts);
                    if (ok) tx.Commit(); else tx.RollBack();
                    return One(view.Name, ok, ok ? Path.Combine(outFolder, name) : "falha no Export");
                }
                catch (Exception ex)
                {
                    tx.RollBack();
                    return One(view.Name, false, ex.Message);
                }
            }
        }

        private static bool WithLinksHidden(Document doc, View3D view, Func<bool> export)
        {
            HideExternalRefsInView(doc, view);
            return export();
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

        private static Document OpenDocument(Autodesk.Revit.ApplicationServices.Application app, string file)
        {
            try
            {
                BasicFileInfo info = BasicFileInfo.Extract(file);
                ModelPath path = ModelPathUtils.ConvertUserVisiblePathToModelPath(file);
                var opts = new OpenOptions();
                opts.DetachFromCentralOption = DetachFromCentralOption.DetachAndDiscardWorksets;
                SetProperty(opts, "Audit", false);
                opts.SetOpenWorksetsConfiguration(new WorksetConfiguration(WorksetConfigurationOption.CloseAllWorksets));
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

        private static void CloseDocument(Document doc)
        {
            try { doc.Close(false); } catch { }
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
                else if (t == typeof(ViewSet))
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

        private static List<string> PickFiles()
        {
            var files = new List<string>();
            using (var dlg = new OpenFileDialog())
            {
                dlg.Title = "Selecione RVT/RFA ou TXT - Cancelar conclui a selecao";
                dlg.Filter = "Revit/TXT (*.rvt;*.rfa;*.txt)|*.rvt;*.rfa;*.txt|Todos (*.*)|*.*";
                dlg.Multiselect = true;
                while (dlg.ShowDialog() == DialogResult.OK)
                {
                    foreach (string file in dlg.FileNames)
                    {
                        if (Path.GetExtension(file).Equals(".txt", StringComparison.OrdinalIgnoreCase))
                            files.AddRange(File.ReadAllLines(file).Where(File.Exists));
                        else if (File.Exists(file))
                            files.Add(file);
                    }
                    dlg.FileName = string.Empty;
                }
            }
            return files.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        private static string PickFolder(ExportKind kind)
        {
            using (var dlg = new FolderBrowserDialog())
            {
                dlg.Description = "Selecione a pasta de saida para " + kind;
                return dlg.ShowDialog() == DialogResult.OK ? dlg.SelectedPath : null;
            }
        }

        private static string BaseName(string file)
        {
            return RemoveDesanexado(Path.GetFileNameWithoutExtension(file));
        }

        private static string RemoveDesanexado(string value)
        {
            foreach (string suffix in new[] { "_desanexado - Navisworks", "_Desanexado - Navisworks", "_DESANEXADO - Navisworks", "_desanexado", "_Desanexado", "_DESANEXADO" })
                value = value.Replace(suffix, "");
            return value.Trim();
        }

        private static string SafeName(string value)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) value = value.Replace(c, '_');
            return string.IsNullOrWhiteSpace(value) ? "export" : value.Trim();
        }

        private static string ExportName(string file, View3D view, bool includeView)
        {
            string name = SafeName(BaseName(file));
            return includeView ? name + "_" + SafeName(view.Name) : name;
        }

        private static List<ExportResult> One(string name, bool success, string message)
        {
            return new List<ExportResult> { new ExportResult(name, success, message) };
        }

        private static string TrimReport(string text)
        {
            return text.Length <= 1800 ? text : text.Substring(0, 1800) + "\n...";
        }
    }

    internal class ExportResult
    {
        public string Name { get; private set; }
        public bool Success { get; private set; }
        public string Message { get; private set; }

        public ExportResult(string name, bool success, string message)
        {
            Name = name;
            Success = success;
            Message = message;
        }
    }
}
