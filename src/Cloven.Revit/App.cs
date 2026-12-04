using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using System;
using System.IO;
using System.Reflection;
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
                RibbonPanel panel = CreatePanel(app);
                string dll = Assembly.GetExecutingAssembly().Location;

                PulldownButton nwc = AddPulldown(panel, "NWC", "RVT para NWC", "nwc.png");
                nwc.AddPushButton(ButtonData("NwcSingle", "NWC\nVista unica", typeof(NwcSingleCommand), dll, "nwc.png"));
                nwc.AddPushButton(ButtonData("NwcMulti", "NWC\nMultiplas", typeof(NwcMultiCommand), dll, "nwc.png"));

                PulldownButton dwg = AddPulldown(panel, "DWG", "RVT para DWG", "dwg.png");
                dwg.AddPushButton(ButtonData("DwgSingle", "DWG\nVista unica", typeof(DwgSingleCommand), dll, "dwg.png"));
                dwg.AddPushButton(ButtonData("DwgMulti", "DWG\nMultiplas", typeof(DwgMultiCommand), dll, "dwg.png"));

                PulldownButton ifc = AddPulldown(panel, "IFC", "RVT para IFC", "ifc.png");
                ifc.AddPushButton(ButtonData("Ifc2x3", "IFC\n2x3", typeof(Ifc2x3Command), dll, "ifc.png"));
                ifc.AddPushButton(ButtonData("Ifc4", "IFC\n4", typeof(Ifc4Command), dll, "ifc.png"));

                panel.AddItem(new PushButtonData("SaveDetached", "Salvar RVT\nDesanexado", dll, typeof(SaveDetachedCommand).FullName)
                {
                    AvailabilityClassName = typeof(AlwaysAvailable).FullName,
                    ToolTip = "Abre varios arquivos desanexados, descarta os worksets e salva copias na pasta escolhida."
                });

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

        private static RibbonPanel CreatePanel(UIControlledApplication app)
        {
            const string tab = "Cloven";
            try
            {
                app.CreateRibbonTab(tab);
            }
            catch { }

            try
            {
                return app.CreateRibbonPanel(tab, "Conversor");
            }
            catch { return app.CreateRibbonPanel("Cloven"); }
        }

        private static PulldownButton AddPulldown(RibbonPanel panel, string name, string text, string icon)
        {
            var data = new PulldownButtonData(name, text);
            var button = (PulldownButton)panel.AddItem(data);
            button.Image = LoadIcon(icon);
            button.LargeImage = LoadIcon(icon);
            return button;
        }

        private static PushButtonData ButtonData(string name, string text, Type command, string dll, string icon)
        {
            var data = new PushButtonData(name, text, dll, command.FullName);
            data.AvailabilityClassName = typeof(AlwaysAvailable).FullName;
            data.Image = LoadIcon(icon);
            data.LargeImage = LoadIcon(icon);
            data.ToolTip = text.Replace("\n", " ") + " usando a vista 3D Navisworks.";
            return data;
        }

        private static BitmapImage LoadIcon(string icon)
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
                return image;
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
