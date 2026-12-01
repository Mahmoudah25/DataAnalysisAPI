# Data Analysis API

ASP.NET Core 8 Web API (Clean Architecture) for uploading CSV/Excel datasets, running analysis through a
Python module, and serving dashboard data.

> **Status:** the code was written without a .NET SDK available, so it has **not been compiled or run yet**.
> First step on your machine: `dotnet build` then `dotnet test`. Fix any small compile issues before delivery.

## Structure

```
src/
  DataAnalysis.Domain          Entities + enums (no dependencies)
  DataAnalysis.Application     Services, DTOs, interfaces (IAnalysisClient, IFileStorage, ...)
  DataAnalysis.Infrastructure  EF Core (SQL Server), JWT, file storage/validation, Python client, background worker
  DataAnalysis.Api             Controllers, Swagger, middleware, Program.cs
tests/DataAnalysis.Tests       Integration tests (in-memory DB + fake Python module) and validator unit tests
```

## Run

```bash
# 1. set a SQL Server connection string and a JWT key (>= 32 chars)
cd src/DataAnalysis.Api
dotnet user-secrets init
dotnet user-secrets set "Jwt:Key" "<random 32+ char secret>"
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "<your connection string>"
dotnet run
```

- Swagger UI: `/swagger` (Development, or set `Swagger:Enabled=true`).
- In Development an admin is seeded from `appsettings.Development.json` (`admin@dev.local`). In other
  environments set `Seed:AdminEmail` / `Seed:AdminPassword` for the first admin.
- Schema is created with `EnsureCreated` for simplicity. For production switch to migrations:
  `dotnet ef migrations add Initial -p src/DataAnalysis.Infrastructure -s src/DataAnalysis.Api`
  and replace `EnsureCreated` with `Migrate`.

## API

All endpoints except auth and `/health` need `Authorization: Bearer <jwt>`.
Errors use RFC 7807 problem JSON.

| Method | Route | Description |
|---|---|---|
| POST | `/api/auth/register` | Register (role User), returns JWT |
| POST | `/api/auth/login` | Login, returns JWT |
| GET | `/api/users` | List users (Admin) |
| PUT | `/api/users/{id}/role` | Change role `User`/`Admin` (Admin) |
| POST | `/api/datasets` | Upload `.csv` / `.xlsx` (multipart, field `file`) |
| GET | `/api/datasets` | List own datasets (Admin: all) |
| GET | `/api/datasets/{id}` | Dataset details |
| DELETE | `/api/datasets/{id}` | Delete dataset, file, history, results |
| POST | `/api/datasets/{id}/analyses` | Start analysis (202, returns job) |
| GET | `/api/datasets/{id}/analyses` | Analysis history |
| GET | `/api/analyses/{jobId}` | Job status: Pending, Running, Completed, Failed |
| GET | `/api/datasets/{id}/dashboard` | All sections (latest completed, or `?jobId=`) |
| GET | `/api/datasets/{id}/dashboard/overview` | Total records, missing values, duplicates |
| GET | `/api/datasets/{id}/dashboard/summary` | Statistical summary |
| GET | `/api/datasets/{id}/dashboard/correlation` | Correlation results |
| GET | `/api/datasets/{id}/dashboard/distribution` | Data distribution |
| GET | `/api/datasets/{id}/dashboard/charts` | Charts data |

Flow: upload, `POST .../analyses`, poll `GET /api/analyses/{jobId}` until `Completed`, then read the dashboard.

## Database

```
Users(Id PK, Email UNIQUE, FullName, PasswordHash, Role, CreatedAt)
Datasets(Id PK, OwnerId FK->Users, OriginalFileName, StoredFileName, FileType, SizeBytes, UploadedAt)
AnalysisJobs(Id PK, DatasetId FK->Datasets, RequestedById, Status, Error, CreatedAt, StartedAt, CompletedAt)   -- history
AnalysisResults(Id PK, JobId FK->AnalysisJobs, Type, JsonData, CreatedAt, UNIQUE(JobId, Type))
```

Deleting a dataset cascades to its jobs and results. Results are stored as raw JSON per section, so changes
to the Python output do not require migrations.

## Python module contract

The API sends `POST {AnalysisService:BaseUrl}{AnalyzePath}` as `multipart/form-data` with fields
`file` (the dataset) and `datasetId`. Optional header `X-API-Key` when `AnalysisService:ApiKey` is set.

Expected `200` JSON object, every key optional but at least one required:

```json
{
  "overview":           { "totalRecords": 0, "missingValues": 0, "duplicateRecords": 0 },
  "statisticalSummary": { },
  "correlation":        { },
  "distribution":       { },
  "charts":             { }
}
```

Each section is stored and returned to the frontend as-is. The exact inner shape is up to the Python
module and frontend; the .NET side does not interpret it. Any non-2xx or invalid JSON marks the job `Failed`
with the error message.

## Design notes and limits

- Analysis runs in an in-process background worker (Channel queue). Pending/Running jobs are re-queued on
  restart. For multiple API instances, replace `AnalysisQueue` with a message broker.
- Only `.csv` (UTF-8) and `.xlsx` are accepted; legacy `.xls` is rejected. Validation checks extension,
  content signature and structure, not full parsing of every row. Max size: `Upload:MaxFileSizeBytes` (50 MB).
- Users only see their own datasets (others get 404). Admins see all.
- JWT roles are embedded in the token: a role change applies on the user's next login.
- Files are stored on local disk (`Storage:RootPath`). Swap `IFileStorage` for blob storage if deploying
  to multiple instances.
