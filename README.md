# ShopSphere

A mini e-commerce app — catalog, cart, checkout, order history, admin product/order management.
Built as the third of three .NET portfolio projects (after
[BookIt](https://github.com/kuki404/BookIt) and [TaskFlow](https://github.com/kuki404/TaskFlow)),
reusing the same architecture and standards.

Built to demonstrate: transactional checkout under concurrency (optimistic-concurrency stock
decrements, race-tested), keyset pagination, streaming CSV export, JWT auth with refresh-token
rotation and reuse detection, resource-based authorization (a customer can only see their own
orders), soft delete + audit stamping via an `ISaveChangesInterceptor`, and a Blazor Server +
MudBlazor front end with a public, indexable product catalog — all on official Microsoft NuGet
packages, plus two named exceptions: **MudBlazor** (UI kit) and **Mapster** (DTO → view-model
mapping).

## Try it in 60 seconds

```bash
git clone https://github.com/kuki404/ShopSphere.git && cd ShopSphere
cp .env.example .env
docker compose up -d --build
```

Open **http://localhost:5234** — the catalog is public, browse it without logging in. Click
**Log in** for the two seeded demo accounts: a **Customer** (with existing order history) and an
**Admin** (manages the catalog, exports orders), both password `Demo123!`.

Nothing to register, no cloud account, no API keys: the placeholder values in `.env.example` are
valid as they stand, so a fresh clone runs offline. Replace them with your own before doing
anything beyond a local try — see [Configuration and secrets](#configuration-and-secrets).

## Architecture

```mermaid
flowchart LR
    Browser["Browser"] -- Blazor circuit --> Web["ShopSphere.Web<br/>Blazor Server + MudBlazor"]
    Web -- "typed HttpClient<br/>(JWT bearer)" --> Api["ShopSphere.Api<br/>Controllers + JWT auth"]
    Api --> App["ShopSphere.Application<br/>DTOs · Result&lt;T&gt; · service contracts"]
    Api --> Infra["ShopSphere.Infrastructure<br/>services · DbContext · Identity · cache · interceptor"]
    Infra --> Domain["ShopSphere.Domain<br/>entities · invariants"]
    Infra --> Db[("SQL Server 2025<br/>soft-delete query filters")]
    Infra --> Cache[("HybridCache<br/>catalog")]
```

No repository layer: `ShopSphere.Infrastructure/Services` talks to `ShopSphereDbContext` directly
and projects straight into `ShopSphere.Application` DTOs — the `DbSet` already *is* a repository
and the `DbContext` already *is* a unit of work.

## Transactional checkout under concurrency

`POST /api/orders/checkout` (`OrderService.CheckoutAsync`) is the one genuinely transactional
write in this app. In a single database transaction:

1. Re-validates the cart against **live** `Product.StockQuantity`/`IsActive` — never the cart's
   own cached values, which could be stale by the time checkout runs.
2. Decrements stock per line item, guarded by `Product.RowVersion` (a SQL Server `rowversion`).
3. Creates the `Order` + `OrderItem` rows with **name/price snapshots** — never a live join back to
   `Product` — so a later catalog price change never retroactively alters a historical receipt.
4. Clears the cart.

If a concurrent checkout already consumed the stock between the read and the write, EF Core's
optimistic-concurrency check throws `DbUpdateConcurrencyException` instead of silently taking
stock negative — caught and turned into a `409 Conflict` with a clear "review your cart" message.

Proven with a real race, both as an automated integration test
(`CheckoutConcurrencyTests.Checkout_TwoConcurrentBuyersOfTheLastUnit_ExactlyOneSucceeds`) and
against the live Docker stack — two customers, one product with `StockQuantity = 1`, two
simultaneous `POST /api/orders/checkout` requests:

```
$ curl ... (customer A checkout) &
$ curl ... (customer B checkout) &
wait

customer A: 200 OK  — order SS-20260816-89ED8A, total $89.99
customer B: 409 Conflict — "Some items are out of stock, please review your cart:
                             'Mechanical Keyboard': only 0 left (requested 1)."

$ curl .../api/products/{id} | jq .stockQuantity
0
```

Exactly one success, one clear conflict, stock never negative.

## Security

| Concern | How it's handled |
|---|---|
| Brute-force login | `SignInManager.CheckPasswordSignInAsync(..., lockoutOnFailure: true)` — 5 failed attempts locks the account 15 minutes |
| Stolen refresh token | Rotated on every use; **reuse of an already-rotated token revokes every active session for that user** (`AuthService.RefreshAsync`) |
| Order enumeration | Resource-based `IAuthorizationHandler` (`OrderOwnerAuthorizationHandler`) checks the order's actual owner, looked up server-side, before returning it — another customer's order id gets the same `404` as a nonexistent one, never a `403` that would confirm the id is valid |
| Catalog/order management | Admin-only (`PolicyNames.AdminOnly` → `RequireRole(Roles.Admin)`), enforced server-side on every write and on the CSV export |
| Brute-force / abuse generally | `/api/auth/*` rate-limited to 5 requests/min/IP; everything else to 200/min/IP |
| New endpoint added without thinking about auth | `FallbackPolicy = RequireAuthenticatedUser()` — locked by default; the public catalog endpoints opt out explicitly with `[AllowAnonymous]` |
| Errors leaking internals | Every unhandled exception → RFC 9457 `ProblemDetails` with a `traceId`, never a stack trace |
| Forged/weak JWTs | Pinned to `HmacSha256` only; refuses to start if `Jwt:Secret` is under 256 bits |

## EF Core & performance

- **Keyset pagination** for the product catalog (`GET /api/products`), not offset/skip — a
  continuation token `(CreatedAtUtc, Id)` instead of `Skip(n)`. At scale, `OFFSET n ROWS` still
  costs the database `n` rows of work to walk past before returning anything; a keyset query goes
  straight to `WHERE (CreatedAtUtc, Id) > (last seen)`, so page 50 costs the same as page 1. It's
  also stable under concurrent inserts — an offset page can silently duplicate or skip a row if
  something is inserted while a user pages through; a keyset page can't, because "after this exact
  key" doesn't shift when unrelated rows appear elsewhere in the set. Real SQL captured from a
  running container (`docker logs shopsphere-api`) for page 2 of a browse:
  ```sql
  SELECT [p0].[Id], [p0].[CategoryId], [c0].[Name], [p0].[Sku], [p0].[Name], [p0].[Description],
         [p0].[Price], [p0].[StockQuantity], [p0].[IsActive], [p0].[CreatedAtUtc], [p0].[RowVersion]
  FROM (
      SELECT TOP(@p) [p].[Id], [p].[CategoryId], [p].[CreatedAtUtc], [p].[Description], [p].[IsActive],
             [p].[Name], [p].[Price], [p].[RowVersion], [p].[Sku], [p].[StockQuantity]
      FROM [Products] AS [p]
      WHERE [p].[IsDeleted] = CAST(0 AS bit) AND [p].[IsActive] = CAST(1 AS bit)
        AND ([p].[CreatedAtUtc] > @lastCreated OR ([p].[CreatedAtUtc] = @lastCreated AND [p].[Id] > @lastId))
      ORDER BY [p].[CreatedAtUtc], [p].[Id]
  ) AS [p0]
  INNER JOIN (
      SELECT [c].[Id], [c].[Name] FROM [Categories] AS [c] WHERE [c].[IsDeleted] = CAST(0 AS bit)
  ) AS [c0] ON [p0].[CategoryId] = [c0].[Id]
  ORDER BY [p0].[CreatedAtUtc], [p0].[Id]
  ```
  No `OFFSET`/row-skip anywhere — the `WHERE` clause alone defines "the next page." Verified with
  a real request pair: page 1 (`pageSize=2`) and page 2 (using page 1's `lastCreatedAtUtc`/`lastId`)
  returned four distinct products with zero overlap, matching `PaginationTests`.
- **Streaming CSV export** (`GET /api/admin/orders/export`, wired at `/api/orders/export`,
  Admin-only): `OrderService.StreamAllOrdersAsync` returns `IAsyncEnumerable<OrderDto>` straight
  off the EF Core query; `OrdersController.ExportCsv` writes and flushes one CSV line per row as
  it's read from the database (`await foreach`, `writer.FlushAsync()` per row) — the full order
  history is never materialized into a `List<OrderDto>` before the first byte reaches the client.
  Verified live: exporting against the seeded + test-generated order history returned real CSV
  content (header + one row per order, `Content-Type: text/csv`) with the exact row count matching
  `GET /api/orders`'s `totalCount` at the time.
- **`AsNoTracking()`** on every read, SQL-side `.Select()` projection via static
  `Expression<Func<TEntity,TDto>>` fields (`ShopSphere.Application/Mapping`) — never "load the
  entity, map in C# after."
- **Optimistic concurrency**: `Product.RowVersion` is a SQL Server `rowversion` — see
  [Transactional checkout](#transactional-checkout-under-concurrency) above, and the same guard on
  `PUT /api/products/{id}` and `.../stock` for admin edits racing a checkout.
- **Filtered composite indexes** matching real predicates: `(IsActive, CategoryId)` on `Product`
  (backs the public catalog browse's `WHERE`), `(CreatedAtUtc, Id)` on `Product` (backs the keyset
  continuation's exact sort/filter columns), `(UserId, CreatedAtUtc)` on `Order` (backs "my
  orders"), a filtered `(UserId, RevokedAtUtc) WHERE RevokedAtUtc IS NULL` on `RefreshToken` (backs
  reuse-detection's bulk revoke) — see comments in `ShopSphere.Infrastructure/Configurations/*.cs`.
- **`HybridCache`** fronts the category list (read-heavy, changes rarely). Tag-invalidated
  (`"catalog"`) on any category or product create/update/delete — see `CatalogCache.cs`.
- **Soft delete + audit stamping via `ISaveChangesInterceptor`**
  (`AuditableSaveChangesInterceptor`): a plain `db.Remove(product)` is rewritten, before it reaches
  SQL, into a flag-set (`IsDeleted`, `DeletedAtUtc`) + `EntityState.Modified` — so deleting a
  product that appears in a historical `OrderItem` snapshot never breaks that receipt. A global
  query filter hides soft-deleted rows everywhere else. `CreatedAtUtc`/`UpdatedAtUtc`/`CreatedBy`
  are stamped the same way, once, instead of in every service method.
- **`AddDbContextPool`**: unlike TaskFlow's `TaskFlowDbContext` (which took a scoped,
  request-derived `ICurrentTenantProvider` and therefore could *not* be pooled — see that project's
  own `Program.cs`), `ShopSphereDbContext` has no such dependency, so pooling is used here to cut
  DbContext allocation overhead per request.
- Server-enforced paging: `PagedRequest.PageSize` capped at 100, `KeysetPagedRequest.PageSize`
  capped at 100 — `?pageSize=99999` is a `400`, not a truncated response either way.

## Frontend

- Custom **emerald/coral** MudBlazor theme (BookIt uses teal/indigo, TaskFlow uses violet/amber),
  dark/light toggle defaulting to the OS preference, persisted via `ProtectedLocalStorage`.
- Session survives a hard refresh: the JWT is mirrored into `ProtectedSessionStorage`, restored on
  the circuit's first render (`AuthSession.cs`).
- Skeleton loading states, empty states with a call to action, page-level `ErrorBoundary`.
- Accessibility: skip-to-content link, `aria-label` on icon-only buttons, keyboard-navigable.
- SEO: **the catalog is public and indexable** (unlike BookIt/TaskFlow, which require auth
  everywhere) — `robots.txt` allows `/` and `/products/*`, disallows cart/checkout/orders/admin;
  `<meta name="robots" content="index, follow">` on `App.razor`; per-page `<PageTitle>`.
- Cart badge in the nav (`CartState`, refreshed after every cart mutation), checkout flow with a
  dedicated stock-conflict error state, order history + order detail pages, admin product CRUD
  (stock/price/active toggle with concurrency-aware saves), admin CSV export (client fetches with
  the bearer token attached, then triggers a real browser file-save via a small JS interop helper —
  a plain `<a href>` link can't carry an `Authorization` header).
- Demo login buttons on the Login page for the seeded Customer/Admin accounts.

## Project layout

```
src/
  ShopSphere.Domain/          Entities, enums, rich domain methods — no EF Core dependency
  ShopSphere.Application/     DTOs, Result<T>/PagedResult<T>/KeysetPagedResult<T>, service
                               contracts, SQL-projection expressions — no EF Core dependency
  ShopSphere.Infrastructure/  DbContext, migrations, service implementations (DbContext injected
                               directly — no repositories), Identity, JWT issuing, HybridCache,
                               AuditableSaveChangesInterceptor
  ShopSphere.Api/              Controllers, JWT/rate-limiting/CORS/ProblemDetails wiring,
                               resource-based authorization, streaming CSV export, health checks
  ShopSphere.Web/              Blazor Server + MudBlazor + Mapster view-models, typed HttpClient,
                               cart state
tests/
  ShopSphere.UnitTests/        Domain invariant tests (Order total, stock decrement, cart merge) — xUnit
  ShopSphere.IntegrationTests/ WebApplicationFactory tests against a real SQL Server (xUnit), ALL
                               sharing one ICollectionFixture — auth flow, lockout, refresh reuse
                               detection, concurrent-checkout stock conflict, resource-based 404s,
                               Admin-only enforcement, keyset pagination correctness
```

Central Package Management (`Directory.Packages.props`) pins every NuGet version in one place;
`Directory.Build.props` turns on .NET analyzers solution-wide with warnings treated as errors.

## Prerequisites

- .NET 10 SDK
- Docker Desktop
- `dotnet-ef` global tool: `dotnet tool install --global dotnet-ef`

## Configuration and secrets

Exactly **two** secrets, neither committed to git:

| Secret | What it is | Rules |
|---|---|---|
| `MSSQL_SA_PASSWORD` | Password for the SA account of your local SQL Server container | SQL Server policy: 8+ characters using upper case, lower case, digits and symbols |
| `JWT_SECRET` | Key this API signs its own tokens with | At least 32 characters (256 bits) — the API refuses to start below that |

Generate real values with:

```bash
openssl rand -base64 24   # MSSQL_SA_PASSWORD
openssl rand -base64 48   # JWT_SECRET
```

**No cloud account is involved anywhere.** The API issues and validates its own JWTs with
HMAC-SHA256 — `JWT_SECRET` is just a random string you invent, and auth works fully offline.
Nothing to register with Microsoft, Azure AD, or Entra ID.

| How you run it | Reads secrets from | How to set them |
|---|---|---|
| `docker compose up` | `.env` in the repo root | `cp .env.example .env`, then edit |
| `dotnet run` locally | [User Secrets](https://learn.microsoft.com/aspnet/core/security/app-secrets) | `dotnet user-secrets set ...` (below) |
| GitHub Actions | Repository secrets | `gh secret set MSSQL_SA_PASSWORD` / `gh secret set JWT_SECRET` |
| Azure DevOps | Library variable group `shopsphere-ci-secrets` | Pipelines → Library, padlock each variable |

## First-time setup (running locally with `dotnet run`)

1. Copy `.env.example` to `.env` (placeholders work as-is for a quick try).
2. Start the database: `docker compose up -d db`
3. Point the apps at your own secrets:
   ```bash
   dotnet user-secrets set "Sql:Password" "<same password as MSSQL_SA_PASSWORD>" --project src/ShopSphere.Api
   dotnet user-secrets set "Jwt:Secret" "<same value as JWT_SECRET>" --project src/ShopSphere.Api
   ```
4. Migrations apply automatically on startup (or run manually):
   ```bash
   dotnet ef database update --project src/ShopSphere.Infrastructure --startup-project src/ShopSphere.Api
   ```
5. Run both apps (separate terminals):
   ```bash
   dotnet run --project src/ShopSphere.Api    # http://localhost:5186
   dotnet run --project src/ShopSphere.Web    # http://localhost:5110
   ```

Seeded demo logins (also one-click buttons on the Login page), password **Demo123!**:
`customer@shopsphere.local` (has order history), `admin@shopsphere.local`.

## Running fully in Docker

```bash
docker compose up -d --build
```

Builds and starts all three services — `db`, `api`, `web` — each with a `HEALTHCHECK`
(`/health/ready` on the Api, `/health` on Web) so `depends_on: condition: service_healthy` actually
waits for the app to serve traffic. SDKs are pinned to an exact patch (`10.0.302`), not the
floating `10.0` tag — a later SDK patch was found (during BookIt/TaskFlow's own builds) to silently
drop the Blazor Server client runtime from a multi-project publish with no build error; the
Dockerfiles here carry the same fix (no `--no-restore` on the second `dotnet publish` step, with
the explanatory comment) as a precaution even though it hasn't recurred.

## Tests

```bash
docker compose up -d db          # integration tests need a live SQL Server
dotnet test
```

34 tests (15 unit + 19 integration), all passing against a real dockerized SQL Server: domain
invariant tests (order total calculation, stock-decrement validation, cart line-item merge), full
auth flow, account lockout, refresh-token reuse detection, the concurrent-checkout stock-conflict
race (`Checkout_TwoConcurrentBuyersOfTheLastUnit_ExactlyOneSucceeds`), resource-based order
ownership (`404`, never a confirming `403`), Admin-only enforcement on catalog management and the
CSV export, and keyset pagination correctness across a page boundary — all against a separate
`ShopSphere_IntegrationTests` database, sharing one `ICollectionFixture` per BookIt's own retrofit
(two separate fixtures previously raced seeding the same database).

## CI/CD

Both pipelines run the same stages — restore → build → unit tests → integration tests against a
real SQL Server service container:

- **`.github/workflows/ci.yml`** — GitHub Actions.
- **`azure-pipelines.yml`** — Azure DevOps YAML.

**Neither runs automatically** (`workflow_dispatch` / `trigger: none`) and **neither contains a
password** — both read `MSSQL_SA_PASSWORD`/`JWT_SECRET` from their platform's secret store. A
`preflight` job/stage fails with a readable message if those secrets were never configured.

To enable the GitHub workflow on your own fork:

```bash
gh secret set MSSQL_SA_PASSWORD
gh secret set JWT_SECRET
```

Then uncomment the `push:`/`pull_request:` block at the top of `.github/workflows/ci.yml`.

## Notes

- The SQL Server image is `amd64`; on Apple Silicon it runs emulated via Rosetta — expect a slower
  cold start. `EnableRetryOnFailure()` smooths over transient connection hiccups.
- The database only listens on `127.0.0.1:1435` (not the default 1433 — BookIt uses 1433, TaskFlow
  uses 1434 — to avoid clashing if all three run simultaneously) — never exposed to the local
  network.
- No repository/wrapper hides `IQueryable` anywhere in `Infrastructure/Services` — every service
  method is a real, inspectable LINQ query.
- No SignalR/real-time layer: unlike TaskFlow's shared Kanban board, nothing here needs live
  cross-tab updates, so it was deliberately left out rather than added as unused scaffolding.

## Bugs found and fixed during real end-to-end verification

Passing `dotnet build`/`dotnet test` proves the C# compiles and the isolated service-layer paths
work; it does not by itself prove the transactional checkout is actually safe against two real
concurrent HTTP requests. Driving the live containers with real `curl` traffic surfaced one real
defect that the integration test suite caught immediately (before it ever reached Docker), fixed
before anything shipped:

- **Adding an item to an existing cart threw `DbUpdateConcurrencyException` (500) instead of
  succeeding.** `Cart` is loaded already-tracked (it's not new), so appending a brand-new
  `CartItem` to its `Items` collection does not cascade an `Added` state the way `db.Orders.Add(order)`
  on a genuinely new aggregate root does. With a client-generated (non-default) `Guid` key, EF
  Core's change tracker can't distinguish "this is a new row" from "this might already exist" and
  defaulted the new `CartItem` to `Modified`, producing an `UPDATE` against a row that had never
  been inserted — 0 rows affected, reported as a concurrency conflict. Fixed in
  `CartService.AddItemAsync` by explicitly calling `db.CartItems.Add(item)` when the returned item
  is genuinely new (`db.Entry(item).State == EntityState.Detached`), leaving a merged
  (already-tracked) line item's `Modified` state alone. Caught by
  `CheckoutConcurrencyTests.Checkout_WithSufficientStock_DecrementsStockAndSnapshotsPrice` during
  the first integration test run — the cart's `AddItemAsync` call itself was failing, so checkout
  never even got a chance to run — well before the live-Docker verification pass, which then
  re-confirmed the fix against real containers (cart add, checkout, and the concurrent-checkout
  race all now return the expected status codes with no unhandled exceptions in `docker logs`).

The four known bug classes from TaskFlow's own end-to-end pass (missing
`@rendermode="InteractiveServer"`, `forceLoad: true` into an `[Authorize]`-gated page, a SignalR
event-name mismatch, and an unguarded `ProtectedBrowserStorage.GetAsync`) were checked explicitly
here and none reproduced: `<Routes @rendermode="InteractiveServer" />` is present, the only
`forceLoad: true` call navigates to the public `/login` page, there is no SignalR in this project,
and both `AuthSession`/`ThemeService` catch `CryptographicException` around their storage reads.

Two more real defects surfaced during an independent verification pass over the same running
stack, both dating from ShopSphere being scaffolded off a copy of TaskFlow's file tree:

- **`ShopSphere.Api`/`ShopSphere.Infrastructure` shared TaskFlow's exact `UserSecretsId`.** User
  Secrets are stored on disk keyed only by that GUID, not by project name — with the ID copied
  verbatim, `dotnet run`/`dotnet test` for ShopSphere was silently reading *TaskFlow's* stored
  `Sql:Port`, on a machine where both projects had been set up. Integration tests failed with a
  raw TCP "connection refused" against the wrong port, no correctness bug in ShopSphere's own code
  at all — just two projects fighting over one secrets bucket. Fixed by generating a fresh GUID for
  both `.csproj` files. Worth calling out because it wouldn't reproduce on a machine that only ever
  had ShopSphere checked out — exactly the kind of bug that survives a solo build-and-verify pass
  and only shows up once a second, similarly-templated project exists alongside it.
- **The integration test factory's fallback SQL password didn't match `.env.example`'s
  placeholder.** `ShopSphereWebApplicationFactory` fell back to a hardcoded dev password when
  `MSSQL_SA_PASSWORD` wasn't exported; that hardcoded value was a different string than
  `.env.example`'s own placeholder, so `cp .env.example .env && docker compose up -d db && dotnet
  test` — the exact flow this README's "Tests" section documents — would authenticate against the
  wrong password and fail on a genuinely fresh clone, not just in a machine with leftover state.
  Fixed by pointing the fallback at `.env.example`'s literal placeholder value instead, then
  re-verified by resetting `.env` to that placeholder, clearing local User Secrets, and re-running
  the full suite with zero manual credential setup.
