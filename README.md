# CMS Sync Service

A .NET 10 service that ingests versioned CMS events, persists revision history in SQLite, and exposes confidential content through an authenticated REST API.

The brief requests .NET 9 or above. This implementation targets .NET 10 because it is the current LTS release.

## Key decisions

- **Synchronous ingestion with async I/O:** batches are bounded to 100 events and each event is committed in its own transaction. The CMS receives an immediate per-event outcome, failed events do not roll back successful siblings, and request backpressure is explicit. A queue would be the next step if throughput or availability requirements justified eventual consistency and additional operational complexity.
- **Published and observed versions are separate:** `LatestPublishedVersion` drives the consumer payload, while `LatestObservedVersion` tracks revisions seen in any event. An unpublished revision that was never published is retained in revision history without replacing the last published payload.
- **CMS and local visibility are separate:** `IsCmsPublished` reflects CMS state. `IsLocallyDisabled` is an admin-only override and never mutates CMS-derived data.
- **Event-level idempotency:** a SHA-256 fingerprint covers the normalized type, entity ID, version, timestamp, and canonical JSON payload. A unique database index protects against concurrent duplicate delivery.
- **SQLite:** it requires no platform-specific server and keeps the challenge easy to run on Windows, macOS, Linux, and Docker. The EF Core boundary allows replacing the provider for production scale.

## Event behavior

| Event | Behavior |
|---|---|
| `publish` | Stores or marks the revision as published and updates the public snapshot only when its version is newer. |
| `unPublish` | Stores the supplied revision, including never-published data, and disables the CMS entity without promoting that revision to the published snapshot. |
| `delete` | Hard-deletes the entity and all revisions. Its audit event remains as a tombstone so older delayed events cannot resurrect the entity. |

`publish` represents both add and update: version 1 creates the entity, while a higher published version updates its consumer snapshot. CMS versioning starts at 1, but the processor intentionally accepts a higher first-observed version so a delayed or missing webhook does not block later valid state; older arrivals cannot replace a newer published snapshot.

Out-of-order state changes are resolved by the CMS timestamp. At equal timestamps, a processed delete wins over publish/unpublish. A later CMS event can recreate a previously deleted entity.

## Solution structure

```text
src/
  CmsSync.Api/             HTTP endpoints, Basic Auth, authorization
  CmsSync.Core/            Domain entities, contracts, validation
  CmsSync.Infrastructure/  EF Core, SQLite, migrations, event processor
tests/
  CmsSync.IntegrationTests/ WebApplicationFactory + real SQLite tests
```

The writer uses `CmsWriteDbContext`. Consumer queries use a separate `CmsReadDbContext` configured globally with `NoTracking`; all save methods on that context throw.

## Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- Optional: Docker

No database server is required.

## Run locally

```bash
dotnet tool restore
dotnet restore CmsSync.slnx
dotnet run --project src/CmsSync.Api
```

The development profile listens on:

- `https://localhost:7192`
- `http://localhost:5192`
- Scalar API reference: `https://localhost:7192/scalar`
- OpenAPI JSON: `https://localhost:7192/openapi/v1.json`

Scalar provides an interactive API reference with separate Basic Auth entries for CMS ingestion and consumer/admin requests. Select the authentication scheme required by the operation and enter the corresponding development credentials. Credentials are never embedded in the OpenAPI document or Scalar configuration.

Both Scalar and the OpenAPI JSON endpoint are enabled only in the `Development` environment so the API surface is not advertised by production deployments.

EF Core migrations run automatically at startup and create `cms-sync.db` in the current working directory.

Visual Studio users can open `CmsSync.slnx`, select `CmsSync.Api` as the startup project, and run the `https` profile. The request collection at `src/CmsSync.Api/CmsSync.Api.http` can exercise the complete flow.

## Development credentials

These are public, development-only sample credentials from `appsettings.Development.json`:

| Caller | Username | Password | Role |
|---|---|---|---|
| CMS | `cms-ingestor` | `54eb946d-a2a6-4a13-a0f1-e52df683566b` | Ingestion only |
| Consumer | `content-user` | `cb8676e4-d1bd-4d28-a6fb-96d92f613025` | Published and locally enabled entities |
| Admin | `content-admin` | `78ef7fa8-1b83-4b0a-93b6-b0746f5a003d` | All entities and local visibility changes |

Basic Auth credentials are merely Base64 encoded, not encrypted. Use HTTPS and inject production credentials from a secret manager or environment variables. CMS and API usernames are validated as different identities at startup.

## API

### Ingest events

