using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Cloven.Revit
{
    public class App : IExternalApplication
    {
        private AtlasBridge atlas;

        public Result OnStartup(UIControlledApplication app)
        {
            try
            {
                const string tab = "Cloven";
                try { app.CreateRibbonTab(tab); } catch (Autodesk.Revit.Exceptions.ArgumentException) { }
                string dll = Assembly.GetExecutingAssembly().Location;

                var resources = app.CreateRibbonPanel(tab, "Resources");
                resources.AddItem(ButtonData("Tutorial", "Tutorial", typeof(TutorialCommand), dll, "tutorial.png", "Abrir tutorial do plugin em PowerPoint"));

                var panel = app.CreateRibbonPanel(tab, "Conversor");
                PulldownButton dwg = AddPulldown(panel, "DWG", "RVT para DWG", "dwg.png");
                dwg.AddPushButton(ButtonData("DwgSingle", "DWG - Vista unica", typeof(DwgSingleCommand), dll, "dwg-single.png", ExportTip("DWG")));
                dwg.AddPushButton(ButtonData("DwgMulti", "DWG - Multiplas vistas", typeof(DwgMultiCommand), dll, "dwg-multi.png", ExportTip("DWG apropriando de multiplas vistas")));

                PulldownButton nwc = AddPulldown(panel, "NWC", "RVT para NWC", "nwc.png");
                nwc.AddPushButton(ButtonData("NwcSingle", "NWC - Vista única", typeof(NwcSingleCommand), dll, "nwc.png", ExportTip("NWC")));
                nwc.AddPushButton(ButtonData("NwcMulti", "NWC - Vista múltipla", typeof(NwcMultiCommand), dll, "nwc.png", ExportTip("NWC")));

                PulldownButton ifc = AddPulldown(panel, "IFC", "RVT para IFC", "ifc.png");
                ifc.AddPushButton(ButtonData("Ifc4", "IFC 4", typeof(Ifc4Command), dll, "ifc4.png", ExportTip("IFC versão 4")));
                ifc.AddPushButton(ButtonData("Ifc2x3", "IFC 2X3", typeof(Ifc2x3Command), dll, "ifc2x3.png", ExportTip("IFC versão 2X3")));
                panel.AddItem(ButtonData("PurgeUnused", "PurgeUnused", typeof(PurgeUnusedCommand), dll, "purge.png", "Remove famílias e tipos não utilizados em múltiplos arquivos Revit, aumentando o desempenho do projeto."));

                panel.AddItem(ButtonData("SaveDetached", "Salvar RVT\nDesanexado", typeof(SaveDetachedCommand), dll, "backup.png",
                    "Abre varios arquivos desanexados, descarta os worksets e salva copias na pasta escolhida."));

                var sets = app.CreateRibbonPanel(tab, "Sets Manager");
                sets.AddItem(ButtonData("Sets", "Sets", typeof(SetsCommand), dll, "sets.png", "Um Set é um grupo de arquivos pré-definidos para exportação. Crie ou edite seus Sets neste botão agilizando o processo de exportação."));
                sets.AddItem(ButtonData("AnalyzeSet", "Analisar set", typeof(AnalyzeSetCommand), dll, "analyze-set.png", "A analise serve para a realização de leitura de um set, informando os caminhos listados dentro do set desejado."));

                var archives = app.CreateRibbonPanel(tab, "Arquivaria");
                archives.AddItem(ButtonData("CleanName", "Limpa \"_desanexado\"", typeof(CleanNameCommand), dll, "clean-name.png", "Remove todos os\"_desanexado\" dos projetos após o processamento dos arquivos."));
                archives.AddItem(ButtonData("Backups", "Backups", typeof(BackupCommand), dll, "backup.png", "Copia os arquivos selecionados e salva em um local seguro."));

                atlas = new AtlasBridge(app.ControlledApplication.VersionNumber);
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                TaskDialog.Show("Cloven Exporters", "Falha ao criar ribbon: " + ex.Message);
                return Result.Failed;
            }
        }

        public Result OnShutdown(UIControlledApplication app)
        {
            if (atlas != null) atlas.Dispose();
            return Result.Succeeded;
        }

        private static string ExportTip(string format)
        {
            return "Essa função serve para converter arquivos " + (format.StartsWith("DWG") ? "Revit" : "RVT") + " em " + format +
                ", integrando com os Sets para uma exportação mais rápida.\nPara utilizar um Set, mude o tipo de arquivo dentro do explorador.";
        }

        private static PulldownButton AddPulldown(RibbonPanel panel, string name, string text, string icon)
        {
            var data = new PulldownButtonData(name, text);
            var button = (PulldownButton)panel.AddItem(data);
            button.Image = LoadIcon(icon, 16);
            button.LargeImage = LoadIcon(icon, 32);
            return button;
        }

        private static PushButtonData ButtonData(string name, string text, Type command, string dll, string icon, string tooltip)
        {
            var data = new PushButtonData(name, text, dll, command.FullName);
            data.AvailabilityClassName = typeof(AlwaysAvailable).FullName;
            if (icon != null)
            {
                data.Image = LoadIcon(icon, 16);
                data.LargeImage = LoadIcon(icon, 32);
            }
            data.ToolTip = tooltip;
            return data;
        }

        private static BitmapSource LoadIcon(string icon, int size)
        {
            try
            {
                string path = Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), "Resources", icon);
                if (!File.Exists(path)) return null;
                var image = new BitmapImage();
                image.BeginInit();
                image.UriSource = new Uri(path);
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.EndInit();

                var source = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
                int width = source.PixelWidth, height = source.PixelHeight, stride = width * 4;
                var pixels = new byte[stride * height];
                source.CopyPixels(pixels, stride, 0);
                var columns = new long[width];
                var rows = new long[height];
                long totalAlpha = 0;
                for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    int alpha = pixels[y * stride + x * 4 + 3];
                    if (alpha <= 8) continue;
                    columns[x] += alpha;
                    rows[y] += alpha;
                    totalAlpha += alpha;
                }
                if (totalAlpha == 0) return null;

                // Pequenos resíduos nas bordas das imagens originais não devem deslocar o ícone.
                long maxTrim = totalAlpha / 400;
                int left = 0, top = 0, right = width - 1, bottom = height - 1;
                for (long removed = 0; left < right && removed + columns[left] <= maxTrim; left++) removed += columns[left];
                for (long removed = 0; right > left && removed + columns[right] <= maxTrim; right--) removed += columns[right];
                for (long removed = 0; top < bottom && removed + rows[top] <= maxTrim; top++) removed += rows[top];
                for (long removed = 0; bottom > top && removed + rows[bottom] <= maxTrim; bottom--) removed += rows[bottom];

                var cropped = new CroppedBitmap(source, new Int32Rect(left, top, right - left + 1, bottom - top + 1));
                double scale = (size * 0.875) / Math.Max(cropped.PixelWidth, cropped.PixelHeight);
                double drawWidth = cropped.PixelWidth * scale, drawHeight = cropped.PixelHeight * scale;
                var visual = new DrawingVisual();
                RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
                using (DrawingContext context = visual.RenderOpen())
                    context.DrawImage(cropped, new Rect((size - drawWidth) / 2, (size - drawHeight) / 2, drawWidth, drawHeight));

                var result = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
                result.Render(visual);
                result.Freeze();
                return result;
            }
            catch
            {
                return null;
            }
        }
    }

    public class AlwaysAvailable : IExternalCommandAvailability
    {
        public bool IsCommandAvailable(UIApplication applicationData, CategorySet selectedCategories)
        {
            return true;
        }
    }
}
