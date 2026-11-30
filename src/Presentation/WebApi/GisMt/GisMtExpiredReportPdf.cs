using System.Reflection;
using System.Text;
using CSharpFunctionalExtensions;
using Domain.GisMt;
using PdfSharp;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;

namespace WebApi.GisMt;

/// <summary>
/// PDF одной группы. Кириллица берётся из Arial: стандартный шрифт PDF её не содержит.
/// </summary>
public static class GisMtExpiredReportPdf
{
    public static Result<byte[]> Build(
        string title,
        string formedAt,
        string organization,
        string group,
        IReadOnlyList<GisMtExpiredMarkRow> rows,
        CancellationToken cancellationToken)
    {
        try
        {
            EnsureFont();
            using var document = new PdfDocument();
            document.Info.Title = title;
            var titleFont = new XFont("Arial", 14, XFontStyleEx.Bold);
            var font = new XFont("Arial", 8, XFontStyleEx.Regular);
            var headerFont = new XFont("Arial", 8, XFontStyleEx.Bold);
            XGraphics? gfx = null;
            PdfPage? page = null;
            var y = 0d;
            const double margin = 28;
            const double rowHeight = 14;
            var widths = new[] { 150d, 120d, 260d, 200d, 80d };

            void NewPage()
            {
                gfx?.Dispose();
                page = document.AddPage();
                page.Size = PageSize.A4;
                page.Orientation = PageOrientation.Landscape;
                gfx = XGraphics.FromPdfPage(page);
                y = margin;
            }

            void Line(string text, XFont used)
            {
                if (page is null || gfx is null || y + rowHeight > page.Height.Point - margin)
                    NewPage();

                gfx!.DrawString(
                    text ?? string.Empty,
                    used,
                    XBrushes.Black,
                    new XRect(margin, y, page!.Width.Point - margin * 2, rowHeight),
                    XStringFormats.TopLeft);
                y += rowHeight;
            }

            void Cells(IReadOnlyList<string> cells, XFont used)
            {
                if (page is null || gfx is null || y + rowHeight > page.Height.Point - margin)
                    NewPage();

                var x = margin;
                for (var i = 0; i < cells.Count && i < widths.Length; i++)
                {
                    gfx!.DrawString(
                        Fit(gfx, used, cells[i], widths[i] - 4),
                        used,
                        XBrushes.Black,
                        new XRect(x, y, widths[i], rowHeight),
                        XStringFormats.TopLeft);
                    x += widths[i];
                }

                y += rowHeight;
            }

            Line(title, titleFont);
            Line($"Дата формирования: {formedAt}", font);
            Line($"Организация: {organization}", font);
            Line($"Товарная группа: {group}", font);
            y += 6;
            Cells(GisMtExpiredReportFile.Headers, headerFont);

            foreach (var row in rows)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Cells(GisMtExpiredReportFile.Row(organization, group, row), font);
            }

            gfx?.Dispose();
            using var stream = new MemoryStream();
            document.Save(stream, false);
            return Result.Success(stream.ToArray());
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Result.Failure<byte[]>("Не удалось собрать PDF отчёта");
        }
    }

    private static string Fit(XGraphics gfx, XFont font, string text, double width)
    {
        var value = text ?? string.Empty;
        if (gfx.MeasureString(value, font).Width <= width)
            return value;

        var builder = new StringBuilder(value);
        while (builder.Length > 1 && gfx.MeasureString(builder + "…", font).Width > width)
            builder.Length--;

        return builder + "…";
    }

    private static bool _fontReady;

    private static void EnsureFont()
    {
        if (_fontReady)
            return;

        // PDFsharp 6 просит Microsoft.Extensions.Logging.Abstractions 8, в приложении уже 10.
        // Без подмены сборки блокировка шрифтов падает и прячет эту ошибку.
        AppDomain.CurrentDomain.AssemblyResolve += ResolveLogging;
        GlobalFontSettings.UseWindowsFontsUnderWindows = true;
        _fontReady = true;
    }

    private static Assembly? ResolveLogging(object? sender, ResolveEventArgs args)
    {
        if (new AssemblyName(args.Name).Name != "Microsoft.Extensions.Logging.Abstractions")
            return null;

        var loaded = AppDomain.CurrentDomain.GetAssemblies()
            .FirstOrDefault(assembly => assembly.GetName().Name == "Microsoft.Extensions.Logging.Abstractions");
        if (loaded is not null)
            return loaded;

        var core = Path.GetDirectoryName(typeof(object).Assembly.Location);
        var shared = core is null ? null : Path.GetDirectoryName(Path.GetDirectoryName(core));
        if (shared is null || core is null)
            return null;

        var path = Path.Combine(
            shared,
            "Microsoft.AspNetCore.App",
            Path.GetFileName(core),
            "Microsoft.Extensions.Logging.Abstractions.dll");
        return File.Exists(path) ? Assembly.LoadFrom(path) : null;
    }
}