```bash
curl -k -u "cms-ingestor:54eb946d-a2a6-4a13-a0f1-e52df683566b" \
  -H "Content-Type: application/json" \
  -d '[{"type":"publish","id":"article-100","payload":{"title":"Private"},"version":1,"timestamp":"2026-08-13T18:00:00Z"}]' \
  https://localhost:7192/cms/events
```

The batch response reports `processed`, `duplicates`, `ignored`, and `failed` counts plus an outcome for every event. Structural validation rejects the complete batch with `400`; persistence/conflict outcomes are isolated per event.

### List visible entities

```bash
curl -k -u "content-user:cb8676e4-d1bd-4d28-a6fb-96d92f613025" \
  "https://localhost:7192/api/entities?page=1&pageSize=50"
```

Normal users only see CMS-published entities without a local admin override. Admins use the same endpoint and see disabled/unpublished entities too.

### Disable or re-enable locally

```bash
curl -k -u "content-admin:78ef7fa8-1b83-4b0a-93b6-b0746f5a003d" \
  -X PATCH \
  -H "Content-Type: application/json" \
  -d '{"disabled":true}' \
  https://localhost:7192/api/entities/article-100/local-visibility
```

Set `disabled` to `false` to remove the local override. This endpoint never changes CMS state.

## Validation and sanitization

- Event types are allow-listed case-insensitively.
- IDs are trimmed, length-limited, and reject control characters.
- Publish/unpublish require a positive version and object payload.
- Payloads are depth-limited by the JSON parser, capped at 256 KiB, re-serialized as canonical JSON, and treated as data rather than executable markup.
- Batches are capped at 100 events and requests at 1 MiB.
- Timestamps are required and normalized to UTC.
- A version's payload is immutable after first observation.

Payload fields are intentionally not stripped or HTML-encoded because their schema is unknown and this API never renders HTML. Consumers must apply output-context encoding if they later render string values.

## Configuration

Production configuration is supplied with standard ASP.NET Core environment variables:

```text
ConnectionStrings__CmsDatabase=Data Source=/data/cms-sync.db;Default Timeout=30
Authentication__Cms__Username=<10-to-20-character-username>
Authentication__Cms__Password=<guid>
Authentication__ApiUsers__0__Username=<consumer-username>
Authentication__ApiUsers__0__Password=<consumer-secret>
Authentication__ApiUsers__0__Role=User
Authentication__ApiUsers__1__Username=<admin-username>
Authentication__ApiUsers__1__Password=<admin-secret>
Authentication__ApiUsers__1__Role=Admin
```

At least one admin is required. CMS usernames must contain 10–20 characters and the CMS password must parse as a GUID, as required by the brief.

## Docker

```bash
docker build -t cms-sync .
docker run --rm -p 8080:8080 -v cms-sync-data:/data \
  -e "ConnectionStrings__CmsDatabase=Data Source=/data/cms-sync.db;Default Timeout=30" \
  -e Authentication__Cms__Username=cms-ingestor \
  -e Authentication__Cms__Password=54eb946d-a2a6-4a13-a0f1-e52df683566b \
  -e Authentication__ApiUsers__0__Username=content-user \
  -e Authentication__ApiUsers__0__Password=cb8676e4-d1bd-4d28-a6fb-96d92f613025 \
  -e Authentication__ApiUsers__0__Role=User \
  -e Authentication__ApiUsers__1__Username=content-admin \
  -e Authentication__ApiUsers__1__Password=78ef7fa8-1b83-4b0a-93b6-b0746f5a003d \
  -e Authentication__ApiUsers__1__Role=Admin \
  cms-sync
```

To inspect the API through Scalar in a local Docker demo, add `-e ASPNETCORE_ENVIRONMENT=Development` and open `http://localhost:8080/scalar`. Do not enable the Development environment in a real deployment.

For a real deployment, replace every sample credential and terminate TLS at the platform ingress or reverse proxy.

## Tests

```bash
dotnet test CmsSync.slnx
```

Integration tests use the real ASP.NET Core authentication/authorization pipeline and a temporary SQLite database. They cover valid and invalid credentials, role separation, validation, duplicate delivery, out-of-order events, immutable versions, hard delete, the never-published unpublish corner case, and admin visibility overrides.

## Operational notes

- Logs include every processed, duplicate, rejected, and failed event without logging confidential payloads or credentials.
- Startup applies migrations for challenge convenience. In a multi-instance production deployment, migrations should run as a separate release step and `Database__ApplyMigrationsOnStartup` should be `false`.
- SQLite serializes writes. For sustained high-throughput ingestion, move to PostgreSQL/SQL Server and add a durable queue with an inbox/idempotency table while retaining the same domain rules.
