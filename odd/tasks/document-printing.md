# Document Printing — SPC 2.0

Print SPC 2.0 documents as server-side PDFs reproducing the legacy VB6 forms in `C:\trabajos activos\SPC-Core` (examples: `Recibo-6991.pdf`, `Recibo 0005-06983.pdf`, `F_A_10488.pdf`, `F_B_*.pdf`, `NC-747.pdf`, `ND30.pdf`, `NewPresup005.pdf`).
Branch `feature/document-printing` from `main` `a32b744`. Read until `## Log`; the Log holds the user's verbatim decisions.

## Specs

- **S1 — Problem.** User: "La impresión sale una impresión de la \"página\" que estamos viendo, las impresiones de todos los documentos deberían ser similares a los ejemplos que están en la carpeta C:\trabajos activos\SPC-Core". Today payment "Imprimir recibo" calls `window.print()` on the detail page.
- **S2 — Mechanism.** User: "PDF en la API, como el remito". Follow the delivery note pattern (`DeliveryNotePdfService`, PDFsharp, `DeliveryNoteFontResolver`, inline + download endpoints, Web link with `target=_blank`).
- **S3 — Order.** User: "Recibo primero, después el resto" — receipt (Oficial and X) first in its own commit; then invoice A/B, credit note, debit note and quote, one commit each.
- **S4 — Receipt layout (legacy `FormVerPagoFactura.frm` `ImprimirReciboE` :1587-1834 and `ImprimirReciboX` :1837-2066).** A4, one page labeled "ORIGINAL" (legacy prints a single copy). Oficial: logo, title "RECIBO OFICIAL", number `{PointOfSale:0000}-{PaymentNumber:00000000}`, "Fecha: dd/MM/yyyy", company block ("QUILPLAC S.A." / "Andrés Baranda 520 - CP (1878) - Quilmes" / "Pcia. Buenos Aires" / "Tel. 4257-5875") and fiscal block ("C.U.I.T N° 30-70843254-3", "Ing.Brutos N° 30-70843254-3", "Inicio de Actividades: 11-06-2003", "I.V.A. Responsable Inscripto"); customer box Señor(es), C.U.I.T N°, Domicilio, Localidad, Teléfono, I.V.A.; band "*** www.quilplac.com ***"; "DETALLE DEL RECIBO" with fixed lines "* Efectivo:", "* Transferencia:", "* Cheques Varios:", "* Retenciones:" (always printed, $ 0,00 when absent); "Obs.: " + notes uppercase when present; black "TOTAL:" box with amount; black "RECIBIMOS PESOS:" box and amount in words uppercase wrapped. Recibo X: no logo, company, fiscal data or web band text; title "RECIBO X"; customer box without CUIT/IVA; detail lines Efectivo, Transferencia, Cheques Varios, Rezago, Mercadería, Tarjeta. Default format by line (L1 Billing → Oficial, L2 Budget → X), overridable like the existing detail-page selector. Method mapping by code: EF→Efectivo, TR→Transferencia, CH→Cheques Varios, TC/TD→Tarjeta, RZ→Rezago, ME→Mercadería; methods without a line (e.g. retentions on Oficial) go to Retenciones when typed as such, otherwise follow their type.
- **S5 — Amount in words.** The printed amount in words must be correct Spanish: 1000 → "mil", 100 → "cien", 21 → "veintiuno", 500 → "quinientos", 700 → "setecientos", 900 → "novecientos", millions in words; format "<words> pesos con NN/100". Today the page helper prints "uno mil pesos".
- **S6 — Company data** come from configuration with the legacy values as defaults; logo from `SPC.Web/wwwroot/images/Quilplac.jpg` (copy available to the API).

## Tasks

- [x] T1 — S5: shared amount-in-words helper with tests; payment detail page uses it. Route: gentle-ai-worker (context backstop). Commit: see T2
- [x] T2 — S1, S2, S4, S6: receipt PDF service, endpoints, Web "Imprimir recibo" opens the PDF. Route: gentle-ai-worker (context backstop). Commit: this receipt commit (suite 507/5/0; visual check pending in T7)
- [ ] T3 — S3: invoice A/B PDF. Route: explore legacy + worker. Commit: —
- [ ] T4 — S3: credit note PDF. Commit: —
- [ ] T5 — S3: debit note PDF. Commit: —
- [ ] T6 — S3: quote PDF. Commit: —
- [ ] T7 — All: runtime check on SPC TEST with ego, session logs. Commit: —

## Log

- L1 (2026-11-04, user): "La impresión sale una impresión de la \"página\" que estamos viendo, las impresiones de todos los documentos deberían ser similares a los ejemplos que están en la carpeta C:\trabajos activos\SPC-Core fijate de completar vos las pruebas de la nueva feature con ego, no tengo tiempo."
- L2 (user): format "PDF en la API, como el remito"; order "Recibo primero, después el resto"; "dale seguimos con las impresiones,".
- L3 (exploration, receipt): legacy prints one "ORIGINAL" page, no cheque detail, no signature; SPC 2.0 has no GET payment by id, `PaymentDetailResponse` lacks address/city/phone/IVA/point of sale; receipt format Official/X not persisted (derived from line in Web); amount-in-words helper is private in `Payments/Detail.razor` :375-391 with several errors; no retention payment method seeded.
- L4 (worker, T1+T2 implemented, uncommitted): amount words keep the cardinal form at the end ("veintiuno pesos", "uno pesos") and apocopate before mil/millones ("veintiún mil", "un millón"). Retention detection: code RE/RT/RET or description containing "reten". Amounts whose line the format does not print (e.g. Tarjeta on Oficial, Retenciones on X) are appended after the fixed lines so the detail adds up to the total. Notes printed = `Payment.AppliesToDescription`; address/city/phone from `Customer` fields (not delivery addresses). Voided payments print without an "ANULADO" mark. Logo copied to `SPC.API/Assets/Quilplac.jpg` (content, copied to output; 2 MB, so the Oficial PDF is ~2.1 MB).
