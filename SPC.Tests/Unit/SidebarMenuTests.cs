extern alias SPCWEB;

using FluentAssertions;
using SidebarMenu = SPCWEB::SPC.Web.Navigation.SidebarMenu;

namespace SPC.Tests.Unit;

public class SidebarMenuTests
{
    [Theory]
    [InlineData("Clientes", "clientes", "Nuevo cliente", "clientes/nuevo")]
    [InlineData("Productos", "productos", "Nuevo producto", "productos/nuevo")]
    [InlineData("Facturas", "invoices", "Nueva factura", "invoices/new")]
    [InlineData("Remitos", "delivery-notes", "Nuevo remito", "delivery-notes/new")]
    [InlineData("Presupuestos", "quotes", "Nuevo presupuesto", "quotes/new")]
    [InlineData("Pagos", "payments", "Nuevo pago", "payments/new")]
    public void SalesBranch_ExposesCreatePageAsChild(string title, string href, string childTitle, string childHref)
    {
        var branch = SidebarMenu.SalesBranches.Single(b => b.Title == title);

        branch.Href.Should().Be(href);
        branch.Children.Should().ContainSingle(c => c.Title == childTitle && c.Href == childHref);
    }

    [Fact]
    public void SalesBranches_KeepMenuOrder_AndCurrentAccountHasNoChildren()
    {
        SidebarMenu.SalesBranches.Select(b => b.Title).Should().Equal(
            "Clientes", "Productos", "Facturas", "Remitos", "Presupuestos", "Pagos", "Cuenta Corriente");
        SidebarMenu.SalesBranches.Single(b => b.Title == "Cuenta Corriente").Children.Should().BeEmpty();
    }

    [Theory]
    [InlineData("invoices", true)]
    [InlineData("invoices/new", true)]
    [InlineData("/invoices/A/3/1234", true)]
    [InlineData("facturas/nueva", true)]
    [InlineData("Invoices/New?draft=1", true)]
    [InlineData("invoices#top", true)]
    [InlineData("invoicesx", false)]
    [InlineData("quotes/new", false)]
    [InlineData("", false)]
    public void InvoicesBranch_IsExpandedOnlyInsideItsRoutes(string relativePath, bool expected)
    {
        var invoices = SidebarMenu.SalesBranches.Single(b => b.Title == "Facturas");

        invoices.IsExpandedFor(relativePath).Should().Be(expected);
    }

    [Theory]
    [InlineData("Remitos", "remitos/nuevo")]
    [InlineData("Presupuestos", "presupuestos/nuevo")]
    [InlineData("Pagos", "pagos/15")]
    [InlineData("Cuenta Corriente", "current-account")]
    public void Branch_IsExpandedForSpanishCompatibilityRoutes(string title, string relativePath)
    {
        SidebarMenu.SalesBranches.Single(b => b.Title == title).IsExpandedFor(relativePath).Should().BeTrue();
    }
}
