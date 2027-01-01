# Dukkan | دكان

[![Tests](https://github.com/mahmoud-abdelsabour/SalesApp/actions/workflows/tests.yml/badge.svg)](https://github.com/mahmoud-abdelsabour/SalesApp/actions/workflows/tests.yml)

> A bilingual (Arabic / English) point-of-sale and sales management system for retail shops, built with ASP.NET Core MVC (.NET 10), Entity Framework Core 10 and SQL Server.

---

## 🔗 Quick Links

| Resource | Link |
|----------|------|
| **Live URL** | http://mahmoudahmed2003-001-site1.ltempurl.com |
| **Default Login** | Username: `admin` / Password: `Admin@123` |
| **GitHub Repo** | https://github.com/mahmoud-abdelsabour/SalesApp |

---

## 📋 Table of Contents

1. [Project Overview](#project-overview)
2. [Highlights](#highlights)
3. [Technology Stack](#technology-stack)
4. [Features](#features)
5. [Roles & Permissions](#roles--permissions)
6. [Database Schema](#database-schema)
7. [Project Structure](#project-structure)
8. [Security Implementation](#security-implementation)
9. [Design, Themes & Languages](#design-themes--languages)
10. [Business Logic](#business-logic)
11. [Local Setup](#local-setup)
12. [Tests](#tests)
13. [Deployment](#deployment)
14. [Screenshots](#screenshots)

---

## Project Overview

Dukkan ("shop" in Arabic) covers the full sales cycle of a small retail business: product catalog, customers, a fast cashier screen, invoices, stock, reports and user access control. Every screen works in English and Arabic (right-to-left), in light and dark themes, from phones to desktops.

---

## Highlights

- **Cashier (POS) screen** with barcode scanning, keyboard shortcuts, item and invoice discounts, automatic receipt printing and a full-screen mode
- **Cashier shifts**: every cashier counts their own drawer at the start and the end, and any shortage or surplus shows
- **Roles and permissions**: ready-made and custom roles, enforced on the server and reflected in the interface
- **Audit trail**: every change, sale, sign-in, export and refusal is recorded with who, when and old → new values, with its own reports
- **Nothing is lost**: deleted records go to a recycle bin and can be restored, with conflict checks
- **Eight reports** with charts, server-side paging and Excel / PDF export, including profit & margin
- **Custom visual identity** with its own logo, light and dark themes and full RTL support
- **Layered architecture**: thin controllers, services holding the application logic

---

## Technology Stack

| Layer | Technology |
|-------|-----------|
| Framework | ASP.NET Core MVC (.NET 10) |
| Language | C# |
| ORM | Entity Framework Core 10 (Code First), with a query filter for soft delete |
| Database | SQL Server / LocalDB |
| Frontend | Bootstrap 4.6, jQuery, Razor, custom CSS design tokens |
| UI Libraries | Select2 (searchable drop-downs), SweetAlert2 11 (dialogs) |
| Charts | Chart.js 3.9.1 |
| Icons & fonts | Phosphor Duotone icons; Reem Kufi, IBM Plex Sans Arabic, IBM Plex Mono |
| Auth | Cookie authentication with single-session control and role-based permissions |
| Password hashing | PBKDF2 (HMAC-SHA256, 100,000 iterations, per-user salt) |
| Excel export | EPPlus 4.5.3.3 |
| PDF | Printable, RTL-aware pages saved as PDF from the browser's print dialog |
| i18n | .resx resource files (en-US + ar-EG) and inline bilingual text |

> Front-end libraries, icons and fonts are loaded from public CDNs, so the browser needs internet access.

---

## Features

### Sales
- **Barcode scanning**: scan a product anywhere on the cashier screen and it is added to the order; if a code can't be read, type its number instead. An unknown code or a product out of stock gives a message and a sound
- **Cashier (POS)**: product search and category filters, stock-aware product tiles, customer search with a walk-in default, per-item and invoice discounts, cash or card, amount paid with the change to give back (saved and printed on the receipt), automatic printing
  - Shortcuts: `F2` search, `Enter` add the only match, `F4` amount paid, `F6` cash or card, `F9` charge, `F8` full screen
- **Cashier shifts**: one drawer for each person. They count the opening cash, sell, record any cash put in or taken out, and count again at the end; only then is the expected amount shown, with the shortage or surplus
  - Managers see every shift and the totals per cashier, close a shift that was left open, correct a wrongly typed amount (with a reason), print a shift report with room for signatures (A4 or 80 mm) and export to Excel or PDF
  - The money of a cancelled cash invoice is taken from a drawer, and card sales never count as cash. Selling can require an open shift (Settings, on by default)
  - Cash and card are only recorded: the app isn't connected to a card machine
- **Create Invoice**: multi-line back-office invoice with per-line and invoice-level discounts and stock warnings
- **Invoices**: search and filter by date range, customer, status and payment; details; cancel (returns the stock)
- **Printing**: A4 invoice or 80 mm thermal receipt layout; the choice is remembered on that computer

### Catalog
- **Products, Categories, Customers**: add, edit and delete, with bilingual names where relevant
- **Barcodes**: one per product, unique, scanned or typed on the product form; a product without a printed barcode gets a store code (EAN-13)
- **Barcode labels**: choose products (scan, search or a whole category) and how many of each, see the labels as they will look, and print them on A4 sticker sheets or a label printer. Three designs, Arabic or English or both, black or colour, with or without product name, price and shop name; a half-used sheet can start from any sticker
- **Cost price** per product, used for profit reporting
- **Unique customer phone numbers**; a category can't be deleted while it has products

### Dashboard & Reports
- **Dashboard**: quick access tiles, total confirmed revenue, record counts, sales over 30 days, revenue by category, top 5 products
- **Low-stock alerts** on the dashboard, with a configurable level and a show / hide switch
- **Reports**: Overview, Sales by Date, by Period (week / month / year with growth; weeks start on Sunday), by Customer, by Product, by Category, Profit & Margin, Inventory & Low Stock
- **Exports**: Excel and PDF for reports, invoices, products and customers (honouring the current filters, never paginated), plus a single-invoice Excel export

### Administration
- **Users**: create, edit, assign a role, activate / deactivate; everyone can change their own password
- **Roles**: create custom roles and choose exactly which pages and actions they allow
- **Settings**: shop-wide options in tabs (low-stock alerts, cashier shifts, shop opening hours, how long activity is kept)
- **Activity log**: search and filter by user, date, action or record; see the old and new value of every changed field; history page per record and per user; Excel and PDF export
- **Activity reports**: actions per user, busy hours, cancellations, failed sign-ins, refused pages and activity outside opening hours
- **Recycle bin**: see deleted products, categories, customers and roles, and restore them

### Experience
- **Quick page search** in the top bar (`Ctrl+K`), matching English or Arabic page names
- **Light and dark themes**: follows the device on the first visit, then remembers your choice
- **Responsive layout** with a collapsible sidebar
- **Idle warning** after 2 minutes of inactivity
- **Take over session** when the same account is already signed in elsewhere

---

## Roles & Permissions

Permissions are defined in code (`Dukkan.Data/Security/Permissions.cs`); roles are stored in the database as a chosen set of them. Each user has one role.

### Ready-made roles

| Role | Access |
|------|--------|
| **Administrator** | Everything. Built in: it can't be edited or deleted |
| **Store Manager** | Sales, catalog and all reports. None of the administration pages |
| **Cashier** | POS, create invoices, view and print invoices |

Store Manager and Cashier can be edited, and new roles can be added.

### Permission groups

| Group | Permissions |
|-------|-------------|
| Sales | Dashboard, Cashier (POS), view / close / correct everyone's shifts, create invoices, view / print / export invoices, cancel invoices |
| Catalog | Customers, Products and Categories, each split into *view* and *add / edit / delete* |
| Reports | Overview and each of the seven reports separately |
| Administration | Manage users, manage roles, settings, activity log, recycle bin |

### How it is enforced
- Every controller action declares the permission it needs (`[Permission(...)]`), so typing a URL doesn't bypass anything
- A refused page shows an **Access denied** (403) screen; a refused background request shows a dialog
- The sidebar, top search, dashboard and buttons only show what the role allows
- After sign-in, users land on the first page they are allowed to open
- Role changes apply on the user's next request

### Safety rules
- Users can't change their own role
- At least one active administrator must always remain
- A role that is assigned to users can't be deleted
- Non-administrators can only manage users, roles and permissions within their own permissions, and can only restore a deleted role within them

---

## Database Schema

Eleven tables managed by Entity Framework Core migrations. Every key is a **GUID**, generated in time order (`Dukkan.Data/Helpers/SequentialGuid.cs`) so indexes stay compact.

### Base model

Every business table inherits `BaseModel`:

| Column | Meaning |
|--------|---------|
| Id | GUID primary key |
| CreatedOn, CreatedBy | When and by whom it was added |
| ModifiedOn, ModifiedBy | Last change (empty if never changed) |
| DeletedOn, DeletedBy, IsDeleted | Soft delete |

The columns are filled automatically when changes are saved. Times are stored in UTC and shown in Egypt time (`InvoiceDate` is stored as Egypt time). The `...By` columns hold a user id without a foreign key.

### Tables

| Table | Own columns (besides the base model) |
|-------|---------|
| **Users** | Username, PasswordEncrypted (holds a PBKDF2 hash), FullName, Email, IsActive, RoleId |
| **Roles** | NameEn, NameAr, Description, IsSystem |
| **RolePermissions** | RoleId, Permission |
| **Categories** | NameEn, NameAr, Description |
| **Products** | NameEn, NameAr, Barcode, CategoryId, Price, CostPrice, StockQuantity, Description, RowVersion |
| **Customers** | FullName, Phone, Email, Address |
| **Invoices** | InvoiceNumber (unique), CustomerId, InvoiceDate, SubTotal, InvoiceDiscountPct, InvoiceDiscountAmt, TotalAmount, AmountPaid (cashier sales; empty when not recorded), PaymentMethod (Cash or Card; empty when not recorded), ShiftId, Notes, Status |
| **InvoiceItems** | InvoiceId, ProductId, ProductName, UnitPrice, UnitCost, Quantity, DiscountPct, DiscountAmt, LineTotal |
| **Shifts** | ShiftNumber (unique), UserId (one open shift at a time), OpeningCash, ClosedOn, ClosedBy, ExpectedCash, CountedCash, ClosingNote, CorrectionNote |
| **CashMovements** | ShiftId, Type (In, Out or Refund), Amount, Reason, InvoiceId (of a refund) |
| **AppSettings** | Key, Value |

Two tables don't use the base model:

| Table | Columns |
|-------|---------|
| **ConcurrentSessions** | Id, UserId, SessionToken, LoginTime, LastActivity, DeviceInfo |
| **AuditLogs** | Id, OccurredOn, RequestId, UserId, UserName, Action, EntityType, EntityId, ParentType, ParentId, Label, Changes, IpAddress, Browser, Url |

### Relationships

```mermaid
erDiagram
    Roles ||--o{ Users : "has"
    Roles ||--o{ RolePermissions : "allows"
    Users ||--o{ ConcurrentSessions : "signs in"
    Categories ||--o{ Products : "groups"
    Customers ||--o{ Invoices : "buys"
    Invoices ||--|{ InvoiceItems : "contains"
    Products ||--o{ InvoiceItems : "sold as"
    Users ||--o{ Shifts : "opens"
    Shifts ||--o{ Invoices : "sells"
    Shifts ||--o{ CashMovements : "records"
    Invoices ||--o{ CashMovements : "given back"
    AppSettings {
        string Key
        string Value
    }
    AuditLogs {
        guid UserId
        string Action
        string EntityType
        guid EntityId
        string Changes
    }
```

- No business relationship cascades, because those rows are never removed; only sign-in sessions are deleted
- Unique values (username, customer phone, product barcode, category and role names, setting keys) are checked among records that aren't deleted, so a deleted customer's phone number can be used again

---

## Project Structure

**Controllers stay thin** (read the request, call a service, return a view / JSON / file) and **application logic lives in services**.

Three projects, each using only the ones below it: **Web → Services → Data**.

```
Dukkan.Web/                 The website
├── Controllers/            AppController (base), Auth, Home, Pos, Shifts, Invoices, Products,
│                           Categories, Customers, Reports, Users, Roles, Settings,
│                           Activity, RecycleBin
├── Program.cs              Start-up: settings, services and the order requests pass through
├── Infrastructure/         Sign-in wall, how forms are read, error page, background work
├── Filters/                CustomAuthorize (login + session), Permission (role rules)
├── Helpers/, Security/     Auth cookie, UI markup, "access denied" replies
├── Models/                 View data that only the pages use
├── Views/                  One folder per controller, plus shared layout and partials
└── wwwroot/                Public files: design tokens, stylesheets, illustrations, scripts

Dukkan.Services/            The shop's rules
├── (root)                  Session, User, Role, Category, Customer, Product, Invoice,
│                           Shift, Dashboard, Report, Settings, Activity, RecycleBin
├── Common/                 ServiceResult, PagedResult
├── Models/                 What the services take and return (incl. TableReport, shared by reports, Excel and PDF)
├── Auditing/, Security/    The activity log's texts and summaries; what a user may do
├── Helpers/                Language, Excel export
└── Resources/              Labels.resx, Labels.ar.resx

Dukkan.Data/                The database
├── AppDbContext, ModelStamper
├── StartingData            Roles, admin user and demo catalogue for an empty database
├── AppHost                 What the website hands over: connection string, current request
├── Entities/               Entity classes and BaseModel (id, who / when stamps, soft delete)
├── Auditing/               Recording of every change, and deleting old activity
├── Security/               Permissions (the list), CurrentUser, password hashing
├── Helpers/                Sequential GUIDs, Egypt time
└── Migrations/             EF Core migrations

tests/
└── Dukkan.Tests/           Tests of the running app and of its rules (xUnit, Playwright)

.github/workflows/          Runs the tests on every push
```

---

## Security Implementation

### Password hashing
Passwords are hashed with **PBKDF2 (HMAC-SHA256, 100,000 iterations, 16-byte random salt per user)** and compared in constant time. The stored value is `PBKDF2$iterations$salt$hash`.

Accounts created before this change hold an older reversible value. They keep working and are re-saved as PBKDF2 hashes at their first login; `EncryptionHelper` and the `EncryptionKey` setting exist only for that upgrade.

### Sessions
- Cookie authentication; the encrypted cookie carries a random session token
- Every request checks that token against `ConcurrentSessions`
- Signing in while already signed in elsewhere offers a confirmed **take over**, which signs the other browser out
- Sessions are removed on logout, expiry (3 hours) and user deactivation

### Authorization
Role permissions are loaded on each request and checked on the server. See [Roles & Permissions](#roles--permissions).

### Audit trail
- Records every create, edit, delete and restore (with old → new values), sales and cancellations, setting changes, sign-ins and failed sign-ins, refused pages, exports and printing
- Each entry keeps the user, time, IP address and browser; opening pages is not recorded
- Entries are never edited, and password hashes are never written to the log
- An optional limit in Settings deletes activity older than 3 to 120 months (off by default). The first action recorded each day starts the clean-up in the background, small batches at a time, and the clean-up itself is recorded

### Anti-CSRF
Forms and data-changing requests validate an anti-forgery token (the idle keep-alive ping is the exception).

### Data integrity
The audit entry is saved in the same transaction as the change it describes, so neither exists without the other. A row version on products prevents two sales from overselling the same stock, invoice numbers are unique with automatic retry, and stock is deducted and restored inside database transactions.

---

## Design, Themes & Languages

- **"Dukkan" design system** inspired by the shop counter: receipt paper, price-tag stock chips and a signage-yellow accent, with all colors and sizes defined as CSS variables
- **Light and dark themes**; printed invoices and PDF pages are always light
- **Arabic and English** with a mirrored right-to-left layout; the choice is stored in a cookie
- **Responsive**: the sidebar collapses to icons on desktop and slides over on smaller screens; the POS stacks vertically on phones

---

## Business Logic

### Invoice calculation
```
LineTotal          = (UnitPrice × Quantity) × (1 − LineDiscountPct / 100)
SubTotal           = Σ LineTotal
InvoiceDiscountAmt = SubTotal × InvoiceDiscountPct / 100
TotalAmount        = SubTotal − InvoiceDiscountAmt
Change             = AmountPaid − TotalAmount   (calculated, not stored)
```
Each discount is rounded to two decimals, so the printed amounts always add up to the total. Totals are previewed in the browser and calculated again on the server when saving.

### Snapshots
Product name, unit price and unit cost are copied into each invoice line, so history and profit reports don't change when a product is edited later.

### Barcode scanners
Made for USB and Bluetooth scanners in **keyboard mode** (the usual factory setting): no driver and nothing to set up in the app. The scanner must send Enter or Tab after the code, which is also the usual setting; its manual has a code to scan for it. The app tells a scan from typing by its speed, so it works wherever the cursor is, and also with an Arabic keyboard layout. So far it was tested with simulated scans only, not with a real device.

### Barcode labels
Bought products keep their own bars (EAN-13, EAN-8, or 12 digits as EAN-13 with a zero in front); any other code is printed as Code 128. Bars are never thinner than 0.25 mm: a code that doesn't fit the chosen label gives a message instead of a label that can't be read. On label printers (203 dpi) every bar is a whole number of printer dots.

Print at **100% scale** and without margins, and try one sheet on plain paper first: hold it against the stickers, and move the printing by a few millimetres on the page if it is off. The sheets are 21 (63.5 × 38.1 mm), 24 (70 × 37 mm), 40 (52.5 × 29.7 mm) and 65 (38.1 × 21.2 mm) to a page; the rolls 60 × 40, 50 × 30, 50 × 25 and 40 × 30 mm. The tests read every design on every paper back with a barcode library; no real printer or scanner was used so far.

### Stock
Saving an invoice validates every line against available stock and deducts it in one transaction. Cancelling an invoice returns the stock. Only confirmed invoices count as sales in reports.

### Deleting and restoring records

Business records are never removed from the database: a deleted record is hidden everywhere except in old invoices, reports and the recycle bin.

| Record | Deleting | Restoring is refused when |
|--------|------|------|
| Category | Blocked while it has products | another category has the same English name |
| Product | Always allowed | its category is deleted, or already has a product with the same English name; or another product has its barcode |
| Customer | Always allowed | another customer uses the same phone number |
| Role | Blocked while assigned to users | another role has the same name, or it holds permissions you don't have |
| Invoice | Never deleted, only cancelled | |
| User | Never deleted, only deactivated | |

---

## Local Setup

### Prerequisites
- Windows, and Visual Studio 2026 with the ASP.NET and web development workload
- .NET 10 SDK
- SQL Server (any edition: Express, Developer or LocalDB)

### Steps

1. **Clone the repository**
   ```
   git clone https://github.com/mahmoud-abdelsabour/SalesApp.git
   ```

2. **Open the solution**: `Dukkan.sln`

3. **Check the connection string** in `Dukkan.Web/appsettings.json`:
   ```json
   "DefaultConnection": "Data Source=.;Initial Catalog=DukkanDB;Integrated Security=True;MultipleActiveResultSets=True;TrustServerCertificate=True"
   ```
   `.` is the default SQL Server instance on this machine; use `.\SQLEXPRESS` for Express or `(localdb)\MSSQLLocalDB` for LocalDB. `TrustServerCertificate=True` is needed because a local SQL Server has no certificate that Windows trusts.

4. **Create the database** from the Package Manager Console, with `Dukkan.Web` as the startup project and `Dukkan.Data` as the console's default project:
   ```
   Update-Database
   ```
   This creates the schema, the admin user, the three ready-made roles and a small demo catalogue.

   A database made before the app moved to Entity Framework Core (it has a `__MigrationHistory` table) already has these tables. Run this once before `Update-Database`; it only notes the first migration as applied:
   ```
   powershell -ExecutionPolicy Bypass -File tools\mark-baseline.ps1
   ```

5. **Run** with `F5`

6. **Sign in** with `admin` / `Admin@123`, then change the password from the user menu

---

## Tests

Over 600 automated tests run on temporary databases. Most use the app from the outside: every page, report and export in both languages, sales and stock, cashier shifts, permissions, sign-in, the activity log, and the main screens in a real browser. The rest check the business rules directly: amounts and rounding, profit, periods, opening hours and how long activity is kept.

```
cd tests
dotnet test --project Dukkan.Tests
```

GitHub runs them on every push to `main` and on every pull request. See [tests/README.md](tests/README.md).

---

## Deployment

The app needs a Windows server with the **ASP.NET Core 10** hosting bundle (made for **SmarterASP.NET**).

1. Publish `Dukkan.Web` in the **Release** configuration and upload the files to the site folder over FTP
2. On the server, put its own settings in `appsettings.Production.json`, next to `appsettings.json` (this file is never in Git):
   ```json
   {
     "ConnectionStrings": { "DefaultConnection": "..." },
     "KeysFolder": "keys"
   }
   ```
   `KeysFolder` keeps the keys that protect the login cookie. Without it, some hosts lose them and everyone is signed out whenever the site restarts.
3. Apply any new migrations to the production database (generate a script with `Script-Migration -Idempotent`). For a new, empty database use `Update-Database -Connection "..."` instead, which also adds the admin user and the roles; a script doesn't

If the server's certificate isn't trusted, its connection string also needs `TrustServerCertificate=True`. A production database made before the move to Entity Framework Core needs `tools\mark-baseline.ps1 -ConnectionString "..."` once, before its first script; otherwise the script tries to create tables that are already there.

A database from the app's first versions may still hold passwords in the old format. It also needs the `EncryptionKey` setting it was created with, until those users have signed in once.

---

## Screenshots

**Login**

![Login](screenshots/01-login.png)

**Dashboard**

![Dashboard](screenshots/02-dashboard.png)

**Dashboard, dark theme**

![Dashboard, dark theme](screenshots/14-dashboard-dark.png)

**Dashboard in Arabic (right-to-left)**

![Dashboard in Arabic (right-to-left)](screenshots/03-dashboard-arabic.png)

**Cashier (POS)**

![Cashier (POS)](screenshots/15-pos.png)

**Create invoice**

![Create invoice](screenshots/04-create-invoice.png)

**Invoice details**

![Invoice details](screenshots/05-invoice-details.png)

**Products**

![Products](screenshots/06-products.png)

**Reports overview**

![Reports overview](screenshots/09-reports.png)

**Activity log**

![Activity log](screenshots/10-activity-log.png)

**Activity reports**

![Activity reports](screenshots/11-activity-reports.png)

**Recycle bin**

![Recycle bin](screenshots/12-recycle-bin.png)

**Role permissions**

![Role permissions](screenshots/13-role-permissions.png)

**Idle warning**

![Idle warning](screenshots/08-idle-warning.png)

**Mobile view (Arabic)**

![Mobile view (Arabic)](screenshots/07-mobile.png)

---

## License

This project was developed and published by Mahmoud Ahmed
