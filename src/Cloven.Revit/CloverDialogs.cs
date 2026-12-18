using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace Cloven.Revit
{
    internal static class CloverDialogs
    {
        internal const string RevitFilter = "Revit Files (*.rvt;*.rfa)|*.rvt;*.rfa|Text Files (*.txt)|*.txt|All files (*.*)|*.*";
        internal const string SetFilter = "Arquivo de texto (*.txt)|*.txt";
        internal static readonly Encoding Utf8 = new UTF8Encoding(false, true);

        internal static List<string> SelectFiles(string title, string filter, Func<string[], IEnumerable<string>> expand = null)
        {
            var files = new List<string>();
            using (var dialog = new OpenFileDialog { Title = title, Filter = filter, Multiselect = true })
            {
                while (dialog.ShowDialog() == DialogResult.OK)
                {
                    try { files.AddRange(expand == null ? dialog.FileNames : expand(dialog.FileNames)); }
                    catch (Exception ex) { MessageBox.Show(ex.Message, "Erro de Leitura"); }
                    dialog.FileName = "";
                }
            }
            return files.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        internal static List<string> SelectModels()
        {
            return SelectFiles("Selecione arquivos revit ou txt (Cancele para terminar a seleção em loop)", RevitFilter,
                paths => paths.SelectMany(p => Path.GetExtension(p).Equals(".txt", StringComparison.OrdinalIgnoreCase)
                    ? ReadSet(p).OrderBy(x => x, StringComparer.Ordinal).ToArray() : new[] { p }));
        }

        internal static string[] ReadSet(string path, bool legacyEncoding = false)
        {
            string[] lines;
            try { lines = File.ReadAllLines(path, Utf8); }
            catch (DecoderFallbackException) when (legacyEncoding)
            {
                try { lines = File.ReadAllLines(path, Encoding.GetEncoding(1252, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback)); }
                catch (DecoderFallbackException) { lines = File.ReadAllLines(path, Encoding.GetEncoding(28591)); }
            }
            return lines.Select(line => line.TrimStart('\uFEFF').Trim()).Where(line => line.Length > 0).ToArray();
        }

        internal static string SelectSet(string title)
        {
            using (var dialog = new OpenFileDialog { Title = title, Filter = SetFilter })
                return dialog.ShowDialog() == DialogResult.OK ? dialog.FileName : null;
        }

        internal static string SelectFolder(string description)
        {
            using (var dialog = new FolderBrowserDialog { Description = description })
                return dialog.ShowDialog() == DialogResult.OK ? dialog.SelectedPath : null;
        }

        internal static Form Window(string title, int width, int height)
        {
            return new Form { Text = title, Width = width, Height = height, StartPosition = FormStartPosition.CenterScreen,
                FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, BackColor = Color.White };
        }

        internal static Button AddButton(Form form, string text, int x, int y, int width, int height, EventHandler action)
        {
            var button = new Button { Text = text, Location = new Point(x, y), Size = new Size(width, height),
                Font = new Font("Segoe UI", 10), BackColor = Color.White, FlatStyle = FlatStyle.Flat };
            button.Click += action;
            form.Controls.Add(button);
            return button;
        }

        internal static void Report(string title, string text)
        {
            using (var form = new Form { Text = title, Width = 800, Height = 520, StartPosition = FormStartPosition.CenterScreen })
            {
                var report = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, Dock = DockStyle.Fill,
                    WordWrap = false, Text = text, Font = new Font("Consolas", 10) };
                var close = new Button { Text = "Fechar", Dock = DockStyle.Bottom, Height = 34, DialogResult = DialogResult.OK };
                form.Controls.Add(report);
                form.Controls.Add(close);
                form.AcceptButton = close;
                form.ShowDialog();
            }
        }
    }

    internal sealed class BatchProgress : IDisposable
    {
        private readonly Form form;
        private readonly TextBox text;

        internal BatchProgress(string title)
        {
            form = CloverDialogs.Window(title, 800, 420);
            form.ControlBox = false;
            form.ShowInTaskbar = false;
            text = new TextBox { Multiline = true, ReadOnly = true, Dock = DockStyle.Fill,
                ScrollBars = ScrollBars.Both, WordWrap = false, Font = new Font("Consolas", 10) };
            form.Controls.Add(text);
            form.Show();
            form.Refresh();
        }

        internal void Write(string line)
        {
            text.AppendText(line + Environment.NewLine);
            text.Refresh();
        }

        public void Dispose() { form.Dispose(); }
    }
}
