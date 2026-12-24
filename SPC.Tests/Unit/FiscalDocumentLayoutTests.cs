using System.Text.Json;
using FluentAssertions;
using SPC.API.Services;
using SPC.API.Services.FiscalDocumentPdf;

namespace SPC.Tests.Unit;

public sealed class FiscalDocumentLayoutTests
{
    internal static FiscalDocumentData SampleInvoice(
        string letter = "A", int afipCode = 1, int lineCount = 2, string? cae = "71234567890123", bool consumerFinal = false,
        decimal iibb = 0m, string title = "FACTURA") => new()
    {
        Title = title,
        Letter = letter,
        AfipCode = afipCode,
        PointOfSale = 4,
        Number = 1234,
        Date = new DateTime(2026, 3, 5),
        Customer = FiscalDocumentCustomer.FromStored(
            consumerFinal ? "CONSUMIDOR FINAL" : "Baterías Sur SRL", consumerFinal ? null : "30712345678", "Mitre 100", "Quilmes",
            "4200-0000", consumerFinal ? "Consumidor Final" : "Responsable Inscripto", consumerFinal ? "CF" : "RI"),
        SaleCondition = "Cuenta Corriente",
        DeliveryNoteReference = "0002-00000077",
        Clarification = "Entrega en depósito",
        Lines = Enumerable.Range(1, lineCount)
            .Select(index => new FiscalDocumentLine(2m, $"Producto {index}", 1000m, 2000m)).ToList(),
        Totals = new FiscalDocumentTotals(
            Subtotal: 1020.00m, VatPercent: 21m, VatAmount: 214.20m, IncludedVat: letter == "B" ? 214.26m : 0m,
            IibbPercent: 3m, IibbAmount: iibb, Total: 1234.56m),
        Cae = cae,
        CaeExpirationDate = new DateTime(2027, 1, 3)
    };

    private static IReadOnlyList<FiscalDocumentPage> Build(FiscalDocumentData data, CompanyPrintOptions? company = null) =>
        FiscalDocumentLayout.Build(data, company ?? new CompanyPrintOptions());

    private static List<string> Texts(FiscalDocumentPage page) => page.Elements.OfType<TextElement>().Select(text => text.Text).ToList();

    [Theory]
    [InlineData("A", 1, "Código 01")]
    [InlineData("B", 6, "Código 06")]
    [InlineData("A", 3, "Código 03")]
    [InlineData("B", 8, "Código 08")]
    [InlineData("A", 2, "Código 02")]
    [InlineData("B", 7, "Código 07")]
    public void LetterBoxShowsTheLetterAndTheParameterizedAfipCode(string letter, int code, string expectedCode)
    {
        var page = Build(SampleInvoice(letter, code)).First();

        var texts = Texts(page);
        texts.Should().Contain(letter).And.Contain(expectedCode).And.Contain("FACTURA");
        var letterText = page.Elements.OfType<TextElement>().Single(text => text.Text == letter);
        (letterText.X, letterText.Y, letterText.FontSize).Should().Be((95d, 16d, 20d));
        page.Elements.OfType<RectangleElement>().Should().Contain(new RectangleElement(93, 17, 9, 8));
    }

    [Fact]
    public void HeaderHasNumberDateTitleAndCompanyBlock()
    {
        var texts = Texts(Build(SampleInvoice()).First());

        texts.Should().Contain("N°: 0004-00001234").And.Contain("Fecha: 05/03/2026");
        texts.Should().Contain("QUILPLAC S.A.").And.Contain("Andrés Baranda 520 - CP (1878) - Quilmes").And.Contain("Pcia. Buenos Aires").And.Contain("Tel. 4257-5875");
        texts.Should().Contain("C.U.I.T N° 30-70843254-3").And.Contain("Ing.Brutos N° 30-70843254-3").And.Contain("Inicio de Actividades: 11-06-2003").And.Contain("I.V.A. Responsable Inscripto");
        Build(SampleInvoice()).First().Elements.OfType<LogoElement>().Should().ContainSingle().Which.Should().Be(new LogoElement(10, 9, 40, 10));
    }

    [Fact]
    public void CompanyBlockComesFromTheCompanyOptions()
    {
        var texts = Texts(Build(SampleInvoice(), new CompanyPrintOptions { Name = "OTRA S.A.", Phone = "1111-2222" }).First());

        texts.Should().Contain("OTRA S.A.").And.Contain("Tel. 1111-2222").And.NotContain("QUILPLAC S.A.");
    }

