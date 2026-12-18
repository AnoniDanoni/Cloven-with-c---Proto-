using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

namespace Cloven.Revit
{
    internal static class PurgeBatch
    {
        private static readonly MethodInfo Dependencies = typeof(Element).GetMethod("GetDependentElements", new[] { typeof(ElementFilter) });
        private static readonly PropertyInfo IdValue = typeof(ElementId).GetProperty("Value") ?? typeof(ElementId).GetProperty("IntegerValue");

        internal static Result Run(Autodesk.Revit.ApplicationServices.Application app)
        {
            var files = CloverDialogs.SelectModels();
            if (files.Count == 0) return Result.Cancelled;
            var report = new StringBuilder();
            using (var progress = new BatchProgress("Batch Cleaner"))
            {
                Action<string> log = line => { report.AppendLine(line); progress.Write(line); };
                foreach (string file in files)
                {
                    Document doc = null;
                    log("[ABRINDO] " + file);
                    try
                    {
                        if (!File.Exists(file)) throw new IOException("Arquivo não encontrado");
                        if (app.Documents.Cast<Document>().Any(d => string.Equals(d.PathName, Path.GetFullPath(file), StringComparison.OrdinalIgnoreCase)))
                            throw new InvalidOperationException("Arquivo já aberto no Revit");
                        doc = ExportBatch.OpenDocument(app, file, false);
                        if (doc == null) throw new IOException("Não foi possível abrir");
                        log("[LIMPANDO] " + doc.Title);
                        int total = Purge(doc, log);
                        log("[SALVANDO] " + doc.Title);
                        doc.Save();
                        log("SUCESSO | Purge concluído: " + total + " elementos deletados. Arquivo salvo com sucesso.");
                    }
                    catch (Exception ex) { log("FALHA | " + ex.Message); }
                    finally
                    {
                        if (doc != null)
                        {
                            try { log(doc.Close(false) ? "Documento fechado" : "Documento não fechado"); }
                            catch (Exception ex) { log("Documento não fechado: " + ex.Message); }
                        }
                    }
                    log("");
                }
            }
            CloverDialogs.Report("Batch Cleaner", report.ToString());
            return Result.Succeeded;
        }

        private static bool HasNoDependencies(object element)
        {
            try
            {
                MethodInfo method = element is Element ? Dependencies : element.GetType().GetMethod("GetDependentElements", new[] { typeof(ElementFilter) });
                var ids = method == null ? null : method.Invoke(element, new object[] { null }) as ICollection<ElementId>;
                return ids != null && ids.Count <= 1;
            }
            catch { return false; }
        }

        private static IEnumerable<T> Elements<T>(Document doc) where T : Element
        {
            return new FilteredElementCollector(doc).OfClass(typeof(T)).Cast<T>();
        }

        private static bool IsSystem(Element element)
        {
            return Convert.ToInt64(IdValue.GetValue(element.Id, null)) < 0;
        }

        private static int Delete(Document doc, IEnumerable<ElementId> candidates, string description, Action<string> log)
        {
            var ids = candidates.Distinct().ToList();
            if (ids.Count == 0) return 0;
            using (var transaction = new Transaction(doc, description))
            {
                transaction.Start();
                try
                {
                    int count = doc.Delete(ids).Count;
                    if (transaction.Commit() != TransactionStatus.Committed) throw new InvalidOperationException("Transação não efetivada");
                    log("  " + description + ": " + count + " elementos deletados");
                    return count;
                }
                catch (Exception ex)
                {
                    if (transaction.GetStatus() == TransactionStatus.Started) transaction.RollBack();
                    log("  " + description + ": " + ex.Message);
                    return 0;
                }
            }
        }

        private static int Purge(Document doc, Action<string> log)
        {
            int total = 0;
            for (int iteration = 1; iteration <= 50; iteration++)
            {
                log("[Iteração " + iteration + "] Iniciando limpeza...");
                int deleted = Delete(doc, Elements<Material>(doc).Where(m => !IsSystem(m) && HasNoDependencies(m)).Select(m => m.Id), "Deletar Materiais Não Usados", log);

                var usedSymbols = new HashSet<ElementId>(Elements<FamilyInstance>(doc).Select(i => i.GetTypeId()));
                var unusedTypes = new FilteredElementCollector(doc).WhereElementIsElementType().Where(t => !IsSystem(t) &&
                    (t is FamilySymbol ? !usedSymbols.Contains(t.Id) : HasNoDependencies(t))).Select(t => t.Id);
                deleted += Delete(doc, unusedTypes, "Deletar Tipos Não Usados", log);
                deleted += Delete(doc, Elements<Family>(doc).Where(f => f.GetFamilySymbolIds().Count == 0).Select(f => f.Id), "Deletar Famílias Vazias", log);
                deleted += Delete(doc, OtherUnused(doc), "Purge Outros Elementos " + iteration, log);
                total += deleted;
                log("[Iteração " + iteration + "] Total deletado: " + deleted);
                if (deleted == 0) break;
                if (iteration == 50) log("Atingido limite máximo de iterações (50)");
            }
            return total;
        }

        private static IEnumerable<ElementId> OtherUnused(Document doc)
        {
            var ids = new HashSet<ElementId>();
            try { ids.UnionWith(Elements<View>(doc).Where(v => !v.IsTemplate && v.CanBePrinted && HasNoDependencies(v)).Select(v => v.Id)); }
            catch { }
            try
            {
                var usedGroups = new HashSet<ElementId>(Elements<Group>(doc).Select(g => g.GetTypeId()));
                ids.UnionWith(Elements<GroupType>(doc).Where(g => !usedGroups.Contains(g.Id)).Select(g => g.Id));
            }
            catch { }
            try
            {
                Category lines = doc.Settings.Categories.get_Item(BuiltInCategory.OST_Lines);
                foreach (Category style in lines.SubCategories)
                    if (HasNoDependencies(style)) ids.Add(style.Id);
            }
            catch { }
            try { ids.UnionWith(Elements<FillPatternElement>(doc).Where(HasNoDependencies).Select(p => p.Id)); }
            catch { }
            try { ids.UnionWith(Elements<ParameterFilterElement>(doc).Where(HasNoDependencies).Select(f => f.Id)); }
            catch { }

            try
            {
                var adviser = PerformanceAdviser.GetPerformanceAdviser();
                foreach (var rule in adviser.GetAllRuleIds())
                {
                    try
                    {
                        string name = adviser.GetRuleName(rule).ToLowerInvariant();
                        if (name.Contains("unused") || name.Contains("não utilizad") || name.Contains("not used"))
                            foreach (var failure in adviser.ExecuteRules(doc, new List<PerformanceAdviserRuleId> { rule }))
                                ids.UnionWith(failure.GetFailingElements());
                    }
                    catch { }
                }
            }
            catch { }
            return ids;
        }
    }
}
