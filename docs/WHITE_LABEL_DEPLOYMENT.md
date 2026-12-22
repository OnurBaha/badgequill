# White-Label & Production Deployment Guide

BadgeQuill centralizes all brand strings (`BrandName`, `CodePrefix`, `VerifyBaseUrl`, `DnsTxtPrefix`, `StudioName`) in configuration so **KalibreWorks** can deploy isolated, custom-branded client instances from the same codebase without modifying source files.

---

## 1. Prerequisites

- Linux server (Ubuntu 24.04 LTS or similar) with Docker Engine + Docker Compose v2
- Public domain with TLS termination (Caddy, Nginx, Traefik, or Cloudflare Proxy)
- Outbound HTTPS + DNS access (required for live DNS TXT checks and webhook delivery)

---

## 2. Generate Production Secrets

Copy `.env.prod.example` to `.env.prod` (never commit `.env.prod` to Git):

```bash
cp .env.prod.example .env.prod
```

Generate cryptographically strong secrets:

```bash
# Database password
openssl rand -base64 32

# JWT signing key (>= 32 bytes)
openssl rand -base64 48

# Server IP & OTP HMAC pepper (>= 32 bytes)
openssl rand -base64 48

# Document HMAC-SHA256 signing key (>= 32 bytes)
openssl rand -base64 48

# AES-256-GCM Master Encryption Key (MUST decode to EXACTLY 32 bytes!)
openssl rand -base64 32
```

> **Important:** `MASTER_ENCRYPTION_KEY_BASE64` encrypts organization Ed25519 private keys and outbound webhook signing secrets at rest (AES-256-GCM with per-purpose AAD). Back up this key in a secure vault — losing it renders existing encrypted keys unreadable.

---

## 3. Configure White-Label Identity

Edit the brand variables in `.env.prod`:

```env
FRONTEND_ORIGIN=https://verify.clientdomain.com
VERIFY_BASE_URL=https://verify.clientdomain.com/verify

BRAND_NAME=ClientVerify
CODE_PREFIX=CV
DNS_TXT_PREFIX=clientverify-dns
STUDIO_NAME=KalibreWorks
SUPPORT_EMAIL=support@clientdomain.com
```

These values propagate automatically to:
- Backend verification code generation (`CV-2026-XXXXXXXX`), PDF/PNG metadata, live embeddable badges, W3C Verifiable Credential issuer metadata, and DNS TXT checks.
- Frontend React bundle (`src/config/brand.ts`) at Docker build time via Vite `ARG`s.

---

## 4. Launch Full Stack (`docker-compose.prod.yml`)

Build and start PostgreSQL 16, `.NET 10` WebAPI, and the Nginx frontend container:

```bash
docker compose -f docker-compose.prod.yml --env-file .env.prod up -d --build
```

Apply EF Core migrations to PostgreSQL (recommended via an idempotent SQL migration script generated from CI or a one-shot migration step):

```bash
dotnet ef migrations script --idempotent \
  --project src/BadgeQuill.Persistence \
  --startup-project src/BadgeQuill.WebAPI \
  --output migration.sql

docker compose -f docker-compose.prod.yml exec -T postgres \
  psql -U "$POSTGRES_USER" -d "$POSTGRES_DB" < migration.sql
```

Verify container health:

```bash
docker compose -f docker-compose.prod.yml ps
curl -fsS http://localhost:8080/api/health
```

---

## 5. Reverse Proxy, TLS & Open Graph Link Previews

Place `web` (`localhost:8080`) behind a TLS-terminating reverse proxy (e.g., Caddy or Nginx):

1. Forward `X-Forwarded-For` and `X-Forwarded-Proto` headers so `.NET 10` sliding-window rate limiting partitions accurately by client IP.
2. *(Optional)* Route social media crawler user-agents (`LinkedInBot`, `WhatsApp`, `Twitterbot`, `facebookexternalhit`, `Slackbot`) hitting `/verify/{code}` to `/api/public/og/verify/{code}` so shared verification links render dynamic Open Graph cards with the live credential PNG thumbnail without inflating human verification counts.

---

## 6. Operational & Backup Checklist

- [ ] **PostgreSQL Backups:** Schedule daily `pg_dump` snapshots of `badgequill_prod_pgdata`.
- [ ] **Private Storage Backups:** Replicate `/app/storage` (`badgequill_prod_storage`), which stores private KYB tax certificates and visual brand assets outside `wwwroot`.
- [ ] **Secret Hygiene:** Ensure `ASPNETCORE_ENVIRONMENT=Production` and `Database__AutoMigrateAndSeed=false` (default in production).
- [ ] **Webhook HTTPS Enforcement:** Keep `Webhooks__AllowInsecureHttp=false` so SSRF validation enforces HTTPS and blocks loopback, RFC 1918 private networks, CGNAT, and cloud metadata IPs (`169.254.169.254`).
- [ ] **Key Rotation:** Organizations can rotate their Ed25519 key pair from **Trust Center** at any time; public keys remain published at `/api/public/organizations/{slug}/.well-known/jwks.json`.