    [Fact]
    public void CustomerBlockPrintsNameCuitAddressCityVatConditionSaleConditionAndDeliveryNote()
    {
        var texts = Texts(Build(SampleInvoice()).First());

        texts.Should().Contain("Señor(es):").And.Contain("Baterías Sur SRL").And.Contain("C.U.I.T N°:").And.Contain("30-71234567-8");
        texts.Should().Contain("Domicilio:").And.Contain("Mitre 100").And.Contain("Localidad:").And.Contain("Quilmes");
        texts.Should().Contain("Teléfono:").And.Contain("4200-0000").And.Contain("I.V.A:").And.Contain("Responsable Inscripto");
        texts.Should().Contain("Condiciones de Venta:").And.Contain("Cuenta Corriente").And.Contain("Remito:").And.Contain("0002-00000077");
    }

    [Fact]
    public void ShortStoredDocumentPrintsAsDniAndConsumerFinalHidesTheAddress()
    {
        var dni = FiscalDocumentCustomer.FromStored("Juan Pérez", "30.123.456", "Calle 1", "Lanús", null, "Consumidor Final", "CF");
        dni.TaxIdLabel.Should().Be("D.N.I N°:");
        dni.TaxId.Should().Be("30123456");

        var data = SampleInvoice("B", 6) with { Customer = dni };
        var texts = Texts(Build(data).First());
        texts.Should().Contain("D.N.I N°:").And.Contain("30123456").And.NotContain("C.U.I.T N°:");
        texts.Should().NotContain("Domicilio:").And.NotContain("Localidad:").And.NotContain("Calle 1");

        var anonymous = SampleInvoice("B", 6, consumerFinal: true);
        Texts(Build(anonymous).First()).Should().NotContain("C.U.I.T N°:").And.NotContain("D.N.I N°:");
    }

    [Fact]
    public void EachCopyStartsOnItsOwnPageOriginalThenDuplicate()
    {
        var pages = Build(SampleInvoice());

        pages.Select(page => page.CopyLabel).Should().Equal("ORIGINAL", "DUPLICADO");
        foreach (var page in pages)
        {
            var label = page.Elements.OfType<TextElement>().Single(text => text.Text == page.CopyLabel);
            (label.X, label.Y).Should().Be((15d, 2d));
            Texts(page).Should().Contain("FACTURA").And.Contain("N°: 0004-00001234");
        }
    }

    [Fact]
    public void InvoiceATotalsShowSubtotalVatBreakdownIibbAndTotal()
    {
        var texts = Texts(Build(SampleInvoice("A", 1, iibb: 30.60m)).First());

        texts.Should().Contain("Sub Total:").And.Contain("1.020,00");
        texts.Should().Contain("I.V.A. 21%:").And.Contain("214,20");
        texts.Should().Contain("Per.IIBB: 3%:").And.Contain("30,60");
        texts.Should().Contain("TOTAL:").And.Contain("1.234,56");
        texts.Should().NotContain("Régimen de Transparencia Fiscal al Consumidor (Ley 27.743)");
    }

    [Fact]
    public void InvoiceAOmitsTheIibbLineWhenThereIsNoPerception()
    {
        Texts(Build(SampleInvoice("A", 1, iibb: 0m)).First()).Should().NotContain(text => text.StartsWith("Per.IIBB"));
    }

    [Fact]
    public void InvoiceBTotalsShowTotalAndTheTransparencyLegendInsteadOfTheVatBreakdown()
    {
        var texts = Texts(Build(SampleInvoice("B", 6)).First());

        texts.Should().Contain("Régimen de Transparencia Fiscal al Consumidor (Ley 27.743)").And.Contain("IVA Contenido: $ 214,26");
        texts.Should().Contain("TOTAL:").And.Contain("1.234,56");
        texts.Should().NotContain("Sub Total:").And.NotContain("I.V.A. 21%:");
    }

    [Theory]
    [InlineData("B", true, true)]
    [InlineData("B", false, false)]
    [InlineData("A", true, false)]
    public void ConsumerFinalLegendIsOnlyForInvoiceBToAConsumerFinal(string letter, bool consumerFinal, bool expected)
    {
        var data = SampleInvoice(letter, letter == "A" ? 1 : 6, consumerFinal: consumerFinal);

        Texts(Build(data).First()).Contains("«Orientación al Consumidor Provincia de Buenos Aires 148»").Should().Be(expected);
    }

    [Fact]
    public void CaeBlockShowsNumberAndExpirationAtTheLegacyPosition()
    {
        var page = Build(SampleInvoice()).First();

        var cae = page.Elements.OfType<TextElement>().Single(text => text.Text == "C.A.E: 71234567890123");
        (cae.X, cae.Y, cae.Bold).Should().Be((45d, 255d, true));
        var expiration = page.Elements.OfType<TextElement>().Single(text => text.Text == "Fecha Vencimiento C.A.E: 03/01/2027");
        (expiration.X, expiration.Y).Should().Be((45d, 260d));
    }

