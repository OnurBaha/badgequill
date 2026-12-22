# BadgeQuill

[![CI](https://github.com/OnurBaha/badgequill/actions/workflows/ci.yml/badge.svg)](https://github.com/OnurBaha/badgequill/actions/workflows/ci.yml)
![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet&logoColor=white)
![PostgreSQL 16](https://img.shields.io/badge/PostgreSQL-16-4169E1?logo=postgresql&logoColor=white)
![React 19](https://img.shields.io/badge/React-19-149ECA?logo=react&logoColor=white)
![TypeScript](https://img.shields.io/badge/TypeScript-Strict-3178C6?logo=typescript&logoColor=white)
![Tailwind CSS v4](https://img.shields.io/badge/Tailwind_CSS-v4-06B6D4?logo=tailwindcss&logoColor=white)

Multi-tenant verifiable document automation, expiry/renewal lifecycle tracking, and dual-signed cryptographic QR credential platform built with **.NET 10**, **PostgreSQL 16**, and **React 19 + TypeScript**.

Built by **KalibreWorks** (`Onur Baha`).

---

## Overview

BadgeQuill replaces manual Word/Canva document editing and Excel expiry spreadsheets with an auditable, cryptographically verifiable credential lifecycle across four B2B verticals:

- **Certificates** — bootcamp, course completion, training, and achievement credentials
- **HR & OHS (İSG) Compliance** — periodic safety training records, internship letters, and automated `30/7/1`-day renewal chains
- **Official Authorizations** — authorized dealer, service center, and accreditation certificates with live embeddable website trust badges
- **Warranty & Calibration** — serial-numbered equipment calibration and inspection certificates

---

## System Architecture

```mermaid
flowchart LR
    subgraph Client["React 19 + TypeScript + Tailwind v4"]
        PublicUI["Public Landing, QR Scanner & /verify/:code"]
        WorkspaceUI["Workspace Console (Dashboard, Template Studio, Documents, Trust, Integrations, Admin KYB)"]
    end

    subgraph API[".NET 10 Clean Architecture WebAPI"]
        Auth["JWT Bearer + Refresh Rotation + X-Api-Key + Sliding Rate Limiter"]
        App["CQRS MediatR + FluentValidation + RBAC Pipeline"]
        Crypto["Canonical JSON + SHA-256 + HMAC-SHA256 + Ed25519 + W3C VC"]
        Render["QuestPDF + QRCoder (PDF & 150 DPI PNG)"]
        Workers["Background Workers: CSV Batch · Expiry Reminders · SSRF-Safe Webhook Outbox"]
    end

    subgraph Data["Persistence & Storage"]
        PG[("PostgreSQL 16 (UUIDv7 · Named Filters · Composite Tenant FKs · xmin · pg_trgm · jsonb)")]
        FS[("Private Storage (KYB Files, Brand Assets, Batch CSVs)")]
    end

    PublicUI --> Auth
    WorkspaceUI --> Auth
    Auth --> App
    App --> Crypto
    App --> Render
    App --> PG
    App --> FS
    Workers --> PG
    Workers --> FS
```

### Solution Layout

```text
src/
 ├── BadgeQuill.Core            # Cross-cutting abstractions, PBKDF2-SHA512, microsecond UTC & Unicode NFC helpers
 ├── BadgeQuill.Domain          # Pure domain entities (18 tables), enums, BrandDefaults (zero external refs)
 ├── BadgeQuill.Application     # CQRS MediatR handlers, FluentValidation validators, RBAC behavior, DTOs
 ├── BadgeQuill.Persistence     # EF Core 10 DbContext, Named Global Query Filters, Fluent API, migrations, seeder
 ├── BadgeQuill.Infrastructure  # Ed25519/AES-GCM/HMAC crypto, QuestPDF/QRCoder, DNS TXT, SSRF guard, workers
 └── BadgeQuill.WebAPI          # REST controllers, JWT & X-Api-Key auth, RFC 7807 middleware, rate limiting, Dockerfile
tests/
 └── BadgeQuill.Tests           # xUnit suite (73 tests: schema, tenancy, crypto tamper, wallet, directory, bulk verify, fraud, historical, SSRF, PDF/PNG)
frontend/                       # React 19, strict TypeScript, Vite, Tailwind v4, Radix UI, TanStack Query, Recharts, TR/EN i18n
docs/
 └── WHITE_LABEL_DEPLOYMENT.md  # Production Docker Compose & KalibreWorks white-label deployment guide
```

---

## Core Engineering Highlights

| Area | Implementation |
| --- | --- |
| **3-Layer Multi-Tenancy** | Fail-closed EF Core 10 Named Global Query Filters (`Tenant`, `SoftDelete`), JWT/API-key derived `ITenantContext`, and PostgreSQL composite tenant FKs `("OrganizationId", "TargetId")` with `ON DELETE RESTRICT`. |
| **PostgreSQL 16 Craft** | `UUIDv7` primary keys (`Guid.CreateVersion7()`), `AsNoTracking()` read projections, PostgreSQL native `xmin` optimistic concurrency tokens, `pg_trgm` GIN substring search indexes, partial unique/expiry/outbox indexes, and immutable `DocumentTemplateVersions` snapshots. |
| **Dual Cryptographic Signing** | Deterministic canonical JSON (sorted keys, Unicode NFC, microsecond-truncated UTC timestamps) signed with `SHA-256` + `HMAC-SHA256` + per-organization asymmetric `Ed25519` (`BouncyCastle.Cryptography`) + `StatusSignature` covering revocation/lifecycle tamper attempts. Exports W3C Verifiable Credential `proof.json` and RFC 8037 `.well-known/jwks.json`. |
| **2-Layer Institutional Trust** | Tier 1 automated DNS TXT lookup (`DnsClient`) + domain-matched corporate email OTP (free webmail blocklist, 5-attempt lockout); optional Tier 2 Turkish 10-digit VKN modulus-10 checksum + private magic-byte-validated KYB document review by Platform SuperAdmin. |
| **Rendering & Async Automation** | `QuestPDF` (`LicenseType.Community`) + `QRCoder` (`PngByteQRCode` in `using` blocks) rendering 4 built-in styles and percentage-coordinate custom overlays to PDF & `150 DPI` PNG with live watermarks (`REVOKED`, `EXPIRED`, `PREVIEW`). `Channel`-backed `CsvHelper` bulk batch processor with ZIP export + deduplicated `30/7/1`-day expiry reminders. |
| **Security & Integrations** | `PBKDF2-HMAC-SHA512` (210k iterations), refresh token family reuse detection, AES-256-GCM at-rest encryption for Ed25519 private keys & webhook secrets, strict SSRF URL/DNS guard (blocks loopback, RFC 1918, CGNAT, IMDS `169.254.0.0/16`, redirects), exponential webhook retry outbox, `X-Api-Key` scoped endpoints, and `.NET 10` sliding-window rate limiting. |
| **Frontend UX** | Flat, high-contrast Light & Obsidian Dark UI (`#ffffff` / `#0b0d12`, `1px` hairlines, `tabular-nums`), 100% bilingual `TR / EN` i18n (490 verified keys), route-level code splitting, camera QR scanner (`jsQR`), drag-and-drop A4 Template Studio with snap guides, Recharts analytics, and live embeddable verification badges. |

---

## REST API Surface

- **Auth (`/api/auth`):** `POST /register`, `/login`, `/refresh`, `/logout`, `GET /me`, `POST /verify-corporate-email/send-otp`, `/confirm`
- **Organization & Trust (`/api/organization`):** `GET /`, `PUT /profile`, `POST /logo`, `POST /dns-verification/generate`, `/check`, `POST /signing-keys/rotate`, `POST /kyb-request`, `GET /kyb-request/latest`, `GET /kyb-request/{id}/files/{fileType}`, `CRUD /signers`, `CRUD /team`
- **Templates (`/api/templates`):** `GET /`, `GET /{id}`, `GET /{id}/versions`, `POST /`, `PUT /{id}` (creates immutable version), `DELETE /{id}`, `POST /{id}/background`, `POST /{id}/preview-pdf`
- **Documents, Approvals & Bulk CSV (`/api/documents`):** `GET /`, `GET /{id}`, `POST /`, `POST /import-historical`, `POST /import-historical-csv`, `POST /{id}/approve`, `/reject`, `/revoke`, `/renew`, `GET /{id}/pdf`, `/png`, `POST /batch-csv`, `GET /batches`, `GET /batches/{batchId}`, `/zip`
- **Public Verification, Directory & Bulk Verify (`/api/public`):** `GET /verify/{code}`, `/pdf`, `/png`, `/proof.json`, `POST /verify/bulk` (up to 500 codes), `GET /directory/{orgSlug}`, `POST /fraud-reports`, `GET /badge/{code}.svg`, `/badge/{code}.js`, `GET /organizations/{slug}/.well-known/jwks.json`, `GET /og/verify/{code}`
- **Recipient Wallet (`/api/public/wallet`, `/api/wallet`, `/api/public/u/{slug}`):** Passwordless email OTP sign-in (`POST /request-otp`, `/verify-otp`), cross-organization credential wallet (`GET /me`), opt-in portfolio settings (`PUT /profile`), per-document visibility (`PUT /documents/{id}/visibility`), and shareable public portfolio (`/u/{slug}`)
- **Analytics, Integrations & External API:** `GET /api/analytics/overview`, `CRUD /api/integrations/api-keys`, `CRUD /api/integrations/webhooks`, `POST /webhooks/{id}/test`, `GET /webhooks/{id}/deliveries`, `POST /api/v1/external/documents` (`X-Api-Key`)
- **Platform SuperAdmin (`/api/admin/kyb`):** `GET /requests`, `GET /requests/{id}/files/{fileType}`, `POST /requests/{id}/approve`, `/reject`

---

## Local Development

### Prerequisites

- [.NET 10 SDK / Runtime](https://dotnet.microsoft.com/)
- [Docker Desktop](https://www.docker.com/products/docker-desktop/) (PostgreSQL 16)
- [Node.js 22+](https://nodejs.org/)

### Quickstart

1. **Create local environment templates** *(never committed)*:
   ```powershell
   Copy-Item .env.example .env
   Copy-Item src/BadgeQuill.WebAPI/appsettings.Example.json src/BadgeQuill.WebAPI/appsettings.Development.json
   Copy-Item frontend/.env.example frontend/.env
   ```
   Replace placeholder secrets in `src/BadgeQuill.WebAPI/appsettings.Development.json` (ensure `Crypto:MasterEncryptionKeyBase64` decodes to 32 bytes).

2. **Start PostgreSQL 16:**
   ```powershell
   docker compose up -d --wait
   ```

3. **Run the `.NET 10` API** (`http://localhost:5205`, auto-migrates and seeds demo tenants in Development):
   ```powershell
   dotnet run --project src/BadgeQuill.WebAPI --launch-profile http
   ```

4. **Run the React 19 Frontend** (`http://localhost:5173`):
   ```powershell
   Set-Location frontend
   npm install
   npm run dev
   ```

5. **Run Full Verification Suite (CI Parity):**
   ```powershell
   dotnet build BadgeQuill.slnx -c Release
   dotnet test BadgeQuill.slnx -c Release --no-build
   Set-Location frontend; npm run build; npm audit --audit-level=high
   ```

### Seeded Development Accounts & Verification Codes

- **Public Verification Examples:**
  - `BQ-2026-K9X4P2M7` — Valid certificate (Officially Verified blue seal, full Ed25519 + HMAC proof)
  - `BQ-2025-H4R8T2V5` — Expired OHS record with renewal chain pointing to `BQ-2026-N7M3Q8W2`
  - `BQ-2026-R3V9X1C4` — Revoked authorization certificate with revocation reason & live watermark
  - `BQ-2026-C8L5B2Y6` — Second tenant calibration certificate (Domain Verified emerald seal)
- **Seed Workspace Users** (`/login` includes Dev Quick-Fill buttons in development mode):
  - `orgadmin@kalibreakademi.com` / `Demo123!Dev` (`OrgAdmin`)
  - `approver@kalibreakademi.com` / `Demo123!Dev` (`Approver`)
  - `issuer@kalibreakademi.com` / `Demo123!Dev` (`Issuer`)
  - `admin@kalibreworks.com` / `Admin123!Dev` (`PlatformAdmin` — SuperAdmin KYB queue)

---

## Production & White-Label Deployment

See [docs/WHITE_LABEL_DEPLOYMENT.md](docs/WHITE_LABEL_DEPLOYMENT.md) for full instructions on running `docker-compose.prod.yml`, configuring white-label branding variables, managing AES-256-GCM master keys, and setting up TLS + Open Graph crawler routing.

---

## Roadmap

### v1 Core (Complete)
- [x] 7-project `.NET 10` Clean Architecture & PostgreSQL 16 relational schema (15 tables, UUIDv7, Named Query Filters, composite tenant FKs, `pg_trgm`, `xmin`)
- [x] PBKDF2-SHA512 auth, JWT Bearer + refresh rotation reuse detection, corporate email OTP, RBAC & sliding-window rate limiting
- [x] Dual cryptographic signing (`SHA-256` + `HMAC-SHA256` + `Ed25519` + `StatusSignature`), W3C VC `proof.json`, JWKS, DNS TXT, KYB review & live embeddable SVG/JS badges
- [x] QuestPDF + QRCoder PDF/PNG rendering, Maker-Checker approvals, renewal chains, async CSV/ZIP batches & expiry reminders
- [x] Scoped `X-Api-Key` external API, analytics overview & SSRF-safe encrypted webhooks with retry outbox
- [x] React 19 + TypeScript + Tailwind v4 frontend (TR/EN i18n, Light/Obsidian Dark, Camera QR Scanner, Flagship `/verify/:code`, Drag-and-Drop Template Studio, Documents & Bulk CSV Wizard, Recharts Dashboard, Trust Center, Integrations, Settings & SuperAdmin KYB UI)
- [x] Multi-stage Dockerfiles, production Compose, GitHub Actions CI, Dependabot & white-label deployment guide

### v2 Ecosystem & Verifier Power Tools (Complete)
- [x] Passwordless Recipient Credential Wallet (`/wallet`, `/u/:slug` — email OTP, cross-org credential aggregation, per-document visibility & opt-in public portfolio)
- [x] Public Authorized Dealer / Service Directory (`/directory/:orgSlug` — searchable live registry of active, non-expired authorizations)
- [x] HR Bulk Verification (`/bulk-verify` — up to 500 codes in one batched query + CSV export), Suspicious Document Reporting (`FraudReports`) & 24h code-guessing anomaly alerts
- [x] Historical Archive Importer (single + bulk CSV preserving past issue dates inside Ed25519 + HMAC signatures) & Bilingual (`TR + EN`) QuestPDF templates

---

© 2026 KalibreWorks. All rights reserved. Source-available for portfolio review.
