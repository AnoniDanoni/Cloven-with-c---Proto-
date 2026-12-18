using Autodesk.Revit.UI;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Cloven.Revit
{
    internal static class SetManager
    {
        internal static Result Run()
        {
            using (var form = CloverDialogs.Window("Gerenciar Sets de arquivos", 400, 230))
            {
                CloverDialogs.AddButton(form, "Criar novo TXT", 30, 15, 320, 40, (s, e) => Execute(Create));
                CloverDialogs.AddButton(form, "Atualizar existente (adicionar)", 30, 65, 320, 40, (s, e) => Execute(Update));
                CloverDialogs.AddButton(form, "Remover de existente", 30, 115, 320, 40, (s, e) => Execute(Remove));
                form.ShowDialog();
            }
            return Result.Succeeded;
        }

        private static void Execute(Action action)
        {
            try { action(); }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Erro"); }
        }

        private static List<string> SelectFiles()
        {
            return CloverDialogs.SelectFiles("Selecione arquivos RVT / RFA / DWG (Cancelar fecha seleção)",
                "Arquivos Revit/Navisworks (*.rvt;*.rfa;*.dwg)|*.rvt;*.rfa;*.dwg|Todos (*.*)|*.*");
        }

        private static void Create()
        {
            var files = SelectFiles();
            if (files.Count == 0) { MessageBox.Show("Nenhum arquivo selecionado. Operação cancelada."); return; }
            using (var dialog = new SaveFileDialog { Title = "Salvar novo TXT", Filter = CloverDialogs.SetFilter, DefaultExt = "txt" })
            {
                if (dialog.ShowDialog() != DialogResult.OK) return;
                string path = dialog.FileName;
                if (!Path.GetExtension(path).Equals(".txt", StringComparison.OrdinalIgnoreCase)) path += ".txt";
                File.WriteAllLines(path, files, CloverDialogs.Utf8);
                MessageBox.Show("Novo TXT criado:\n" + path + "\nTotal: " + files.Count);
            }
        }

        private static void Update()
        {
            string path = CloverDialogs.SelectSet("Selecione o TXT existente para atualizar");
            if (path == null) return;
            var existing = CloverDialogs.ReadSet(path);
            var known = new HashSet<string>(existing, StringComparer.OrdinalIgnoreCase);
            var files = SelectFiles();
            if (files.Count == 0) { MessageBox.Show("Nenhum arquivo selecionado para adicionar."); return; }
            var added = files.Where(known.Add).ToArray();
            if (added.Length == 0) { MessageBox.Show("Nenhuma nova entrada para adicionar. Arquivo não foi modificado."); return; }
            WriteSet(path, existing.Concat(added));
            MessageBox.Show("TXT atualizado:\n" + path + "\nAdicionados: " + added.Length + "\nTotal final: " + known.Count);
        }

        private static void Remove()
        {
            string path = CloverDialogs.SelectSet("Selecione o TXT existente para remover itens");
            if (path == null) return;
            var existing = CloverDialogs.ReadSet(path);
            if (existing.Length == 0) { MessageBox.Show("O TXT está vazio. Nada para remover."); return; }
            using (var form = CloverDialogs.Window("Remover do TXT", 600, 400))
            {
                var list = new CheckedListBox { Location = new Point(20, 20), Size = new Size(540, 280), CheckOnClick = true, HorizontalScrollbar = true };
                list.Items.AddRange(existing);
                form.Controls.Add(list);
                CloverDialogs.AddButton(form, "Remover Selecionados", 20, 320, 180, 30, (s, e) => Execute(() =>
                {
                    if (list.CheckedItems.Count == 0) { MessageBox.Show("Nenhum item selecionado para remover."); return; }
                    var updated = existing.Where((item, index) => !list.GetItemChecked(index)).ToArray();
                    WriteSet(path, updated);
                    MessageBox.Show("Itens removidos: " + list.CheckedItems.Count + "\nTotal final: " + updated.Length);
                    form.Close();
                }));
                CloverDialogs.AddButton(form, "Fechar", 380, 320, 180, 30, (s, e) => form.Close());
                form.ShowDialog();
            }
        }

        private static void WriteSet(string path, IEnumerable<string> lines)
        {
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllLines(temporary, lines, CloverDialogs.Utf8);
                File.Replace(temporary, path, null);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }

        internal static Result Analyze()
        {
            string path = CloverDialogs.SelectSet("Selecione um arquivo TXT");
            if (path == null) return Result.Cancelled;
            try
            {
                var groups = CloverDialogs.ReadSet(path).GroupBy(item =>
                {
                    string[] parts = item.Split('\\');
                    return parts.Length > 1 ? parts[parts.Length - 2] : "Raiz";
                }).OrderBy(group => group.Key, StringComparer.Ordinal);
                CloverDialogs.Report("Analisar set", string.Join("\r\n\r\n", groups.Select(group =>
                    "PASTA: " + group.Key + " (" + group.Count() + " itens)\r\n" + string.Join("\r\n", group.OrderBy(item => item, StringComparer.Ordinal).Select(item => "  " + item)))));
                return Result.Succeeded;
            }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Erro de Leitura"); return Result.Failed; }
        }
    }
}
