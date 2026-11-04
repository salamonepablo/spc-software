using SPC.Web.Security;

namespace SPC.Web.Navigation;

/// <summary>
/// A leaf link rendered under a sidebar branch (e.g. "Nueva factura" under "Facturas").
/// <see cref="RequiresWrite"/> children are hidden from read-only users (Consulta).
/// </summary>
public sealed record SidebarMenuChild(string Title, string Href, string IconCss, bool RequiresWrite = true);

/// <summary>
/// A top-level sidebar entry. Branches with children render as a collapsible group
/// that expands automatically when the current route belongs to the branch.
/// </summary>
public sealed record SidebarMenuBranch(
    string Title,
    string Href,
    string IconCss,
    IReadOnlyList<string> RoutePrefixes,
    IReadOnlyList<SidebarMenuChild> Children)
{
    public bool HasChildren => Children.Count > 0;

    public bool IsExpandedFor(string relativePath)
    {
        var path = NormalizePath(relativePath);
        if (path.Length == 0)
        {
            return false;
        }

        return RoutePrefixes.Any(prefix =>
            path.Equals(prefix, StringComparison.OrdinalIgnoreCase)
            || path.StartsWith(prefix + "/", StringComparison.OrdinalIgnoreCase));
    }

    private static string NormalizePath(string relativePath)
    {
        var path = relativePath ?? string.Empty;
        var cut = path.IndexOfAny(['?', '#']);
        if (cut >= 0)
        {
            path = path[..cut];
        }

        return path.Trim('/');
    }
}

/// <summary>
/// Static definition of the sidebar navigation tree.
/// </summary>
public static class SidebarMenu
{
    private const string CreateIcon = "bi-plus-circle";

    public static IReadOnlyList<SidebarMenuBranch> SalesBranches { get; } =
    [
        Branch("Clientes", "clientes", "bi-people-fill", ["clientes"],
            new SidebarMenuChild("Nuevo cliente", "clientes/nuevo", CreateIcon)),
        Branch("Productos", "productos", "bi-box-seam-fill", ["productos"],
            new SidebarMenuChild("Nuevo producto", "productos/nuevo", CreateIcon)),
        Branch("Facturas", "invoices", "bi-receipt", ["invoices", "facturas"],
            new SidebarMenuChild("Nueva factura", "invoices/new", CreateIcon)),
        Branch("Remitos", "delivery-notes", "bi-file-earmark-text", ["delivery-notes", "remitos"],
            new SidebarMenuChild("Nuevo remito", "delivery-notes/new", CreateIcon)),
        Branch("Presupuestos", "quotes", "bi-file-earmark-text", ["quotes", "presupuestos"],
            new SidebarMenuChild("Nuevo presupuesto", "quotes/new", CreateIcon)),
        Branch("Pagos", "payments", "bi-cash-coin", ["payments", "pagos"],
            new SidebarMenuChild("Nuevo pago", "payments/new", CreateIcon)),
        Branch("Cuenta Corriente", "cuenta-corriente", "bi-list-nested-nav-menu", ["cuenta-corriente", "current-account"]),
    ];

    /// <summary>
    /// <see cref="SalesBranches"/> without the children the user cannot use (create pages need write access).
    /// </summary>
    public static IReadOnlyList<SidebarMenuBranch> SalesBranchesFor(UserCapabilities capabilities) =>
        capabilities.CanWrite
            ? SalesBranches
            : SalesBranches
                .Select(branch => branch with { Children = branch.Children.Where(child => !child.RequiresWrite).ToList() })
                .ToList();

    private static SidebarMenuBranch Branch(
        string title, string href, string iconCss, string[] routePrefixes, params SidebarMenuChild[] children) =>
        new(title, href, iconCss, routePrefixes, children);
}
