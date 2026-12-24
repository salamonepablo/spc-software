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
    public void ShortStoredDocumentPrintsAsDniAndConsumerFinalStillPrintsTheAddressLabels()
    {
        var dni = FiscalDocumentCustomer.FromStored("Juan Pérez", "30.123.456", "Calle 1", "Lanús", null, "Consumidor Final", "CF");
        dni.TaxIdLabel.Should().Be("D.N.I N°:");
        dni.TaxId.Should().Be("30123456");

        var data = SampleInvoice("B", 6) with { Customer = dni };
        var texts = Texts(Build(data).First());
        texts.Should().Contain("D.N.I N°:").And.Contain("30123456").And.NotContain("C.U.I.T N°:");
        texts.Should().Contain("Domicilio:").And.Contain("Localidad:");

        var anonymous = SampleInvoice("B", 6, consumerFinal: true);
        Texts(Build(anonymous).First()).Should().NotContain("C.U.I.T N°:").And.NotContain("D.N.I N°:");
    }

    [Fact]
    public void AddressLabelsArePrintedEvenWhenTheCustomerHasNoAddress()
    {
        var customer = FiscalDocumentCustomer.FromStored("CONSUMIDOR FINAL", null, null, null, null, "Consumidor Final", "CF");
        var page = Build(SampleInvoice("B", 6) with { Customer = customer }).First();

        var labels = page.Elements.OfType<TextElement>().Where(text => text.Text is "Domicilio:" or "Localidad:").ToList();
        labels.Select(label => (label.Text, label.X, label.Y)).Should().BeEquivalentTo([("Domicilio:", 15d, 55d), ("Localidad:", 15d, 62d)]);
    }

    private const string MonotributoLegend1 = "El crédito fiscal discriminado en el presente comprobante, solo podrá ser";
    private const string MonotributoLegend2 = "computado a efectos del Régimen de Sostenimiento e Inclusión Fiscal";
    private const string MonotributoLegend3 = "para Pequeños Contribuyentes de la Ley Nº 27.618";

    private static FiscalDocumentData WithVatCondition(FiscalDocumentData data, string description, string code) => data with
    {
        Customer = FiscalDocumentCustomer.FromStored("Kiosco Uno", "20123456786", "Mitre 1", "Quilmes", null, description, code)
    };

    [Theory]
    [InlineData("A", 1)]
    [InlineData("A", 3)]
    [InlineData("A", 2)]
    public void MonotributoCustomerGetsTheLey27618LegendOnLetterADocumentsAtTheLegacyPosition(string letter, int code)
    {
        var page = Build(WithVatCondition(SampleInvoice(letter, code), "Monotributo", "MO")).First();

        var legend = page.Elements.OfType<TextElement>().Where(text => text.Text.StartsWith("El crédito fiscal") || text.Text.StartsWith("computado a") || text.Text.StartsWith("para Pequeños")).ToList();
        legend.Select(text => (text.Text, text.X, text.Y, text.FontSize)).Should().Equal(
            (MonotributoLegend1, 40d, 242d, 7d), (MonotributoLegend2, 40d, 245d, 7d), (MonotributoLegend3, 40d, 248d, 7d));
    }

    [Theory]
    [InlineData("A", "Responsable Inscripto", "RI")]
    [InlineData("B", "Monotributo", "MO")]
    public void LegendIsNotPrintedForOtherConditionsOrLetterB(string letter, string description, string code)
    {
        var data = WithVatCondition(SampleInvoice(letter, letter == "A" ? 1 : 6), description, code);

        Build(data).SelectMany(Texts).Should().NotContain(MonotributoLegend1).And.NotContain(MonotributoLegend3);
    }

    [Fact]
    public void MonotributoIsRecognisedByDescriptionWhenTheCodeIsMissing()
    {
        FiscalDocumentCustomer.FromStored("X", null, null, null, null, "Monotributo", null).IsMonotributo.Should().BeTrue();
        FiscalDocumentCustomer.FromStored("X", null, null, null, null, "Responsable Inscripto", "RI").IsMonotributo.Should().BeFalse();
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
        texts.Should().NotContain("I.V.A. 21%:");
    }

    [Fact]
    public void InvoiceBPrintsSubTotalLikeTheLegacyWithTheDocumentAmountAtTheLegacyPosition()
    {
        var page = Build(SampleInvoice("B", 6)).First();

        var label = page.Elements.OfType<TextElement>().Single(text => text.Text == "Sub Total:");
        (label.X, label.Y).Should().Be((135d, 245d));
        var amount = page.Elements.OfType<TextElement>().Single(text => text.Y == 245 && text.X == 198);
        amount.Text.Should().Be("1.234,56");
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
    public void QuoteUsesTheLegacyTemplateWithoutCompanyBlockLogoOrCustomerCuit()
    {
        var pages = FiscalDocumentLayout.Build(QuotePdfServiceTests.SampleQuote(), new CompanyPrintOptions());

        pages.Select(page => page.CopyLabel).Should().Equal("ORIGINAL", "DUPLICADO");
        var page = pages[0];
        var texts = Texts(page);
        texts.Should().Contain("X").And.Contain("PRESUPUESTO Nº").And.Contain("Documento no válido como Factura");
        texts.Should().Contain("CANTIDAD").And.Contain("DETALLE").And.Contain("PRECIO Unit.").And.Contain("IMPORTE").And.Contain("TOTAL $");
        texts.Should().Contain("00000057").And.Contain("77").And.Contain("05/03/2026").And.Contain("Baterías Sur SRL").And.Contain("Mitre 100").And.Contain("Quilmes");
        texts.Should().Contain(text => text.StartsWith("Señor/es: ....")).And.Contain(text => text.StartsWith("Domicilio: ....")).And.Contain(text => text.StartsWith("Fecha: ...."));
        texts.Should().NotContain("QUILPLAC S.A.").And.NotContain("TOTAL:").And.NotContain("PRESUPUESTO").And.NotContain("N°: 00000057");
        texts.Should().NotContain(text => text.StartsWith("C.U.I.T") || text.StartsWith("Ing.Brutos") || text.StartsWith("Código") || text.StartsWith("C.A.E"));
        texts.Should().NotContain("30-71234567-8").And.NotContain("I.V.A:").And.NotContain("Condiciones de Venta:").And.NotContain("Teléfono:");
        page.Elements.OfType<LogoElement>().Should().BeEmpty();
        page.Elements.OfType<QrElement>().Should().BeEmpty();
        page.Elements.OfType<RectangleElement>().Should().Contain(new RectangleElement(112, 25, 7, 7)).And.Contain(new RectangleElement(25, 10, 175, 265));
    }

    [Fact]
    public void QuoteDrawsTheDottedRowGridAndLegacyColoursAndPositions()
    {
        var page = FiscalDocumentLayout.Build(QuotePdfServiceTests.SampleQuote(), new CompanyPrintOptions())[0];

        page.Elements.OfType<LineElement>().Count(line => line.Dotted && line.Y1 == line.Y2 && line.X1 == 25 && line.X2 == 200).Should().Be(22);
        var copy = page.Elements.OfType<TextElement>().Single(text => text.Text == "ORIGINAL");
        (copy.X, copy.Y, copy.Color).Should().Be((30d, 15d, TextColor.Red));
        var customerCode = page.Elements.OfType<TextElement>().Single(text => text.Text == "77");
        (customerCode.X, customerCode.Y, customerCode.Color).Should().Be((30d, 25d, TextColor.Red));
        var number = page.Elements.OfType<TextElement>().Single(text => text.Text == "00000057");
        (number.X, number.Y, number.Color).Should().Be((165d, 26d, TextColor.Blue));
    }

    [Fact]
    public void QuoteRowsAreEightMillimetresApartWithTheDiscountedUnitPriceAndTheTotalInTheBottomRow()
    {
        var data = QuotePdfServiceTests.SampleQuote(2) with
        {
            Lines = [new FiscalDocumentLine(2m, "Producto 1", 900m, 1800m), new FiscalDocumentLine(1m, "Producto 2", 500m, 500m)],
            Totals = new FiscalDocumentTotals(2300m, 0m, 0m, 0m, 0m, 0m, 2300m)
        };
        var page = FiscalDocumentLayout.Build(data, new CompanyPrintOptions())[0];

        var rows = page.Elements.OfType<TextElement>().Where(text => text.Text.StartsWith("Producto ")).ToList();
        rows.Select(row => (row.X, row.Y)).Should().Equal((57d, 82d), (57d, 90d));
        var texts = Texts(page);
        texts.Should().Contain("900,00").And.Contain("1.800,00").And.Contain("500,00").And.Contain("2.300,00");
        page.Elements.OfType<TextElement>().Single(text => text.Text == "TOTAL $").Should().Match<TextElement>(text => text.X == 125 && text.Y == 264);
    }

    [Fact]
    public void QuoteDoesNotPrintTheUnitOfMeasureBecauseTheLegacyDoesNot()
    {
        Texts(FiscalDocumentLayout.Build(QuotePdfServiceTests.SampleQuote(1), new CompanyPrintOptions()).First()).Should().NotContain("UN");
    }
}
