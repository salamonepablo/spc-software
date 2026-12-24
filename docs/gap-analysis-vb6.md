# Functional gap analysis: legacy VB6 vs SPC 2.0

Read-only comparison made on 2026-12-24 (`odd/tasks/polish.md`, T3) between the legacy VB6/Access system
(`C:\Trabajos Activos\SPC-Core`) and SPC 2.0 (this repository). The Access database was not opened; table and
query names come from `docs/doc_DB_SPC_SI_Tables.txt` and `docs/doc_DB_SPC_SI_Queries.txt`.

## Inventory

| Area | Status | Missing in SPC 2.0 | Legacy evidence | SPC 2.0 evidence |
|---|---|---|---|---|
| Customers | Partial (core complete) | Printed listings, listing by sales rep, IIBB registry | `Clientes.frm`, `FormListadoClientes.frm`, `FormListadoClientesPorVendedor.frm`, `clientes.rpt` | `Pages/Clientes/*`, `ClientesEndpoints.cs` |
| Products | Partial | Printed listing / preview | `FormPreviewListadoProductos.frm`, `productos.rpt` | `Pages/Productos/*`, `ProductosEndpoints.cs` |
| Prices | Partial | Two prices per product exist (invoice, quote); no dedicated price list found in the legacy either | `Articulos.frm` | Product prices only |
| Stock | Partial | Manual movements, transfers between warehouses | `FormmMovimientosStock.frm`, tables `MovIntStockC/D` | `StockEndpoints.cs` (GET only); `StockMovement` has no endpoint |
| Warehouses, categories, zones, conditions | Partial | Maintenance screens (GET only; only sales reps have POST) | `Depositos.frm` | `AuxiliaryTablesEndpoints.cs` |
| Quotes | Partial | Printing (no PDF route) | `FormPresupuesto.frm` | `PresupuestosEndpoints.cs`, `Pages/Presupuestos/*` |
| Invoices A/B | Partial | ARCA electronic invoicing (CAE), printing, modification | `FormFactura.frm` (`ActualizarCAE`, "SIN ARCA" mode), `FormFacturafacturaB.frm`, `FormImpriir.frm`, `FormModificacionFactura.frm` | `FacturasEndpoints.cs` (no PDF); CAE fields on `Factura` but no WSFE client found |
| Credit notes | Partial | Creation screen, CAE, printing | `FormNotaCredito.frm`, `FormImprimirNC.frm` | `NotasCreditoEndpoints.cs`, `CreditNotes/Detail.razor` |
| Debit notes | Partial | Same as credit notes | `FormNotasdeDebito.frm`, `FormImprimirND.frm` | `NotasDebitoEndpoints.cs`, `DebitNotes/Detail.razor` |
| Internal debit notes | Missing (data only) | Creation, listing, printing | `FormNDInterna.frm`, `FormImprimirNDInt.frm` | `InternalDebitNote` model and allocations only |
| Delivery notes | Partial | Temporary delivery notes (mapping to `CasualDeliveryNote` unconfirmed) | `FormRemito.frm`, `FormRemitoTemporal.frm` | `DeliveryNotesEndpoints.cs` (with PDF), `Pages/Remitos/*` |
| Consignments | Missing (model only) | Everything: creation, listings, report | `FormConsignaciones(2).frm`, `FormListadoConsignaciones.frm`, `MenuPrincipal_Consig.frm` | `Consignment` model without endpoint or page |
| Payments / receipts | Partial (strong) | Cheque registry and printing | `FormPagoFactura.frm`, `FormRecibo.frm`, `FormAnulacionPago.frm`, `FormChequesBapro.frm` | `PaymentsEndpoints.cs` (create, detail, receipt PDF, void, allocations), `Pages/Payments/*` |
| Current account | Partial (strong) | Balances at a given date | `FormSaldosAFecha.frm`, `FormMovCCFechas.frm` | `CurrentAccountEndpoints.cs`, `Pages/CuentaCorriente/Index.razor` |
| Cash / banks | Not determined | No equivalent table or form found in the legacy | — | — |
| Suppliers / purchases | Missing | Supplier maintenance, purchase invoice entry, supplier code lookup | `FormProveedores.frm`, `FormIngresoFacturas.frm`, `FormConsultaCodigoProveedor.frm` | Only `Product.SupplierCode` |
| Supplier payment orders | Missing | Everything | `FormOrdenPago.frm` | — |
| IIBB withholdings / perceptions | Partial | Perceptions TXT export, supplier withholding certificate, registry import | `FormTxtPercepciones.frm`, `FormComprobanteIIBB.frm`, `FormImportTxt.frm` | `CompanySettings.IsIIBBPerceptionAgent`, `IIBBAmount` on invoices |
| Sales VAT book | Missing | Everything | `FormLibroIvaVentas.frm` | — |
| Sales, balances and product listings | Missing | Everything | `FormListadoVentas.frm`, `listadoSaldos.rpt` | Only delivery note and receipt PDFs |
| Document printing | Partial | Invoices, credit/debit notes, quotes, payment orders, cheques | `FormImpriir.frm`, `FormImprimirNC/ND/NDInt.frm` | PDFs only for delivery notes and receipts |
| Sales reps and commissions | Partial | Commission settlement, employee maintenance | `FormLiqComisiones.frm`, `Empleados.frm` | Sales reps GET/POST (Admin) |
| Users and permissions | Partial (stronger security than legacy) | Per-function permissions (`UsuarioFunciones`) | `Usuarios`, `UsuarioFunciones`, `FormLogin.frm` | `UsersEndpoints.cs`, roles, 2FA |
| Backups / database compaction | Missing in the app | May be handled outside the app | `FormImportTxt.frm` ("Compactar BBDD") | — |
| Import / export (Excel, registry) | Missing for users | Everything | `FormAExcel.frm`, `FormAExcelDbf.frm`, `FormImportTxt*.frm` | Only the one-off `SPC.Migration` |
| Company settings | Missing UI | Screen and endpoint | Table `Empresa` | `CompanySettings` without endpoint or page |

## Top gaps for daily operation

1. ARCA electronic invoicing (CAE): without it invoices A/B and credit/debit notes are not legally valid.
2. Printing invoices, credit/debit notes and quotes: today only delivery notes and receipts print.
3. Stock movements: goods receipt, transfers and consignments (consignments have two menus and reports in the legacy).
4. Suppliers, purchases and payment orders.
5. Sales VAT book and IIBB perceptions export (periodic obligations; confirm with the accountant).

## Dependencies

- ARCA/CAE → valid invoices and notes → printing (the document carries the CAE) → sales VAT book → perceptions export.
- Consignments → stock movements and warehouses → consignment report.
- Suppliers → purchase invoices → stock receipt → payment orders (cash/banks or cheques) → IIBB withholdings.
- Commissions → sales and payment listings (allocations already exist).
- Internal debit note screen → data already present through allocations, low cost.

## Not determined

- The legacy ARCA mechanism (`ActualizarCAE`, `FEAFIP.cache`, "SIN ARCA" mode in `FormFactura.frm`) was not traced to the service call.
- Whether SPC 2.0 issues CAE some other way (no WSFE client found in `SPC.API`).
- Price lists, `RemitoTemp` ↔ `CasualDeliveryNote` mapping, cash/banks, extra modules in `SPC-Retail`/`SPC-Minimal`, whether invoice modification is a deliberate rule, and how backups are done.

## Agreed order (2026-12-24)

1. Printing invoices, credit/debit notes and quotes.
2. Stock movements and consignments.
3. Suppliers, purchases and payment orders.
4. ARCA electronic invoicing (CAE).
