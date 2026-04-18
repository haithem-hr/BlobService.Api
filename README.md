# Simple Drive

A small HTTP service that stores and retrieves blobs by ID, against one of three
pluggable backends: local disk, SQLite, or any S3-compatible object store.

Built with **ASP.NET Core (.NET 10)** and **SQLite**. The S3 backend speaks raw
HTTP + AWS Signature V4 — no AWS SDK (per spec).

---

## Quick start

```bash
docker compose up --build
```

That's it. Then open:

| URL | What |
|---|---|
| http://localhost:8080 | Web UI |
| http://localhost:8080/health | Liveness check |
| http://localhost:9001 | MinIO console (`minioadmin` / `minioadmin`) |

**Default API token:** `dev-secret-change-me`

Override it:

```bash
AUTH_TOKEN=my-real-secret docker compose up --build
```

---

## Switching backends

```bash
BACKEND=local    docker compose up --build   # files on disk (default)
BACKEND=database docker compose up --build   # bytes in SQLite
BACKEND=s3       docker compose up --build   # objects in MinIO
```

Metadata (id, size, createdAt, backend) always lives in SQLite, regardless of
which backend stores the payload.

---

## API

All API endpoints require `Authorization: Bearer <token>`.

`/health` and the UI are public.

### Upload — `POST /v1/blobs`

```bash
curl -X POST http://localhost:8080/v1/blobs \
  -H "Authorization: Bearer dev-secret-change-me" \
  -H "Content-Type: application/json" \
  -d '{"id":"hello","data":"SGVsbG8gV29ybGQh"}'
```

Body fields:

- `id` — any non-empty string; slashes allowed (e.g. `user/42/photo.jpg`)
- `data` — payload, **base64-encoded**

Returns:

- `201 Created` with `{ id, data, size, created_at }`
- `409 Conflict` if the ID already exists
- `400 Bad Request` on missing / invalid input

### Retrieve — `GET /v1/blobs/{id}`

```bash
curl http://localhost:8080/v1/blobs/hello \
  -H "Authorization: Bearer dev-secret-change-me"
```

Returns `{ id, data, size, created_at }` or `404`.

---

## Tests

Tests run on the host, not inside Docker:

```bash
dotnet test
```

One test file per backend. The S3 tests use a fake HTTP handler to verify the
SigV4 signature shape without hitting a real S3.

---

## Project layout

```
Program.cs                 composition root — config + DI wiring
Controllers/               BlobsController: POST and GET
Middleware/                AuthMiddleware: Bearer-token gate
Services/
  IBlobStorageService      the one abstraction
  LocalStorageService      files on disk, SHA-256 filenames
  DatabaseStorageService   bytes in SQLite BlobPayloads table
  S3StorageService         raw HTTP + AWS SigV4
Data/AppDbContext          EF Core: Blobs (metadata) + BlobPayloads
Models/                    entities + request/response DTOs
wwwroot/index.html         vanilla-JS single-page UI
```

---

## Design notes

**One interface, three backends.**
`IBlobStorageService` is five lines. The controller, UI, and tests are unaware
of which backend is active. Adding a new one is a single class + one `case`
in `Program.cs`.

**Metadata / payload split.**
The `Blobs` table always tracks metadata. Payloads go wherever the active
backend puts them. Even the `database` backend uses a separate `BlobPayloads`
table — required by spec, and also clean separation (metadata is queried; bytes
are not).

**Fixed-time token compare.**
`CryptographicOperations.FixedTimeEquals` defeats timing attacks on the Bearer
token.

**Safe filenames on disk.**
IDs can contain `/`, `..`, or anything else. The local backend hashes the ID
with SHA-256 to produce a collision-resistant filename, then shards by the
first two hex chars so no folder explodes.

**AWS SigV4 from scratch.**
The S3 backend builds the canonical request, string-to-sign, and HMAC-derived
signing key by hand. Only the outgoing HTTP request is AWS-aware.

**Invariant culture everywhere.**
Dates and numbers are formatted with `CultureInfo.InvariantCulture`. A
non-Gregorian system locale would otherwise corrupt both response timestamps
and SigV4 date stamps.

---

## Future considerations

Given more than the 3-hour budget, I'd look at:

**Deletion and overwrite semantics.**
A `DELETE /v1/blobs/{id}` endpoint. Currently POST rejects duplicate IDs with
409 — a PUT-on-id would round out the CRUD surface.

**Streaming uploads and downloads.**
The controller currently materializes the entire payload as a `byte[]`. Large
files would OOM the container. Streaming from request body straight to the
backend (and back) removes that ceiling.

**Content-type persistence.**
Metadata tracks `size` and `createdAt` only. Storing and returning a declared
content type would make the UI more useful.

**Real migrations.**
`EnsureCreated()` is fine for a demo. Production would use
`dotnet ef migrations` so schema changes are versioned and reversible.

**Per-user auth.**
A single shared Bearer token is an interview shortcut. JWTs + a real identity
provider would scope access per principal.

**Observability.**
Request logs, metrics (latency, payload sizes, error rates), and tracing —
necessary before running this anywhere real.

**Cross-backend replication as mutual backup.**
Write each blob to more than one backend (e.g. local disk *and* S3), so losing
either one doesn't lose data.

A clear durability win, but the tradeoff is **availability**: a write only
succeeds if every backend accepts it, so any slow or unreachable backend
stalls the whole API. Synchronous replication turns the weakest link into the
SLA.

Mitigations each bring their own cost:

- **Async fan-out with a durable outbox** — accept the write, replicate in the
  background. Good availability, eventual consistency.
- **Primary + background reconciliation** — one authoritative backend, others
  catch up later. Simple, but reads may diverge.
- **Quorum policy** — succeed after N-of-M backends accept. Tunable, more
  complex.

Worth the design work, deliberately out of scope for a 3-hour build.
