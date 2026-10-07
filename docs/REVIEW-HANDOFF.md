# Pre-frontend review: where it stopped

Full review of the backend before the frontend starts. This file is the hand-over for the next session.

## Fixed in this review (check `git status` / the last commit)

| # | Problem found | Fix |
|---|---|---|
| 1 | **Video upload was broken**: every chunk after the first was rejected (the file-signature check ran on each chunk) | `FileValidator.ValidateVideoChunk`: signature checked on chunk 0 only; chunk names are ignored. `CompleteUploadAsync` now refuses gaps (`Chunk N is missing`) |
| 2 | Any role could buy a course, even one still `InReview`/`Rejected` | `POST /api/orders` is Student-only and the course must be Published |
| 3 | A teacher could read the metadata of another teacher's unpublished course | Unpublished courses: admin and owner only |
| 4 | JWT was also accepted from an `access_token` cookie (nothing sets it, CSRF risk, overrode the header) | Cookie source removed. Query-string token stays for `/authHub` and `/courseHub` only |
| 5 | PayOS webhook read an unbounded body | 64 KB limit (413) |
| 6 | Thumbnails accepted pdf/zip/mp4 | `ValidateImage`: real JPEG/PNG only, 10 MB |
| 7 | Enums were numbers in some DTOs and names in others | `[JsonConverter(JsonStringEnumConverter)]` on every public enum (input still accepts numbers) |
| 8 | Lists had different shapes (`IEnumerable` vs `PagedResult`), orders used `page`, an empty order list was a 404 | Orders, enrollments, complaints and reviews return `PagedResult` (`items`, `pageIndex`, `pageSize`, `totalItems`, ...); orders use `pageIndex` (default size 10) and an empty list is `200`; stable ordering of unpaid orders |
| 9 | `ValidationBehavior` repeated every error once per validator | One validation context per validator |

Tests added for all of the above (unit + integration). Last full run before stopping: see the end of the session; `AccessControlTests`, `VideoUploadFlowTests`, `PagingContractTests` are the new integration classes.

## Not done yet

1. **README**: document the new contracts (paging params, string enums, upload rules, Student-only orders).
2. Not re-read in this pass (reviewed in earlier rounds only): `AuthController`/`UserController` details, `HubNotificationService`, PayOS webhook handler and signature verifier, background services, DB indexes.
3. `Npgsql.EnableLegacyTimestampBehavior` is still on in `Program.cs` (tech debt: DateTime kinds are converted silently).
4. Idea: optional `TotalChunks` on `complete-upload`, so a missing *last* chunk is detected too (gaps in the middle already are).

## Things the frontend developer must know (contract notes)

- Success body: `{ isSuccess, statusCode, message, data }`. Errors are RFC 7807 `ProblemDetails`; validation errors add `errors: { "PropertyName": ["message"] }` (**PascalCase keys**). A few controller-level errors still use the `ApiResponse` shape.
- `OrderStatus`: `Created` = awaiting payment, **`Pending` = paid**, `Cancelled`.
- After PayOS the API redirects the browser to `{PayOS:FrontendUrl}/student?payment=success|cancelled`. If the client is a mobile app, decide on a deep link before building it.
- Course creation is `multipart/form-data` with indexed fields (`Chapters[0].Lessons[0].Quizzes[1].Answer.Options[0]`). A True/False quiz needs only `Answer.Type=3` and `Answer.TrueOrFalse`.
- Video upload: `POST /api/courses/upload-chunk` (fields `UploadId` = a GUID, `Index` from 0, `Chunk`), then `POST /api/courses/complete-upload` (`UploadId`, `Extension`). The first chunk must start like an mp4/mov/webm/mkv file. The returned `url` goes into the lesson `VideoUrl`.
- Swagger is off in Production by default: set `Swagger__Enabled=true` on the deployed API to get it.
- Render needs (at least): `CorsSettings__AllowedOrigins__0`, the connection string, `JwtSettings__SecretKey` (>= 32 chars), PayOS keys, email settings, `Admin__Email` / `Admin__Password` for the first admin.
- Access tokens carry `iat`; after a password change, password reset or "log out everywhere" old access tokens get `401` immediately.