    [Fact]
    public void QrIsDrawnAtTheLegacyPositionAndSizeWithTheAfipPayload()
    {
        var page = Build(SampleInvoice("B", 6)).First();

        var qr = page.Elements.OfType<QrElement>().Should().ContainSingle().Subject;
        (qr.X, qr.Y, qr.Size).Should().Be((15d, 245d, 23d));
        qr.Url.Should().StartWith("https://www.afip.gob.ar/fe/qr/?p=");
        using var json = JsonDocument.Parse(AfipQrPayload.DecodeJson(qr.Url));
        var root = json.RootElement;
        root.GetProperty("ver").GetInt32().Should().Be(1);
        root.GetProperty("fecha").GetString().Should().Be("2026-03-05");
        root.GetProperty("cuit").GetInt64().Should().Be(30708432543);
        root.GetProperty("ptoVta").GetInt32().Should().Be(4);
        root.GetProperty("tipoCmp").GetInt32().Should().Be(6);
        root.GetProperty("nroCmp").GetInt64().Should().Be(1234);
        root.GetProperty("importe").GetDecimal().Should().Be(1234.56m);
        root.GetProperty("moneda").GetString().Should().Be("PES");
        root.GetProperty("ctz").GetInt32().Should().Be(1);
        root.GetProperty("tipoCodAut").GetString().Should().Be("E");
        root.GetProperty("codAut").GetInt64().Should().Be(71234567890123);
        root.TryGetProperty("tipoDocRec", out _).Should().BeFalse();
        root.TryGetProperty("nroDocRec", out _).Should().BeFalse();
    }

    [Fact]
    public void QrPayloadIsPlainBase64JsonOfTheKnownValues()
    {
        var url = AfipQrPayload.BuildUrl("30-70843254-3", 4, 1, 10488, new DateTime(2026, 12, 24), 100.2m, "70417054367476");

        var base64 = Uri.UnescapeDataString(url["https://www.afip.gob.ar/fe/qr/?p=".Length..]);
        System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(base64)).Should().Be(
            "{\"ver\":1,\"fecha\":\"2026-12-24\",\"cuit\":30708432543,\"ptoVta\":4,\"tipoCmp\":1,\"nroCmp\":10488,\"importe\":100.2,\"moneda\":\"PES\",\"ctz\":1,\"tipoCodAut\":\"E\",\"codAut\":70417054367476}");
    }

    [Fact]
    public void LinesAndTableHeadersAreLaidOutWithEsArFormats()
    {
        var texts = Texts(Build(SampleInvoice(lineCount: 1) with
        {
            Lines = [new FiscalDocumentLine(1234.5m, "Batería 12V", 1234.56m, 1524.2m)]
        }).First());

        texts.Should().Contain("CANTIDAD").And.Contain("DETALLE").And.Contain("UNITARIO").And.Contain("IMPORTE");
        texts.Should().Contain("1.234,50").And.Contain("Batería 12V").And.Contain("1.234,56").And.Contain("1.524,20");
    }

    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    public void PrintsEsArFormatsWhateverTheThreadCulture(string culture)
    {
        var texts = DeliveryNotePdfTests.WithCulture(culture, () =>
            Build(SampleInvoice("A", 1, iibb: 30.60m)).SelectMany(Texts).ToList());

        texts.Should().Contain("Fecha: 05/03/2026").And.Contain("1.234,56").And.Contain("N°: 0004-00001234");
        texts.Should().NotContain("3/5/2026").And.NotContain("1,234.56").And.NotContain("1234,56");
    }

    [Fact]
    public void ManyLinesBreakIntoPagesPerCopyAndKeepTotalsCaeAndQrOnTheLastPage()
    {
        var rows = FiscalDocumentLayout.RowsPerPage;
        var pages = Build(SampleInvoice(lineCount: rows * 2 + 5));

        pages.Select(page => page.CopyLabel).Should().Equal("ORIGINAL", "ORIGINAL", "ORIGINAL", "DUPLICADO", "DUPLICADO", "DUPLICADO");
        pages.Select(page => (page.PageInCopy, page.PagesInCopy)).Should().Equal((1, 3), (2, 3), (3, 3), (1, 3), (2, 3), (3, 3));
        var original = pages.Take(3).ToList();
        original.Select(page => Texts(page).Count(text => text.StartsWith("Producto "))).Should().Equal(rows, rows, 5);
        original.SelectMany(Texts).Where(text => text.StartsWith("Producto ")).Should()
            .Equal(Enumerable.Range(1, rows * 2 + 5).Select(index => $"Producto {index}"));
        foreach (var copy in new[] { pages.Take(3).ToList(), pages.Skip(3).ToList() })
        {
            copy.Select(page => Texts(page).Contains("TOTAL:")).Should().Equal(false, false, true);
            copy.Select(page => page.Elements.OfType<QrElement>().Any()).Should().Equal(false, false, true);
            copy.Select(page => Texts(page).Any(text => text.StartsWith("C.A.E:"))).Should().Equal(false, false, true);
            copy.Take(2).Should().OnlyContain(page => Texts(page).Contains("Continúa en la página siguiente"));
            copy.Should().OnlyContain(page => Texts(page).Contains("N°: 0004-00001234"));
        }
    }

    [Fact]
    public void LongDescriptionsWrapAndStillCountAsRows()
    {
        var longDescription = string.Join(' ', Enumerable.Repeat("palabra", 14));
        var data = SampleInvoice(lineCount: 1) with { Lines = [new FiscalDocumentLine(1m, longDescription, 10m, 10m)] };

        var texts = Texts(Build(data).First());

        texts.Where(text => text.Contains("palabra")).Should().HaveCountGreaterThan(1).And.OnlyContain(text => text.Length <= FiscalDocumentLayout.DescriptionWidth);
        string.Join(' ', texts.Where(text => text.Contains("palabra"))).Should().Be(longDescription);
    }

    [Fact]
    public void SinglePageDocumentHasNoContinuationNote()
    {
        Build(SampleInvoice()).SelectMany(Texts).Should().NotContain("Continúa en la página siguiente");
    }
}

