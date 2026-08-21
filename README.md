# ShopSphere

> A mini e-commerce app — public catalog, cart, transactional checkout under concurrency, order
> history, and admin product/order management.

A portfolio project (third of three, after [BookIt](https://github.com/kuki404/BookIt) and
[TaskFlow](https://github.com/kuki404/TaskFlow)) demonstrating the hard part of commerce: taking
money and stock correctly when two customers race for the last unit.

**Stack:** .NET 10 · ASP.NET Core Web API · EF Core 10 + SQL Server 2025 · ASP.NET Core Identity +
JWT · HybridCache · Blazor Server + MudBlazor · Docker Compose · xUnit. Official Microsoft packages
throughout, with two deliberate exceptions: MudBlazor (UI) and Mapster (DTO mapping).

## Run it

```bash
git clone https://github.com/kuki404/ShopSphere.git && cd ShopSphere
cp .env.example .env
docker compose up -d --build
```

Open **http://localhost:5234** — the catalog is public, browse without logging in. **Log in** for
two seeded accounts: a **Customer** (with order history) and an **Admin** (manages catalog, exports
orders), both `Demo123!`. Runs fully offline: the `.env.example` placeholders are valid as-is, no
cloud account or API keys. A fresh clone always gets a fresh database (the SQL Server volume is
created empty and migrated + seeded on startup); `docker compose down -v` resets it.

## What it demonstrates

**Transactional checkout under concurrency** — the standout feature. `POST /api/orders/checkout`
runs in one transaction: re-validates the cart against *live* stock (never the cart's cached
values), decrements per line guarded by `Product.RowVersion`, and writes the order with **price
snapshots** so a later catalog price change never rewrites a historical receipt. If a concurrent
checkout took the stock first, EF Core's optimistic-concurrency check throws instead of going
negative → `409 Conflict`. Proven with a real race test: two buyers, one unit in stock — exactly
one `200`, one `409`, stock never negative.

**Security — on by default:**

| Concern | Handling |
|---|---|
| Brute-force login | Account locks for 15 min after 5 failed attempts |
| Stolen refresh token | Rotated on every use; reusing a rotated token revokes **every** session for that user |
| Order enumeration | Resource-based authz checks the order's real owner server-side — another customer's order id returns `404`, identical to a nonexistent one (never a `403` that would confirm it exists) |
| Catalog/order management | Admin-only, enforced server-side on every write and the CSV export |
| Endpoint added without an auth decision | `FallbackPolicy = RequireAuthenticatedUser()` — public catalog opts out explicitly with `[AllowAnonymous]` |
| Leaked internals | Every unhandled exception → RFC 9457 `ProblemDetails` with a `traceId` |
| Forged/weak JWTs | Pinned to `HmacSha256`; refuses to start if `Jwt:Secret` is under 256 bits |

**EF Core & performance:** keyset pagination for the catalog (a `(CreatedAtUtc, Id)` continuation
token, not `Skip(n)` — page 50 costs the same as page 1, and it can't duplicate/skip rows under
concurrent inserts); soft delete + audit stamping via an `ISaveChangesInterceptor`; SQL-side
projection into DTOs; `HybridCache` on the catalog; streaming CSV export.

**No repository layer:** services talk to `DbContext` directly and project into DTOs.

## Architecture

```mermaid
flowchart LR
    Browser["Browser"] -- Blazor circuit --> Web["ShopSphere.Web<br/>Blazor Server + MudBlazor"]
    Web -- "typed HttpClient (JWT)" --> Api["ShopSphere.Api<br/>Controllers + JWT auth"]
    Api --> App["ShopSphere.Application<br/>DTOs · Result&lt;T&gt; · contracts"]
    Api --> Infra["ShopSphere.Infrastructure<br/>services · DbContext · Identity · cache · interceptor"]
    Infra --> Domain["ShopSphere.Domain<br/>entities · invariants"]
    Infra --> Db[("SQL Server 2025<br/>soft-delete filters")]
    Infra --> Cache[("HybridCache")]
```

```
src/
  ShopSphere.Domain/          Entities, invariants (Order/Cart state) — no framework dependency
  ShopSphere.Application/     DTOs, Result<T>/PagedResult<T>, contracts, projections
  ShopSphere.Infrastructure/  DbContext, migrations, services, Identity, JWT, cache, audit interceptor
  ShopSphere.Api/             Controllers, auth/rate-limit/ProblemDetails wiring, health checks
  ShopSphere.Web/             Blazor Server + MudBlazor (public, indexable catalog)
tests/
  ShopSphere.UnitTests/        Domain invariant tests
  ShopSphere.IntegrationTests/ Checkout race, auth flow, order-ownership 404s, keyset paging
```

## Tests

```bash
dotnet run --project tests/ShopSphere.UnitTests -c Release
dotnet run --project tests/ShopSphere.IntegrationTests -c Release
```

No manual database setup needed — integration tests spin up their own disposable SQL Server
container via Testcontainers and reset state between tests with Respawn. Includes the
two-concurrent-buyers checkout race as an automated test.

## Configuration

Two secrets, neither committed to git: `MSSQL_SA_PASSWORD` (local SQL Server SA account) and
`JWT_SECRET` (token signing key, 32+ chars). `docker compose` reads them from `.env` (gitignored,
copied from `.env.example`); running via `dotnet run` reads them from
[User Secrets](https://learn.microsoft.com/aspnet/core/security/app-secrets). Generate real ones
with `openssl rand -base64 24` / `48`. No external identity provider — the API signs and validates
its own JWTs, fully offline.

To run without Docker: `docker compose up -d db`, set the two values via `dotnet user-secrets`,
then `dotnet run --project src/ShopSphere.Api` (:5186) and `src/ShopSphere.Web` (:5110). CI for
GitHub Actions ([`.github/workflows/ci.yml`](.github/workflows/ci.yml)) and Azure DevOps
([`azure-pipelines.yml`](azure-pipelines.yml)) is included — manual-trigger and secret-free.
