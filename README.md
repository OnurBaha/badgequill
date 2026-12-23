<div align="center">

<img src="docs/assets/banner.png" alt="BadgeQuill — Multi-Tenant Verifiable Document Automation & Cryptographic QR Credential Platform" width="100%" />

<br />
<br />

[![CI](https://github.com/OnurBaha/badgequill/actions/workflows/ci.yml/badge.svg)](https://github.com/OnurBaha/badgequill/actions/workflows/ci.yml)
![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet&logoColor=white)
![PostgreSQL 16](https://img.shields.io/badge/PostgreSQL-16-4169E1?logo=postgresql&logoColor=white)
![React 19](https://img.shields.io/badge/React-19-149ECA?logo=react&logoColor=white)
![TypeScript](https://img.shields.io/badge/TypeScript-Strict-3178C6?logo=typescript&logoColor=white)
![Tailwind CSS v4](https://img.shields.io/badge/Tailwind_CSS-v4-06B6D4?logo=tailwindcss&logoColor=white)
![Tests](https://img.shields.io/badge/xUnit-85%20Passing-10B981)

**Multi-tenant verifiable document automation, expiry/renewal tracking, and dual-signed cryptographic QR credentials.**
<br />
Built with **.NET 10 Clean Architecture**, **PostgreSQL 16**, and **React 19 + TypeScript** by **KalibreWorks** (`Onur Baha`).

[Product Tour](#product-tour) · [Architecture](#system-architecture) · [Security & Engineering](#engineering--security-highlights) · [Quickstart](#local-development) · [White-Label Deploy](docs/WHITE_LABEL_DEPLOYMENT.md)

</div>

---

## Why BadgeQuill?

Organizations still issue certificates, safety compliance records, dealer authorizations, and calibration sheets manually in Word/Canva and track expirations in fragile spreadsheets. **BadgeQuill** replaces that workflow with a single auditable issuance, cryptographic verification, and renewal engine across four B2B verticals:

| Vertical | Real-World Workflow |
| --- | --- |
| **Certificates & Academies** | Bootcamp, training, and course credentials with 1-click LinkedIn sharing, PDF/PNG downloads, and recipient wallets (`/wallet`, `/u/:slug`). |
| **HR & OHS (İSG) Compliance** | Periodic workplace safety and compliance documents with automated `30/7/1`-day expiry alerts and linked renewal chains. |
| **Official Authorizations** | Authorized dealer, service center, and partner accreditations with live embeddable SVG/JS website trust badges and searchable public directories (`/directory/:orgSlug`). |
| **Warranty & Calibration** | Serial-numbered equipment calibration and inspection sheets with historical archive import and 500-code bulk verification (`/bulk-verify`). |

---

## Product Tour

### Flagship Public Verification (`/verify/:code`) — Light & Obsidian Dark

Every issued document gets a public verification page with live cryptographic integrity checks (`SHA-256`, `HMAC-SHA256`, `Ed25519`, `StatusSignature`), issuer trust tier seal, W3C Verifiable Credential `proof.json` export, live embeddable badge modal, and suspicious document reporting.

<table>
  <tr>
    <td width="50%">
      <img src="docs/assets/screenshots/verify-light.png" alt="BadgeQuill Public Verification Page — Light Theme" />
      <p align="center"><sub><b>Light Mode</b> — Live QuestPDF PNG preview, KYB trust seal, PDF/PNG export & LinkedIn action bar</sub></p>
    </td>
    <td width="50%">
      <img src="docs/assets/screenshots/verify-dark.png" alt="BadgeQuill Public Verification Page — Obsidian Dark Theme" />
      <p align="center"><sub><b>Obsidian Dark Mode</b> — High-contrast hairline surface with live verification telemetry</sub></p>
    </td>
  </tr>
</table>

### Organization Analytics Dashboard (`/dashboard`)

Real-time lifecycle KPIs, 30-day **Human Scans vs Bot/Crawler Traffic** telemetry (`Recharts`), category breakdown, expiring-soon alerts with **1-click renewal**, and live audit trail.

<img src="docs/assets/screenshots/dashboard.png" alt="BadgeQuill Organization Analytics Dashboard" width="100%" />

### Visual Template Gallery (10 Curated Presets) & Interactive A4 Studio

Browse **10 ready-to-use vector-ornamented presets** (light & dark finishes including *Royal Prestige & Gold Foil*, *Swiss Editorial & Emerald*, *Sovereign Obsidian & Platinum*, *Official Security Guilloché*, *Executive Compliance Letterhead*, *Emerald Accreditation*, *Burgundy Honor*, *ISO Precision Calibration*, *Midnight Cyber*, and *Minimal Atelier*) with live 1:1 A4 miniature previews, instant accent color customization, bilingual `TR + EN` layouts, custom drag-and-drop overlays, and immutable template versioning.

<table>
  <tr>
    <td width="50%">
      <img src="docs/assets/screenshots/templates-gallery.png" alt="BadgeQuill Visual Template Gallery" />
      <p align="center"><sub><b>Visual Template Gallery (`/templates`)</b> — Live A4 miniatures for saved templates & 10 ready-made luxury presets</sub></p>
    </td>
    <td width="50%">
      <img src="docs/assets/screenshots/template-studio.png" alt="BadgeQuill Interactive A4 Template Studio" />
      <p align="center"><sub><b>Template Studio</b> — Live 1:1 A4 canvas, 10-preset visual switcher, accent swatches, bilingual TR+EN & live QuestPDF test</sub></p>
    </td>
  </tr>
</table>

### Document Lifecycle, Maker-Checker Approvals & Bulk CSV

Manage filterable document lifecycles, Maker-Checker approval queues, revocations, linked renewal chains, async `CsvHelper` bulk batches with ZIP exports, and historical archive imports.

<img src="docs/assets/screenshots/documents.png" alt="BadgeQuill Documents, Maker-Checker Approvals & Bulk CSV" width="100%" />

### Public Verification Portal & Searchable Authorized Directory

Zero-friction QR camera scanning and instant code verification on the landing page, plus searchable public registries for organizations that enable `/directory/:orgSlug`.

<table>
  <tr>
    <td width="50%">
      <img src="docs/assets/screenshots/landing.png" alt="BadgeQuill Public Landing & QR Scanner" />
      <p align="center"><sub><b>Public Landing (`/`)</b> — Instant code lookup, camera QR scanner, Recipient Wallet & HR Bulk Verify entry</sub></p>
    </td>
    <td width="50%">
      <img src="docs/assets/screenshots/directory.png" alt="BadgeQuill Public Authorized Dealer Directory" />
      <p align="center"><sub><b>Authorized Directory (`/directory/:orgSlug`)</b> — Searchable live registry of active, non-expired partner authorizations</sub></p>
    </td>
  </tr>
</table>

---

## System Architecture

```mermaid
flowchart LR
    subgraph Client["React 19 + TypeScript + Tailwind v4"]
        PublicUI["Public Portal: Landing · QR Scanner · /verify/:code · /wallet · /u/:slug · /directory · /bulk-verify"]
        WorkspaceUI["Workspace Console: Dashboard · Template Studio · Documents · Trust Center · Integrations · Admin KYB"]
    end

    subgraph API[".NET 10 Clean Architecture WebAPI"]
        Auth["JWT Bearer + Refresh Rotation + Wallet OTP JWT + X-Api-Key + Sliding Rate Limiter"]
        App["CQRS MediatR + FluentValidation + RBAC Authorization Pipeline"]
        Crypto["Canonical JSON + SHA-256 + HMAC-SHA256 + Ed25519 + StatusSignature + W3C VC"]
        Render["QuestPDF + QRCoder (PDF & 150 DPI PNG · Bilingual TR+EN)"]
        Workers["Background Workers: Async CSV Batch · 30/7/1d Expiry Reminders · SSRF-Safe Webhook Outbox"]
    end

    subgraph Data["Persistence & Private Storage"]
        PG[("PostgreSQL 16 (18 Tables · UUIDv7 · Named Filters · Composite Tenant FKs · xmin · pg_trgm · jsonb)")]
        FS[("Private Storage Outside wwwroot (KYB Docs, Logos, Signatures, Batch CSVs)")]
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

---

## Engineering & Security Highlights

| Layer | Implementation Details |
| --- | --- |
| **3-Layer Multi-Tenancy** | Fail-closed EF Core 10 **Named Global Query Filters** (`Tenant`, `SoftDelete`), JWT/API-key derived `ITenantContext`, and PostgreSQL composite tenant FKs `("OrganizationId", "TargetId")` with uniform `ON DELETE RESTRICT`. |
| **PostgreSQL 16 Craft** | `UUIDv7` primary keys (`Guid.CreateVersion7()`), `AsNoTracking()` read projections, PostgreSQL native `xmin` optimistic concurrency tokens, `pg_trgm` GIN substring search indexes, partial unique/expiry/outbox indexes, and immutable `DocumentTemplateVersions` snapshots. |
| **Dual Cryptographic Signing** | Deterministic canonical JSON (sorted keys, Unicode NFC, microsecond-truncated UTC timestamps) signed with `SHA-256` + `HMAC-SHA256` + per-organization asymmetric **`Ed25519`** (`BouncyCastle.Cryptography`) + **`StatusSignature`** covering revocation/lifecycle tampering. Exports W3C Verifiable Credential `proof.json` and RFC 8037 `.well-known/jwks.json`. |
| **2-Layer Institutional Trust** | **Tier 1:** Automated DNS TXT lookup (`DnsClient`) + domain-matched corporate email OTP (free webmail blocklist, 5-attempt lockout). **Tier 2:** Turkish 10-digit VKN modulus-10 checksum + magic-byte-validated private KYB review by Platform SuperAdmin. |
| **Rendering & Async Workers** | `QuestPDF` (`LicenseType.Community`) + `QRCoder` (`PngByteQRCode` in `using` blocks) rendering **10 curated SVG-ornamented institutional presets** (light & dark finishes, scalloped Ed25519 seals, guilloché waves, architectural spines), bilingual `TR + EN` layouts, and percentage-coordinate custom overlays to single-page A4 PDF & `150 DPI` PNG with live watermarks (`REVOKED`, `EXPIRED`, `PREVIEW`). `Channel`-backed `CsvHelper` batch processor with ZIP export + deduplicated `30/7/1`-day reminders. |
| **Security & Integrations** | `PBKDF2-HMAC-SHA512` (210k iterations), refresh token family reuse detection, AES-256-GCM at-rest encryption for Ed25519 private keys & webhook secrets, strict SSRF URL/DNS guard (blocks loopback, RFC 1918, CGNAT, IMDS `169.254.0.0/16`, redirects), exponential webhook retry outbox, scoped `X-Api-Key` endpoints, fraud anomaly alerts, and `.NET 10` sliding-window rate limiting. |
| **Frontend Craft** | Strict TypeScript (zero `any`), Light & Obsidian Dark themes (`#ffffff` / `#0b0d12`), **100% bilingual `TR / EN` i18n (619 verified keys)**, route-level lazy splitting, camera QR scanner (`jsQR`), 1:1 A4 Visual Template Gallery & drag-and-drop Template Studio, Recharts analytics, and zero `npm audit` vulnerabilities. |

---

## Technical Reference

<details>
<summary><b>Solution Structure (7 .NET 10 Projects + React 19 Frontend)</b></summary>

```text
src/
 ├── BadgeQuill.Core            # Cross-cutting abstractions, PBKDF2-SHA512, microsecond UTC & Unicode NFC helpers
 ├── BadgeQuill.Domain          # Pure domain entities (18 tables), enums, BrandDefaults (zero external refs)
 ├── BadgeQuill.Application     # CQRS MediatR handlers, FluentValidation validators, RBAC behavior, DTOs
 ├── BadgeQuill.Persistence     # EF Core 10 DbContext, Named Global Query Filters, Fluent API, migrations, seeder
 ├── BadgeQuill.Infrastructure  # Ed25519/AES-GCM/HMAC crypto, QuestPDF/QRCoder, DNS TXT, SSRF guard, workers
 └── BadgeQuill.WebAPI          # REST controllers, JWT/Wallet/X-Api-Key auth, RFC 7807 middleware, rate limiting, Dockerfile
tests/
 └── BadgeQuill.Tests           # xUnit suite (85 tests: schema, tenancy, crypto tamper, 10-preset PDF/PNG, wallet, directory, bulk verify, fraud, historical, SSRF)
frontend/                       # React 19, strict TypeScript, Vite, Tailwind v4, Radix UI, TanStack Query, Recharts, TR/EN i18n
docs/
 ├── WHITE_LABEL_DEPLOYMENT.md  # Production Docker Compose & KalibreWorks white-label deployment guide
 └── assets/                    # Hero banner, 1280×640 GitHub social preview, and 2x Retina screenshots
```

</details>

<details>
<summary><b>Complete REST API Surface</b></summary>

- **Auth (`/api/auth`):** `POST /register`, `/login`, `/refresh`, `/logout`, `GET /me`, `POST /verify-corporate-email/send-otp`, `/confirm`
- **Organization & Trust (`/api/organization`):** `GET /`, `PUT /profile`, `POST /logo`, `POST /dns-verification/generate`, `/check`, `POST /signing-keys/rotate`, `POST /kyb-request`, `GET /kyb-request/latest`, `GET /kyb-request/{id}/files/{fileType}`, `CRUD /signers`, `CRUD /team`, `GET /fraud-reports`, `POST /fraud-reports/{id}/resolve`, `GET /security-alerts`
- **Templates (`/api/templates`):** `GET /`, `GET /{id}`, `GET /{id}/versions`, `POST /`, `PUT /{id}` (creates immutable version), `DELETE /{id}`, `POST /{id}/background`, `POST /{id}/preview-pdf`
- **Documents, Approvals & Bulk CSV (`/api/documents`):** `GET /`, `GET /{id}`, `POST /`, `POST /import-historical`, `POST /import-historical-csv`, `POST /{id}/approve`, `/reject`, `/revoke`, `/renew`, `GET /{id}/pdf`, `/png`, `POST /batch-csv`, `GET /batches`, `GET /batches/{batchId}`, `/zip`
- **Public Verification, Directory & Bulk Verify (`/api/public`):** `GET /verify/{code}`, `/pdf`, `/png`, `/proof.json`, `POST /verify/bulk` (up to 500 codes), `GET /directory/{orgSlug}`, `POST /fraud-reports`, `GET /badge/{code}.svg`, `/badge/{code}.js`, `GET /organizations/{slug}/.well-known/jwks.json`, `GET /og/verify/{code}`
- **Recipient Wallet (`/api/public/wallet`, `/api/wallet`, `/api/public/u/{slug}`):** Passwordless email OTP sign-in (`POST /request-otp`, `/verify-otp`), cross-organization credential wallet (`GET /me`), opt-in portfolio settings (`PUT /profile`), per-document visibility (`PUT /documents/{id}/visibility`), and shareable public portfolio (`/u/{slug}`)
- **Analytics, Integrations & External API:** `GET /api/analytics/overview`, `CRUD /api/integrations/api-keys`, `CRUD /api/integrations/webhooks`, `POST /webhooks/{id}/test`, `GET /webhooks/{id}/deliveries`, `POST /api/v1/external/documents` (`X-Api-Key`)
- **Platform SuperAdmin (`/api/admin/kyb`):** `GET /requests`, `GET /requests/{id}/files/{fileType}`, `POST /requests/{id}/approve`, `/reject`

</details>

<details>
<summary><b>Seeded Demo Accounts & Sample Verification Codes (Development)</b></summary>

- **Public Verification Examples:**
  - `BQ-2026-K9X4P2M7` — Valid certificate (Officially Verified blue seal, full Ed25519 + HMAC proof)
  - `BQ-2025-H4R8T2V5` — Expired OHS record with renewal chain pointing to `BQ-2026-N7M3Q8W2`
  - `BQ-2026-R3V9X1C4` — Revoked authorization certificate with revocation reason & live watermark
  - `BQ-2026-D4A7M9P3` — Active authorized center listed in `/directory/kalibre-akademi`
  - `BQ-2026-C8L5B2Y6` — Second tenant calibration certificate (Domain Verified emerald seal)
  - `/u/ahmet-celik` — Sample opt-in public Recipient Credential Portfolio
- **Workspace Accounts** (`/login` includes Dev Quick-Fill buttons in development mode):
  - `orgadmin@kalibreakademi.com` / `Demo123!Dev` (`OrgAdmin`)
  - `approver@kalibreakademi.com` / `Demo123!Dev` (`Approver`)
  - `issuer@kalibreakademi.com` / `Demo123!Dev` (`Issuer`)
  - `admin@kalibreworks.com` / `Admin123!Dev` (`PlatformAdmin` — SuperAdmin KYB queue)

</details>

---

## Local Development

**Prerequisites:** [.NET 10 SDK](https://dotnet.microsoft.com/) · [Docker Desktop](https://www.docker.com/products/docker-desktop/) · [Node.js 22+](https://nodejs.org/)

```powershell
# 1. Copy local environment templates (never committed)
Copy-Item .env.example .env
Copy-Item src/BadgeQuill.WebAPI/appsettings.Example.json src/BadgeQuill.WebAPI/appsettings.Development.json
Copy-Item frontend/.env.example frontend/.env

# 2. Start PostgreSQL 16
docker compose up -d --wait

# 3. Run the .NET 10 API (http://localhost:5205 — auto-migrates & seeds in Development)
dotnet run --project src/BadgeQuill.WebAPI --launch-profile http

# 4. Run the React 19 Frontend (http://localhost:5173)
Set-Location frontend; npm install; npm run dev
```

> **Tip:** Replace placeholder secrets in `src/BadgeQuill.WebAPI/appsettings.Development.json` before starting (ensure `Crypto:MasterEncryptionKeyBase64` decodes to 32 bytes).

### Verification Suite (CI Parity)

```powershell
dotnet build BadgeQuill.slnx -c Release
dotnet test BadgeQuill.slnx -c Release --no-build
Set-Location frontend; npm run build; npm audit --audit-level=high
```

---

## Production & White-Label Deployment

BadgeQuill supports zero-code-change white-label deployments via centralized `Brand:*` and `VITE_*` configuration. See **[docs/WHITE_LABEL_DEPLOYMENT.md](docs/WHITE_LABEL_DEPLOYMENT.md)** for full `docker-compose.prod.yml`, AES-256-GCM master key setup, Nginx reverse proxy, and TLS instructions.

---

## Delivered Capabilities

- [x] **v1 Core:** 7-project `.NET 10` Clean Architecture, PostgreSQL 16 schema, PBKDF2-SHA512 + JWT refresh rotation, Ed25519 + HMAC-SHA256 + W3C VC + JWKS, DNS TXT + KYB trust tiers, QuestPDF/QRCoder PDF/PNG engine, Maker-Checker approvals, async CSV/ZIP batches, `30/7/1`-day expiry reminders, `X-Api-Key`, SSRF-safe webhook outbox, React 19 console, Dockerfiles & GitHub Actions CI.
- [x] **v2 Ecosystem:** Passwordless Recipient Credential Wallet (`/wallet`, `/u/:slug`), Public Authorized Directory (`/directory/:orgSlug`), 500-code HR Bulk Verification (`/bulk-verify`), Suspicious Document Reporting & 24h code-guessing anomaly alerts, Historical Archive Importer (single + CSV), and Bilingual (`TR + EN`) QuestPDF templates.

---

<div align="center">
  <sub>© 2026 <b>KalibreWorks</b> (Onur Baha). All rights reserved. Source-available for portfolio review.</sub>
</div>
