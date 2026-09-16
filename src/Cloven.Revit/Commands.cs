using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace Cloven.Revit
{
    [Transaction(TransactionMode.Manual)]
    public class SaveDetachedCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            return ExportBatch.Run(data.Application.Application, ExportKind.Rvt, ViewMode.SingleNavisworks);
        }
    }

    [Transaction(TransactionMode.Manual)]
    public class NwcSingleCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            return ExportBatch.Run(data.Application.Application, ExportKind.Nwc, ViewMode.SingleNavisworks);
        }
    }

    [Transaction(TransactionMode.Manual)]
    public class NwcMultiCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            return ExportBatch.Run(data.Application.Application, ExportKind.Nwc, ViewMode.AllNavis);
        }
    }

    [Transaction(TransactionMode.Manual)]
    public class DwgSingleCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            return ExportBatch.Run(data.Application.Application, ExportKind.Dwg, ViewMode.SingleNavisworks);
        }
    }

    [Transaction(TransactionMode.Manual)]
    public class DwgMultiCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            return ExportBatch.Run(data.Application.Application, ExportKind.Dwg, ViewMode.AllNavis);
        }
    }

    [Transaction(TransactionMode.Manual)]
    public class Ifc2x3Command : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            return ExportBatch.Run(data.Application.Application, ExportKind.Ifc2x3, ViewMode.SingleNavisworks);
        }
    }

    [Transaction(TransactionMode.Manual)]
    public class Ifc4Command : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            return ExportBatch.Run(data.Application.Application, ExportKind.Ifc4, ViewMode.SingleNavisworks);
        }
    }
}
