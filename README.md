# Simple Drive

A small web service that saves and returns files by ID. It can store files in
one of three places: on the computer's disk, inside a SQLite database, or on an
S3-style server (MinIO here).

Built with **ASP.NET Core (.NET 10)** and **SQLite**. The S3 backend talks to
the server directly over HTTP and signs its own requests, since the spec does
not allow using the AWS SDK.

---

## Quick start

```bash
docker compose up --build
```

That's it. Then open:

| URL | What |
|---|---|
| http://localhost:8080 | Web UI |
| http://localhost:8080/health | Health check |
| http://localhost:9001 | MinIO console (`minioadmin` / `minioadmin`) |

**Default API token:** `dev-secret-change-me`

To use a different token:

```bash
AUTH_TOKEN=my-real-secret docker compose up --build
```

---

## Choosing where files are stored

```bash
BACKEND=local    docker compose up --build   # files on disk (default)
BACKEND=database docker compose up --build   # files inside SQLite
BACKEND=s3       docker compose up --build   # files on MinIO
```

The file info (id, size, created date, backend) is always saved in SQLite. Only
the file bytes move between backends.

---

## API

Every API call needs `Authorization: Bearer <token>`.

`/health` and the web UI do not need a token.

### Upload — `POST /v1/blobs`

```bash
curl -X POST http://localhost:8080/v1/blobs \
  -H "Authorization: Bearer dev-secret-change-me" \
  -H "Content-Type: application/json" \
  -d '{"id":"hello","data":"SGVsbG8gV29ybGQh"}'
```

Body fields:

- `id` — any non-empty string; slashes are allowed (e.g. `user/42/photo.jpg`)
- `data` — the file bytes, **base64-encoded**

Responses:

- `201 Created` with `{ id, data, size, created_at }`
- `409 Conflict` if the ID is already used
- `400 Bad Request` if the input is missing or wrong

### Retrieve — `GET /v1/blobs/{id}`

```bash
curl http://localhost:8080/v1/blobs/hello \
  -H "Authorization: Bearer dev-secret-change-me"
```

Returns `{ id, data, size, created_at }` or `404` if the ID is unknown.

---

## Tests

Run tests on your computer (not inside Docker):

```bash
dotnet test
```

There is one test file for each backend. The S3 tests use a fake HTTP client so
they do not need a real S3 server to run.

---

## Project layout

```
Program.cs                 startup — reads config, wires everything up
Controllers/               BlobsController: POST and GET
Middleware/                AuthMiddleware: checks the Bearer token
Services/
  IBlobStorageService      the shared interface
  LocalStorageService      files on disk
  DatabaseStorageService   files stored in SQLite
  S3StorageService         files sent to MinIO over HTTP
Data/AppDbContext          database setup for file info
Models/                    data shapes: database rows and JSON bodies
wwwroot/index.html         simple web page to upload and fetch
```

---

## Design notes

**One interface, three backends.**
Every backend uses the same small interface. The controller, the web page, and
the tests do not know or care which backend is running. To add a new one, I
would write one more class and add one `case` in `Program.cs`.

**File info and file bytes are kept separate.**
The `Blobs` table always stores file info (id, size, date). The bytes go to
whichever backend is active. Even the database backend uses a second table
for bytes, so the two concerns stay apart.

**Safe token check.**
The token compare takes the same amount of time whether the token is right or
wrong, so an attacker cannot guess it letter by letter by measuring response
speed.

**Safe filenames on disk.**
An ID could contain `/`, `..`, or other unsafe characters. The local backend
turns the ID into a fixed hash and uses that as the filename. This avoids
directory tricks and keeps one folder from getting too many files.

**S3 signing written by hand.**
The S3 backend builds and signs each request by itself, because the spec does
not allow the AWS SDK.

**Culture-safe dates and numbers.**
Dates and numbers are always formatted in a fixed English / Gregorian style.
Without this, a non-Gregorian system calendar would produce wrong timestamps
and break the S3 signature.

---

## Future considerations

**Copy files between backends as a backup.**
Save each file in more than one backend at once (for example, on disk *and*
on S3). If one backend is lost, the file is still safe in the other.

The tradeoff is **availability**: a save only finishes when every backend
accepts it, so if one backend is slow or down, the whole API is slow or down
with it.

Some ways to soften that:

- **Save to one backend now, copy in the background.** The API stays fast, but
  the backup is not instant — the other backend catches up later.
- **One main backend, the others follow.** Pick one as the source of truth.
  Simple, but reads from the others may be a little out of date.
- **Require most backends to agree.** Save succeeds when, say, 2 of 3 backends
  accept. More fault-tolerant, but also more work to build.

Worth designing properly, but out of scope for a 3-hour build.
