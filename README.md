# BadgeQuill

Multi-tenant verifiable document automation, expiry/renewal tracking, and cryptographic QR credential platform built with **.NET 10**, **PostgreSQL 16**, and **React 19 + TypeScript**.

Built by **KalibreWorks** (`Onur Baha`).

---

## Overview

BadgeQuill replaces manual Word/Canva document generation and Excel expiry spreadsheets with an auditable issuance and verification workflow across four B2B verticals:

- **Certificates** — completion, achievement, bootcamp, and training credentials
- **HR & OHS (İSG) Documents** — periodic compliance training, internship, and reference letters
- **Authorizations** — authorized dealer, service center, and accreditation certificates
- **Warranty & Calibration** — serial-numbered product warranty, calibration, and inspection approvals

---

## Architecture

7-project Clean Architecture solution (`net10.0`, `TreatWarningsAsErrors=true`):

```text
src/
 ├── BadgeQuill.Core            # Cross-cutting abstractions, PBKDF2-SHA512, microsecond UTC & Unicode NFC helpers
 ├── BadgeQuill.Domain          # Pure domain entities (13 core tables), enums, BrandDefaults (zero external refs)
 ├── BadgeQuill.Application     # CQRS handlers, validators, DTOs, IApplicationDbContext
 ├── BadgeQuill.Persistence     # EF Core 10 DbContext, Named Global Query Filters, Fluent API, migrations, seeder
 ├── BadgeQuill.Infrastructure  # Time/tenancy services, crypto signing, QuestPDF/QRCoder, DNS, webhooks, workers
 └── BadgeQuill.WebAPI          # REST endpoints, auth/tenant middleware, rate limiting, OpenAPI
tests/
 └── BadgeQuill.Tests           # xUnit schema, security, tenancy, and verification test suite
frontend/                       # React 19, TypeScript (strict), Vite, Tailwind CSS v4, Radix UI, TanStack Query, TR/EN i18n
```

### Database & Security Design (PostgreSQL 16 + EF Core 10)

- **UUIDv7 Primary Keys** (`Guid.CreateVersion7()`) for time-ordered B-tree locality without random UUID page splits.
- **3-Layer Multi-Tenant Isolation:**
  1. Fail-closed EF Core 10 **Named Global Query Filters** (`Tenant` and `SoftDelete` toggled independently via `IgnoreQueryFilters([QueryFilterNames.Tenant])`).
  2. Server-enforced `OrganizationId` derived exclusively from authenticated context.
  3. PostgreSQL **composite tenant foreign keys** (`("OrganizationId", "TargetId")`) with `ON DELETE RESTRICT` across core relations (`DocumentTemplateVersions`, `IssuanceBatches`, `IssuedDocuments`, `WebhookDeliveries`).
- **Immutable Template Versioning:** `DocumentTemplateVersions` freezes template layout JSON and signer snapshots so historical documents stay reproducible forever without duplicating layout blobs per issued document.
- **Optimistic Concurrency:** PostgreSQL native `xmin` system column (`IsRowVersion()`) on mutable workflow tables (`IssuedDocuments`, `IssuanceBatches`, `KybVerificationRequests`, `DocumentTemplates`).
- **PostgreSQL Indexing Strategy:**
  - Soft-delete-aware partial unique indexes (`Users.NormalizedEmail`, `Organizations.Slug`, DNS-verified `Organizations.WebsiteDomain`).
  - Partial expiry index (`WHERE "Status" = 'Issued' AND "ExpiresAtUtc" IS NOT NULL`) for renewal reminder workers.
  - Partial webhook outbox index (`WHERE "Status" IN ('Pending', 'Retrying')`).
  - `pg_trgm` GIN indexes on `RecipientName` and `Title` for fast substring `ILIKE` search.
- **Password & Timestamp Safety:** `PBKDF2-HMAC-SHA512` (210,000 iterations, 32-byte salt, constant-time compare), Unicode NFC normalization, and microsecond-truncated UTC timestamps matching PostgreSQL `timestamptz`.

---

## Local Development

### Prerequisites
- [.NET 10 Runtime / SDK](https://dotnet.microsoft.com/)
- [Docker Desktop](https://www.docker.com/products/docker-desktop/) (PostgreSQL 16)
- [Node.js 22+](https://nodejs.org/) (for the React 19 frontend)

### Setup

1. Copy environment and development settings templates:
   ```powershell
   Copy-Item .env.example .env
   Copy-Item src/BadgeQuill.WebAPI/appsettings.Example.json src/BadgeQuill.WebAPI/appsettings.Development.json
   ```
2. Start PostgreSQL 16:
   ```powershell
   docker compose up -d
   ```
3. Run the API (auto-applies EF Core migrations and seeds demo organizations in Development):
   ```powershell
   dotnet run --project src/BadgeQuill.WebAPI
   ```
4. Verify health endpoint:
   ```text
   GET http://localhost:5205/api/health
   ```
5. Run backend tests:
   ```powershell
   dotnet build BadgeQuill.slnx -c Release
   dotnet test BadgeQuill.slnx -c Release --no-build
   ```
6. Run the frontend (`http://localhost:5173`):
   ```powershell
   Set-Location frontend
   Copy-Item .env.example .env
   npm install
   npm run dev
   ```

---

## Roadmap

- [x] Solution architecture, PostgreSQL 16 relational schema (13 tables), EF Core 10 Named Query Filters, initial migration, seeder & schema tests
- [x] JWT authentication, refresh token rotation with reuse detection, corporate email OTP, RBAC authorization, MediatR validation pipeline & rate limiting
- [x] Dual cryptographic signing (`HMAC-SHA256` + `Ed25519` + W3C Verifiable Credentials), DNS TXT verification, KYB review, public `/verify/{code}` & live embeddable badges
- [x] QuestPDF + QRCoder PDF/PNG rendering, Maker-Checker approvals, async CSV bulk issuance & automated expiry/renewal reminders
- [x] External API keys (`X-Api-Key`), analytics overview, SSRF-safe encrypted webhooks with retry outbox & full backend security tests
- [x] React 19 + TypeScript + Tailwind CSS v4 frontend foundation (TR/EN i18n, Light/Obsidian Dark theme, Auth & AppShell, Camera QR Scanner, Flagship `/verify/:code` & live Dashboard)
- [x] Workspace portals (Interactive drag-and-drop A4 Template Studio, Documents & Maker-Checker Approval Queue, Async CSV Bulk Wizard, Recharts Analytics, Trust Center DNS/OTP/KYB, Integrations Portal, Settings & SuperAdmin KYB UI)

---

© 2026 KalibreWorks. All rights reserved. Source-available for portfolio review.
