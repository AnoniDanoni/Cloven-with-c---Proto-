using Autodesk.Revit.UI;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace Cloven.Revit
{
    internal static class FileManager
    {
        internal static Result OpenTutorial()
        {
            try
            {
                string path = Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), "Resources", "Procedimento para instalação CLOVER.pptx");
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
                return Result.Succeeded;
            }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Tutorial"); return Result.Failed; }
        }

        internal static Result CleanNames()
        {
            var files = CloverDialogs.SelectFiles("Selecione arquivos Autodesk que estejam \"desanexados\"",
                "Arquivos Autodesk (*.rvt;*.rfa;*.dwg;*.nwc;*.ifc)|*.rvt;*.rfa;*.dwg;*.nwc;*.ifc|Todos (*.*)|*.*");
            if (files.Count == 0) return Result.Cancelled;
            string preview = string.Join("\n", files.Take(10).Select(Path.GetFileName));
            if (files.Count > 10) preview += "\n... e mais " + (files.Count - 10) + " arquivos";
            if (MessageBox.Show("Você selecionou " + files.Count + " arquivos:\n\n" + preview +
                "\n\nDeseja remover '_desanexado' do nome destes arquivos?", "Confirmar Operação", MessageBoxButtons.YesNo) != DialogResult.Yes)
                return Result.Cancelled;

            var successes = new List<string>();
            var failures = new List<string>();
            foreach (string file in files)
            {
                try
                {
                    if (!File.Exists(file)) throw new IOException("Arquivo não encontrado");
                    string name = Path.GetFileNameWithoutExtension(file);
                    if (name.IndexOf("_desanexado", StringComparison.OrdinalIgnoreCase) < 0)
                        throw new IOException("Não contém '_desanexado' no nome");
                    string clean = Regex.Replace(name, @"_desanexado - Navisworks|[_ ]desanexado", "", RegexOptions.IgnoreCase);
                    clean = clean.Replace("__", "_").Replace("  ", " ").Trim('_').Trim();
                    if (string.IsNullOrWhiteSpace(clean)) throw new IOException("Novo nome inválido");
                    string destination = Path.Combine(Path.GetDirectoryName(file), clean + Path.GetExtension(file));
                    if (string.Equals(file, destination, StringComparison.OrdinalIgnoreCase)) throw new IOException("Novo nome seria igual ao original");
                    if (File.Exists(destination)) throw new IOException("Arquivo de destino já existe: " + Path.GetFileName(destination));
                    File.Move(file, destination);
                    successes.Add("OK: " + Path.GetFileName(file) + " - Renomeado para: " + Path.GetFileName(destination));
                }
                catch (Exception ex) { failures.Add("ERRO: " + Path.GetFileName(file) + " - " + ex.Message); }
            }
            CloverDialogs.Report("Concluído", "RESUMO: " + successes.Count + " renomeados | " + failures.Count + " erros\r\n\r\n" +
                "ARQUIVOS RENOMEADOS:\r\n" + string.Join("\r\n", successes) + "\r\n\r\nARQUIVOS NAO PROCESSADOS:\r\n" + string.Join("\r\n", failures));
            return Result.Succeeded;
        }

        private static int? ConfigureBackup()
        {
            using (var form = CloverDialogs.Window("Configuração de Backup", 450, 260))
            {
                form.Controls.Add(new Label { Text = "Quantas pastas contar para trás?", Font = new Font("Segoe UI", 11, FontStyle.Bold), Location = new Point(30, 12), Size = new Size(380, 30) });
                var value = new Label { Text = "Níveis: 2", Font = new Font("Segoe UI", 12, FontStyle.Bold), ForeColor = Color.FromArgb(0, 122, 144),
                    Location = new Point(30, 55), Size = new Size(380, 30), TextAlign = ContentAlignment.MiddleCenter };
                var track = new TrackBar { Minimum = 0, Maximum = 4, Value = 2, TickStyle = TickStyle.BottomRight, TickFrequency = 1, Location = new Point(30, 95), Size = new Size(380, 50) };
                track.ValueChanged += (s, e) => value.Text = "Níveis: " + track.Value;
                form.Controls.Add(value);
                form.Controls.Add(track);
                var confirm = CloverDialogs.AddButton(form, "Confirmar", 30, 150, 380, 45, (s, e) => form.DialogResult = DialogResult.OK);
                confirm.Font = new Font("Segoe UI", 10, FontStyle.Bold);
                confirm.BackColor = Color.FromArgb(0, 122, 204);
                confirm.ForeColor = Color.White;
                return form.ShowDialog() == DialogResult.OK ? (int?)track.Value : null;
            }
        }

        private static DialogResult BackupConflict()
        {
            using (var form = CloverDialogs.Window("Arquivos Existentes", 400, 230))
            {
                CloverDialogs.AddButton(form, "Sobrescrever todos", 40, 20, 300, 40, (s, e) => form.DialogResult = DialogResult.Yes);
                CloverDialogs.AddButton(form, "Criar nova versão para todos", 40, 70, 300, 40, (s, e) => form.DialogResult = DialogResult.No);
                CloverDialogs.AddButton(form, "Cancelar", 40, 120, 300, 40, (s, e) => form.DialogResult = DialogResult.Cancel);
                return form.ShowDialog();
            }
        }

        private static string BackupDestination(string file, string reference, string destinationFolder)
        {
            string parent = Path.GetDirectoryName(file);
            string prefix = reference.TrimEnd('\\') + "\\";
            string relative = parent.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? parent.Substring(prefix.Length) : "";
            return Path.Combine(destinationFolder, relative, Path.GetFileName(file));
        }

        internal static Result Backup()
        {
            try
            {
                int? levels = ConfigureBackup();
                if (!levels.HasValue) return Result.Cancelled;
                var files = CloverDialogs.SelectFiles("Selecione arquivos RVT / RFA / DWG (Cancelar fecha seleção)",
                    "Arquivos Autodesk (*.rvt;*.rfa;*.dwg;*.nwc;*.ifc;*.nwf;*.nwd)|*.rvt;*.rfa;*.dwg;*.nwc;*.ifc;*.nwf;*.nwd|Text Files (*.txt)|*.txt|Todos (*.*)|*.*",
                    paths => paths.Length == 1 && Path.GetExtension(paths[0]).Equals(".txt", StringComparison.OrdinalIgnoreCase)
                        ? CloverDialogs.ReadSet(paths[0], true).Select(p => Path.IsPathRooted(p) ? p : Path.Combine(Path.GetDirectoryName(paths[0]), p)) : paths);
                if (files.Count == 0) return Result.Cancelled;
                var valid = files.Where(File.Exists).Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                var invalid = files.Where(p => !File.Exists(p)).ToList();
                if (invalid.Count > 0)
                    MessageBox.Show("Arquivos inválidos ou não encontrados (" + invalid.Count + "):\n" + string.Join("\n", invalid.Take(5).Select(Path.GetFileName)) +
                        (invalid.Count > 5 ? "\n... e mais " + (invalid.Count - 5) + " arquivo(s)" : ""), "Aviso");
                if (valid.Count == 0) { MessageBox.Show("Nenhum arquivo válido para processar.", "Erro"); return Result.Cancelled; }
                string folder = CloverDialogs.SelectFolder("Selecione o diretório de backup");
                if (folder == null) return Result.Cancelled;
                string reference = valid.Select(Path.GetDirectoryName).OrderByDescending(p => p.Count(c => c == '\\')).First();
                for (int i = 0; i < levels.Value; i++) reference = Path.GetDirectoryName(reference) ?? reference;
                var targets = valid.Select(file => BackupDestination(file, reference, folder)).ToArray();
                DialogResult choice = DialogResult.None;
                if (targets.Any(File.Exists) || targets.Distinct(StringComparer.OrdinalIgnoreCase).Count() != targets.Length)
                {
                    choice = BackupConflict();
                    if (choice != DialogResult.Yes && choice != DialogResult.No) return Result.Cancelled;
                }
                var successes = new List<string>();
                var failures = new List<string>();
                for (int i = 0; i < valid.Count; i++)
                {
                    string file = valid[i], target = targets[i];
                    try
                    {
                        if (File.Exists(target) && choice == DialogResult.No)
                        {
                            string basename = Path.GetFileNameWithoutExtension(target) + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + "_backup";
                            string directory = Path.GetDirectoryName(target), extension = Path.GetExtension(target);
                            target = Path.Combine(directory, basename + extension);
                            for (int version = 2; File.Exists(target); version++) target = Path.Combine(directory, basename + "_" + version + extension);
                        }
                        if (string.Equals(file, Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase)) throw new IOException("Origem e destino são o mesmo arquivo");
                        Directory.CreateDirectory(Path.GetDirectoryName(target));
                        File.Copy(file, target, choice == DialogResult.Yes);
                        successes.Add("✓ " + Path.GetFileName(target));
                    }
                    catch (Exception ex) { failures.Add("✗ " + Path.GetFileName(file) + ": " + ex.Message); }
                }
                CloverDialogs.Report("Relatório de Backup", "=== BACKUPS REALIZADOS (" + successes.Count + ") ===\r\n" + string.Join("\r\n", successes) +
                    "\r\n\r\n=== ARQUIVOS NÃO COPIADOS (" + failures.Count + ") ===\r\n" + string.Join("\r\n", failures));
                return Result.Succeeded;
            }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Erro Fatal"); return Result.Failed; }
        }
    }
}