public sealed class FiscalDocumentLayoutOptionsTests
{
    private static List<string> Texts(FiscalDocumentPage page) => page.Elements.OfType<TextElement>().Select(text => text.Text).ToList();

    [Fact]
    public void ReferenceLabelDefaultsToRemitoAndCanNameTheOriginalInvoice()
    {
        var invoice = FiscalDocumentLayoutTests.SampleInvoice();
        var note = invoice with { ReferenceLabel = "Factura:", DeliveryNoteReference = "A 0004-00000999" };

        Texts(FiscalDocumentLayout.Build(invoice, new CompanyPrintOptions()).First()).Should().Contain("Remito:").And.NotContain("Factura:");
        var texts = Texts(FiscalDocumentLayout.Build(note, new CompanyPrintOptions()).First());
        texts.Should().Contain("Factura:").And.Contain("A 0004-00000999").And.NotContain("Remito:");
    }

    [Theory]
    [InlineData("A", 3)]
    [InlineData("B", 8)]
    [InlineData("A", 2)]
    [InlineData("B", 7)]
    public void QrCarriesTheNoteVoucherType(string letter, int code)
    {
        var data = FiscalDocumentLayoutTests.SampleInvoice(letter, code, title: "NOTA");

        var qr = FiscalDocumentLayout.Build(data, new CompanyPrintOptions()).First().Elements.OfType<QrElement>().Should().ContainSingle().Subject;
        using var json = JsonDocument.Parse(AfipQrPayload.DecodeJson(qr.Url));
        json.RootElement.GetProperty("tipoCmp").GetInt32().Should().Be(code);
    }

    [Fact]
    public void NonFiscalDocumentHasNoLetterBoxCodeCaeQrVatOrConditionsBar()
    {
        var pages = FiscalDocumentLayout.Build(QuotePdfServiceTests.SampleQuote(), new CompanyPrintOptions());

        pages.Select(page => page.CopyLabel).Should().Equal("ORIGINAL", "DUPLICADO");
        var page = pages[0];
        var texts = Texts(page);
        texts.Should().Contain("PRESUPUESTO").And.Contain("N°: 00000057").And.Contain("TOTAL:").And.Contain("4.000,00");
        texts.Should().Contain("Documento no válido como Factura").And.Contain("QUILPLAC S.A.");
        texts.Should().NotContain("X").And.NotContain(text => text.StartsWith("Código") || text.StartsWith("C.A.E") || text.StartsWith("Fecha Vencimiento"));
        texts.Should().NotContain(text => text.StartsWith("C.U.I.T N° ") || text.StartsWith("Ing.Brutos") || text.StartsWith("Inicio de Actividades"));
        texts.Should().NotContain("Condiciones de Venta:").And.NotContain("I.V.A:").And.NotContain("Sub Total:");
        page.Elements.OfType<QrElement>().Should().BeEmpty();
        page.Elements.OfType<RectangleElement>().Should().NotContain(new RectangleElement(93, 17, 9, 8));
    }

    [Fact]
    public void LineUnitOfMeasureIsPrintedNextToTheQuantityWhenPresent()
    {
        var withUnit = FiscalDocumentLayout.Build(QuotePdfServiceTests.SampleQuote(1), new CompanyPrintOptions()).First();
        var without = FiscalDocumentLayout.Build(FiscalDocumentLayoutTests.SampleInvoice(lineCount: 1), new CompanyPrintOptions()).First();

        Texts(withUnit).Should().Contain("UN");
        Texts(without).Should().NotContain("UN");
    }
}
