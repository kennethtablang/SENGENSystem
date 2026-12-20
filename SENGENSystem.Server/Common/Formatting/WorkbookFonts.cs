using ClosedXML.Excel;
using ClosedXML.Graphics;

namespace SENGENSystem.Server.Common.Formatting
{
    /// <summary>Keeps ClosedXML from reading every installed font the first time a workbook is made.</summary>
    internal static class WorkbookFonts
    {
        /// <returns>False when the bundled fonts were not found, so the installed ones are still used.</returns>
        public static bool UseBundledOnly()
        {
            var library = typeof(XLWorkbook).Assembly;
            Stream? Font(string style) => library.GetManifestResourceStream($"ClosedXML.Graphics.Fonts.CarlitoBare-{style}.ttf");

            // A later ClosedXML may name these differently. Workbooks still work then, only slower to start.
            if (Font("Regular") is not { } regular || Font("Bold") is not { } bold) return false;
            LoadOptions.DefaultGraphicEngine = DefaultGraphicEngine.CreateOnlyWithFonts(regular, bold);
            return true;
        }
    }
}
