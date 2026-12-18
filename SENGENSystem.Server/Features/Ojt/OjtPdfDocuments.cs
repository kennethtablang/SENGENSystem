using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using SENGENSystem.Server.Common;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Features.Ojt
{
    /// <summary>Shared look for the OJT documents: the institution letterhead and a footer.</summary>
    internal static class OjtPdfStyle
    {
        public static readonly Color Ink = Color.FromHex("#111111");
        public static readonly Color Muted = Color.FromHex("#5b6c99");
        public static readonly Color Brand = Color.FromHex("#003399");
        public static readonly Color Line = Color.FromHex("#8fa3cf");

        public static void Page(PageDescriptor page, string institution, string subtitle, Action<IContainer> body)
        {
            page.Size(PageSizes.A4);
            page.Margin(40);
            page.DefaultTextStyle(t => t.FontSize(10).FontColor(Ink).FontFamily(Fonts.Calibri));
            page.Header().Column(c =>
            {
                c.Item().AlignCenter().Text(institution.ToUpperInvariant()).FontSize(13).Bold().FontColor(Brand);
                c.Item().AlignCenter().Text(subtitle).FontSize(10).FontColor(Muted);
                c.Item().PaddingTop(6).LineHorizontal(1).LineColor(Line);
            });
            page.Content().PaddingTop(10).Element(body);
            page.Footer().Row(row =>
            {
                row.RelativeItem().Text($"Generated {InstitutionClock.Now:dd MMM yyyy HH:mm} · SEN-GEN").FontSize(7).FontColor(Muted);
                row.ConstantItem(80).AlignRight().Text(t =>
                {
                    t.CurrentPageNumber().FontSize(7).FontColor(Muted);
                    t.Span(" / ").FontSize(7).FontColor(Muted);
                    t.TotalPages().FontSize(7).FontColor(Muted);
                });
            });
        }

        public static string FullName(StudentRegistration r) =>
            $"{r.FirstName} {(string.IsNullOrWhiteSpace(r.MiddleName) ? string.Empty : r.MiddleName + " ")}{r.LastName}";
    }

    /// <summary>
    /// The memorandum of agreement (OJT-11), filled from the student's record and the MOA's own copy
    /// of the confirmed establishment details. Generated only by the Academic Head (BR-O4). This is the
    /// plain layout, for wording without STI's signature blocks; OjtPapers.Moa prints the paper's own.
    /// </summary>
    internal sealed class MoaPdfDocument(
        string moaNo, string headName, string headTitle, string traineeName, IReadOnlyList<MoaLine> lines, string institution) : IDocument
    {
        public DocumentMetadata GetMetadata() => new() { Title = $"{moaNo} — {traineeName}", Author = "SEN-GEN" };

        public void Compose(IDocumentContainer container) => container.Page(page =>
            OjtPdfStyle.Page(page, institution, "Memorandum of Agreement — On-the-Job Training", body => body.Column(col =>
            {
                col.Spacing(8);
                col.Item().AlignRight().Text($"MOA No. {moaNo}").Bold();
                // The wording is the school's template (OJT-11); see MoaTemplate.
                foreach (var line in lines)
                {
                    var item = line.Kind switch
                    {
                        MoaLineKind.Heading => col.Item().PaddingTop(4),
                        MoaLineKind.Item => col.Item().PaddingLeft(12),
                        _ => col.Item()
                    };
                    item.Text(t =>
                    {
                        foreach (var span in line.Spans)
                        {
                            var text = t.Span(span.Text);
                            if (span.Bold || line.Kind == MoaLineKind.Heading) text.Bold();
                        }
                    });
                }

                col.Item().PaddingTop(20).Row(row =>
                {
                    Signature(row.RelativeItem(), "For the SCHOOL", "Academic Head / OJT Coordinator");
                    row.ConstantItem(30);
                    Signature(row.RelativeItem(), "For the HTE", $"{headName}\n{headTitle}");
                });
                col.Item().PaddingTop(20).Row(row =>
                {
                    Signature(row.RelativeItem(), "Trainee", traineeName);
                    row.ConstantItem(30);
                    Signature(row.RelativeItem(), "Signed on", "Date");
                });
            })));

        private static void Signature(IContainer c, string label, string name) => c.Column(s =>
        {
            s.Item().Text(label).FontSize(9).FontColor(OjtPdfStyle.Muted);
            s.Item().PaddingTop(28).LineHorizontal(0.75f).LineColor(OjtPdfStyle.Ink);
            s.Item().Text(name).FontSize(9);
        });
    }

    /// <summary>The printable monthly DTR for the HTE coordinator to sign (OJT-21).</summary>
    internal static class OjtDtrPdf
    {
        public static byte[] Generate(StudentRegistration r, StudentOjt ojt, DateOnly month, int cap, string institution)
        {
            var last = month.AddMonths(1).AddDays(-1);
            var days = ojt.Placements.SelectMany(p => p.DutyDays.Select(d => (p, d)))
                .Where(x => x.d.WorkDate >= month && x.d.WorkDate <= last)
                .OrderBy(x => x.d.WorkDate)
                .ToList();
            var agency = days.Select(x => x.p.HostEstablishment?.Name).FirstOrDefault(n => n is not null)
                ?? OjtCommon.Live(ojt)?.HostEstablishment?.Name ?? string.Empty;
            var coordinator = days.Select(x => x.p.SupervisorName).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n))
                ?? OjtCommon.Live(ojt)?.SupervisorName ?? string.Empty;

            return Document.Create(container => container.Page(page =>
                OjtPdfStyle.Page(page, institution, $"Daily Time Record — {month:MMMM yyyy}", body => body.Column(col =>
                {
                    col.Spacing(4);
                    col.Item().Text(t => { t.Span("Trainee: ").FontColor(OjtPdfStyle.Muted); t.Span(OjtPdfStyle.FullName(r)).Bold(); });
                    col.Item().Text(t => { t.Span("Program: ").FontColor(OjtPdfStyle.Muted); t.Span(OjtCommon.ProgramLabel(r.Program)); });
                    col.Item().Text(t => { t.Span("Agency: ").FontColor(OjtPdfStyle.Muted); t.Span(agency); });
                    col.Item().PaddingTop(6).Table(table =>
                    {
                        table.ColumnsDefinition(c =>
                        {
                            c.ConstantColumn(70);
                            c.RelativeColumn(3);
                            c.ConstantColumn(50);
                            c.ConstantColumn(70);
                        });
                        table.Header(h =>
                        {
                            foreach (var label in new[] { "Date", "Time in – time out", "Hours", "Status" })
                            {
                                h.Cell().BorderBottom(1).BorderColor(OjtPdfStyle.Line).Padding(3).Text(label).Bold().FontSize(9);
                            }
                        });
                        var total = 0;
                        foreach (var (_, d) in days)
                        {
                            var minutes = d.Status == DutyDayStatus.Approved ? d.ApprovedMinutes : OjtCommon.WorkedMinutes(d, cap);
                            total += minutes;
                            var times = string.Join(", ", d.Punches.OrderBy(p => p.TimeInUtc).Select(p =>
                                $"{InstitutionClock.ToLocal(p.TimeInUtc):h:mm tt} – {(p.TimeOutUtc is { } o ? OjtTimeLog.OutLabel(p.TimeInUtc, o) : "…")}{(p.IsManual ? " (manual)" : string.Empty)}"));
                            table.Cell().BorderBottom(0.5f).BorderColor(OjtPdfStyle.Line).Padding(3).Text(d.WorkDate.ToString("ddd MMM d")).FontSize(9);
                            table.Cell().BorderBottom(0.5f).BorderColor(OjtPdfStyle.Line).Padding(3).Text(times).FontSize(9);
                            table.Cell().BorderBottom(0.5f).BorderColor(OjtPdfStyle.Line).Padding(3).AlignRight().Text($"{minutes / 60.0:0.##}").FontSize(9);
                            table.Cell().BorderBottom(0.5f).BorderColor(OjtPdfStyle.Line).Padding(3).Text(d.Status.ToString()).FontSize(9);
                        }
                        table.Cell().ColumnSpan(2).Padding(3).AlignRight().Text("Total").Bold();
                        table.Cell().Padding(3).AlignRight().Text($"{total / 60.0:0.##}").Bold();
                        table.Cell();
                    });
                    col.Item().PaddingTop(30).Row(row =>
                    {
                        row.RelativeItem().Column(s =>
                        {
                            s.Item().LineHorizontal(0.75f);
                            s.Item().Text(OjtPdfStyle.FullName(r)).FontSize(9);
                            s.Item().Text("Trainee").FontSize(8).FontColor(OjtPdfStyle.Muted);
                        });
                        row.ConstantItem(40);
                        row.RelativeItem().Column(s =>
                        {
                            s.Item().LineHorizontal(0.75f);
                            s.Item().Text(string.IsNullOrWhiteSpace(coordinator) ? "HTE coordinator" : coordinator).FontSize(9);
                            s.Item().Text("HTE coordinator — certified correct").FontSize(8).FontColor(OjtPdfStyle.Muted);
                        });
                    });
                })))).GeneratePdf();
        }
    }

    /// <summary>The student's full journal with images, one entry per duty day (OJT-34).</summary>
    internal sealed class JournalPdfDocument(StudentOjt ojt, Dictionary<Guid, byte[]> images, string institution) : IDocument
    {
        public DocumentMetadata GetMetadata() => new() { Title = $"OJT journal — {ojt.StudentRegistration?.FullName}", Author = "SEN-GEN" };

        public void Compose(IDocumentContainer container) => container.Page(page =>
            OjtPdfStyle.Page(page, institution, "OJT Daily Journal", body => body.Column(col =>
            {
                var r = ojt.StudentRegistration!;
                col.Spacing(6);
                col.Item().Text(OjtPdfStyle.FullName(r)).FontSize(14).Bold().FontColor(OjtPdfStyle.Brand);
                col.Item().Text(OjtCommon.ProgramLabel(r.Program)).FontColor(OjtPdfStyle.Muted);
                foreach (var (p, d) in ojt.Placements.OrderBy(p => p.PlacementNo)
                             .SelectMany(p => p.DutyDays.Select(d => (p, d))).OrderBy(x => x.d.WorkDate))
                {
                    col.Item().PaddingTop(8).Text($"{d.WorkDate:dddd, MMMM d, yyyy} — {p.HostEstablishment?.Name} ({d.Status})")
                        .Bold().FontColor(OjtPdfStyle.Brand);
                    col.Item().LineHorizontal(0.5f).LineColor(OjtPdfStyle.Line);
                    col.Item().Text(t => { t.Span("Activities: ").Bold(); t.Span(d.Activities ?? "—"); });
                    if (!string.IsNullOrWhiteSpace(d.Reflection))
                    {
                        col.Item().Text(t => { t.Span("Reflection: ").Bold(); t.Span(d.Reflection); });
                    }
                    foreach (var img in d.Images.OrderBy(i => i.SortOrder))
                    {
                        if (!images.TryGetValue(img.FileId, out var bytes))
                        {
                            col.Item().Text($"Photo {img.SortOrder}{(string.IsNullOrWhiteSpace(img.Caption) ? string.Empty : $", {img.Caption}")}: kept in the school's backup.")
                                .FontSize(8).Italic().FontColor(OjtPdfStyle.Muted);
                            continue;
                        }
                        col.Item().MaxHeight(220).AlignLeft().Image(bytes).FitArea();
                        if (!string.IsNullOrWhiteSpace(img.Caption)) col.Item().Text(img.Caption).FontSize(8).Italic().FontColor(OjtPdfStyle.Muted);
                    }
                }
            })));
    }
}
