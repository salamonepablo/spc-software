# SPC - Integral Management Software

[![Version](https://img.shields.io/badge/Version-1.0.0-blue)]()
[![.NET](https://img.shields.io/badge/.NET-10.0-512BD4)](https://dotnet.microsoft.com/)
[![Blazor](https://img.shields.io/badge/Blazor-Server-512BD4)](https://blazor.net/)
[![Tests](https://img.shields.io/badge/Tests-298%20passing-brightgreen)]()
[![License](https://img.shields.io/badge/License-Proprietary-red)](LICENSE)

## Overview

SPC is an **ERP-style business management system** built with .NET and designed for real operational environments.

The project demonstrates the **modernization of a legacy VB6 + Microsoft Access system into a modern .NET architecture**, using ASP.NET Core, Blazor and Entity Framework Core.

The system manages real business processes such as **customers, invoicing, stock control, delivery management and financial accounts**, following modern backend and architectural practices.

---

## Why this project exists

This project was created to **modernize a real business management system originally developed in VB6** and used in operational environments.

The goal is to migrate the legacy architecture to a modern backend while preserving the existing business logic and improving:

- maintainability
- modularity
- scalability
- testing capabilities

---

## Key Capabilities

• Clean Architecture implementation  
• Minimal APIs backend design  
• Entity Framework Core data layer  
• Integration and unit testing with xUnit  
• Legacy system modernization strategy  
• Modular business logic and domain entities  

---

## Features

- **Customer Management**  
  Full CRUD with soft delete and multiple addresses.

- **Product Catalog**  
  Stock control across multiple warehouses.

- **Invoicing**  
  Electronic invoicing with ARCA integration (Argentina).

- **Delivery Notes**  
  Shipping management.

- **Quotes**  
  Budget generation.

- **Credit/Debit Notes**  
  Adjustments and corrections.

- **Current Accounts**  
  Customer balance tracking.

- **IIBB Withholdings**  
  ARBA integration (Buenos Aires province).

- **License System**  
  Modular feature licensing (Base / Premium / Enterprise).

---

## Tech Stack

| Layer | Technology |
|------|------------|
| Frontend | Blazor Server |
| Backend | ASP.NET Core 10 (Minimal APIs) |
| Database | SQLite (dev) / SQL Server (prod) |
| ORM | Entity Framework Core 10 |
| Auth | ASP.NET Core Identity + JWT (API), cookie session BFF (Web), optional TOTP 2FA |
| Testing | xUnit + FluentAssertions |

---

## Languages

- **Supported:** Spanish (Argentina, `es-AR`, the default) and English (United States, `en-US`).
- **How the language is chosen:** a user's saved preference (set in "Mi cuenta" or with the `ES | EN` selector at the top
  right, stored on the user and used on every device) wins; otherwise the browser language (`Accept-Language`: any `en-*`
  is English, anything else Spanish); otherwise `es-AR`. Dates, numbers and amounts follow the language
  (`1.234,56` in Spanish, `1,234.56` in English); amounts stay in pesos.
- **Printed documents are always in Spanish** (delivery notes, payment receipts and any future invoice or credit/debit
  note), with Argentine number, date and currency formats, whatever the user's language: Ley 24.240 art. 10 requires
  sale documents to be written in Spanish and ARCA RG 1415 fixes the mandatory legends in Spanish. This is not legal
  advice: confirm with the company's accountant.
- **API messages:** the API keeps its Spanish texts and adds a stable `code`; the Web translates by code and falls back
  to the API text. See [docs/api-errors.md](docs/api-errors.md) and [docs/security.md](docs/security.md#language-i18n).
- **Adding a language:** add the `.resx` files of every resource group in `SPC.Web/Resources` (for example
  `SharedResource.fr.resx`, `CustomersResource.fr.resx`, ...) and one entry in `SupportedLanguages.All`
  (`SPC.Shared/Security/SupportedLanguages.cs`) plus its `Language_<tag>` name in the resources. The selectors, the
  culture handling and the API validation are built from that list. Printed documents do not change.

---

## Architecture

The project follows **Clean Architecture principles** with clear separation of concerns.

```

┌─────────────────────────────────────────────────────────────┐
│                      PRESENTATION                           │
│              (Blazor Pages, API Endpoints)                  │
├─────────────────────────────────────────────────────────────┤
│                      APPLICATION                            │
│                (Services, DTOs / Contracts)                 │
├─────────────────────────────────────────────────────────────┤
│                        DOMAIN                               │
│              (Entities in SPC.Shared)                       │
├─────────────────────────────────────────────────────────────┤
│                    INFRASTRUCTURE                           │
│              (EF Core, SPCDbContext)                        │
└─────────────────────────────────────────────────────────────┘

```

---

## Project Structure

```

spc-software/
├── SPC.API/                    # REST API backend
│   ├── Contracts/              # DTOs (Request/Response)
│   ├── Data/                   # Entity Framework context
│   ├── Endpoints/              # Minimal API endpoint modules
│   ├── Services/               # Business logic layer
│   └── Program.cs
│
├── SPC.Shared/                 # Shared domain models
│
├── SPC.Web/                    # Blazor Server frontend
│
├── SPC.Tests/                  # Test suite
│   ├── Integration/
│   └── Unit/
│
└── docs/                       # Documentation
├── adr/                    # Architecture Decision Records
└── *.md                    # Technical documentation

````

---

## Getting Started

### Prerequisites

- .NET 10 SDK  
- Visual Studio 2022 or VS Code  
- SQL Server (for production)

---

### Installation

```bash
git clone https://github.com/salamonepablo/spc-software.git
cd spc-software

dotnet restore
dotnet build
````

---

### Running the Application

**API (Backend)**

```bash
cd SPC.API
dotnet run
```

API available at:

```
https://localhost:5001
```

Swagger:

```
https://localhost:5001/swagger
```

---

**Web (Frontend)**

```bash
cd SPC.Web
dotnet run
```

Application available at:

```
https://localhost:5002
```

---

### First Administrator (Security Bootstrap)

Users are ASP.NET Core Identity accounts stored in schema `auth` (there is no self-registration).
On the first start with no users, the API creates an `Admin` account from these environment variables:

```bash
Security__Bootstrap__AdminUserName=admin
Security__Bootstrap__AdminPassword=<initial password: 12+ chars, upper, lower, digit>
```

The account must change its password on first login. Once any user exists the bootstrap does nothing,
so **remove both variables after the first start**. Never put them in `appsettings*.json`.
See [docs/security.md](docs/security.md).

**Signing in to the Web**

1. Start the API with the bootstrap variables above (and `Security__Jwt__SigningKey` outside Development).
2. Start the Web (`ApiSettings:BaseUrl` must point at the API).
3. Open the Web: every page redirects to `/login`. Sign in with the bootstrap user name and password.
4. The Web sends you to `/account/change-password` until the initial password is changed.
5. As Admin, create the other users in **Usuarios** (`/users`). Each user can enable two-step verification
   in **Mi cuenta** (`/account`).

The browser only talks to the Web; API tokens stay on the Web server (see "Web session" in
[docs/security.md](docs/security.md)).

---

### Running Tests

Run all tests:

```bash
dotnet test
```

Run with detailed output:

```bash
dotnet test --logger "console;verbosity=detailed"
```

---

### Data Migration (CSV)

The migration tool runs **CSV imports by default** and auto-generates missing CSVs from Access.

```bash
# Recreate database (optional)
cd SPC.API
dotnet ef database drop --force
dotnet ef database update

# Import data from CSV (auto-export from Access if missing)
cd ..\SPC.Migration
dotnet run
```

CSV files are expected in `SPC.Migration/data`. If any are missing, the tool runs
`SPC.Migration/export_access.py` to regenerate them. The CSV export step requires Windows.

---

## API Endpoints

### Customers

| Method | Endpoint               | Description               |
| ------ | ---------------------- | ------------------------- |
| GET    | `/api/clientes`        | List all active customers |
| GET    | `/api/clientes/{id}`   | Get customer by ID        |
| GET    | `/api/clientes/buscar` | Search customers          |
| POST   | `/api/clientes`        | Create customer           |
| PUT    | `/api/clientes/{id}`   | Update customer           |
| DELETE | `/api/clientes/{id}`   | Soft delete               |

---

### Products

| Method | Endpoint                | Description     |
| ------ | ----------------------- | --------------- |
| GET    | `/api/productos`        | List products   |
| GET    | `/api/productos/{id}`   | Get product     |
| GET    | `/api/productos/buscar` | Search products |
| POST   | `/api/productos`        | Create product  |
| PUT    | `/api/productos/{id}`   | Update product  |

---

### Invoices (Facturas)

| Method | Endpoint                      | Description              |
| ------ | ----------------------------- | ------------------------ |
| GET    | `/api/facturas`               | List invoices            |
| GET    | `/api/facturas/{id}`          | Get invoice by ID        |
| GET    | `/api/facturas/buscar`        | Search invoices          |
| GET    | `/api/facturas/cliente/{id}`  | Get by customer          |
| GET    | `/api/facturas/fecha`         | Get by date range        |
| POST   | `/api/facturas`               | Create invoice           |
| POST   | `/api/facturas/{id}/anular`   | Void invoice             |

---

### Quotes (Presupuestos)

| Method | Endpoint                      | Description        |
| ------ | ----------------------------- | ------------------ |
| GET    | `/api/presupuestos`           | List quotes        |
| GET    | `/api/presupuestos/{id}`      | Get quote by ID    |
| POST   | `/api/presupuestos`           | Create quote       |
| POST   | `/api/presupuestos/{id}/anular` | Void quote      |

---

### Credit Notes (Notas de Crédito)

| Method | Endpoint                         | Description           |
| ------ | -------------------------------- | --------------------- |
| GET    | `/api/notas-credito`            | List credit notes     |
| GET    | `/api/notas-credito/{id}`       | Get credit note by ID |
| POST   | `/api/notas-credito`            | Create credit note    |
| POST   | `/api/notas-credito/{id}/anular` | Void credit note   |

---

### Debit Notes (Notas de Débito)

| Method | Endpoint                       | Description          |
| ------ | ------------------------------ | -------------------- |
| GET    | `/api/notas-debito`           | List debit notes     |
| GET    | `/api/notas-debito/{id}`      | Get debit note by ID |
| POST   | `/api/notas-debito`           | Create debit note    |
| POST   | `/api/notas-debito/{id}/anular` | Void debit note   |

---

### Current Accounts (Cuenta Corriente)

| Method | Endpoint                                      | Description                    |
| ------ | --------------------------------------------- | ------------------------------ |
| GET    | `/api/cuenta-corriente/{customerId}`         | Get customer account summary   |
| GET    | `/api/cuenta-corriente/{customerId}/movements` | Get movements with date range |
| GET    | `/api/cuenta-corriente/{customerId}/balance` | Get current balance (L1/L2)    |
| POST   | `/api/cuenta-corriente/{customerId}/initial-balance` | Set initial balance   |

---

## Architecture Decisions

Key architectural decisions are documented in **docs/adr**.

Examples:

* Minimal APIs vs Controllers
* Clean Architecture approach
* Soft Delete strategy
* Database strategy (SQLite dev / SQL Server prod)
* Modular licensing system

---

## Naming Convention

All internal code uses **English identifiers** for classes, properties, methods, and variables:

| Domain | Class Name | API Route (Spanish) |
|--------|------------|---------------------|
| Customers | `Customer` | `/api/clientes` |
| Products | `Product` | `/api/productos` |
| Invoices | `Invoice`, `InvoiceDetail` | `/api/facturas` |
| Quotes | `Quote`, `QuoteDetail` | `/api/presupuestos` |
| Credit Notes | `CreditNote`, `CreditNoteDetail` | `/api/notas-credito` |
| Debit Notes | `DebitNote`, `DebitNoteDetail` | `/api/notas-debito` |
| Delivery Notes | `DeliveryNote`, `DeliveryNoteDetail` | `/api/remitos` |
| Sales Reps | `SalesRep` | `/api/vendedores` |
| Warehouses | `Warehouse` | `/api/depositos` |
| Categories | `Category` | `/api/rubros` |

> **Note:** API routes remain in Spanish for backwards compatibility with existing integrations.

---

## Current Status

### Implemented (v1.0.0)

- REST API with full CRUD for Customers, Products
- Full CRUD for Invoices, Quotes, Credit Notes, Debit Notes
- Business rules: Invoice A vs B, IIBB perception, multi-level discounts, VAT immutability
- Blazor Server UI for Customer management (list, create, edit, delete)
- Blazor Server UI for Products, Invoices, Quotes, Stock
- **Current Account module** with movement tracking and balance calculation
  - Document type resolution (no more collapsing to "Otros")
  - Explicit search flow with date range selection
  - Full period retrieval without pagination limits
  - Drill-down navigation to payment and note details
- Clean Architecture with CQRS-lite pattern (Query + Command services)
- Integration and Unit tests (298 tests passing)
- Architecture Decision Records (ADRs)
- CSV-based data migration tool with bulk inserts and skip logging
- **English naming convention** for all code identifiers

### Planned

- Authentication and role management
- Invoicing module with ARCA (AFIP) integration
- PDF generation with QR codes
- Docker deployment

---

## Screenshots

### Dashboard
![Home Dashboard](docs/images/home-dashboard.png)

### Cuenta Corriente (Current Account)
![Cuenta Corriente](docs/images/cuenta-corriente.png)

---

## License

Proprietary – All rights reserved.

---

## Author

**Pablo Salamone**  
Software Developer  
GitHub: [https://github.com/salamonepablo](https://github.com/salamonepablo)

