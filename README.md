# 📚 Education Platform - Backend (API)

![.NET Version](https://img.shields.io/badge/.NET-10.0-512bd4?style=flat-square&logo=dotnet)
![Database](https://img.shields.io/badge/Database-PostgreSQL-336791?style=flat-square&logo=postgresql)
![Architecture](https://img.shields.io/badge/Architecture-Clean_Architecture-blue?style=flat-square)

Chào mừng bạn đến với repository Backend của **Education Platform** - một nền tảng quản lý giáo dục hiện đại, tối ưu cho việc học tập và giảng dạy trực tuyến. Dự án được xây dựng dựa trên các tiêu chuẩn công nghiệp hiện đại, tích hợp xử lý media và các hệ thống thanh toán tự động.

## 🌟 Tính Năng Chính

Dự án bao gồm các module quản lý cốt lõi:

- **Quản Lý Khóa Học (Course Management):** Quản lý Chương (Chapter), Bài học (Lesson), Tài liệu (Material), Bài tập (Assignment) và Quản lý Chính sách.
- **Quản Lý Học Thuật (Academic Management):** Quản lý Môn học (Subject) và Hệ thống chấm điểm (Grading).
- **Media:** Upload video theo từng chunk (có giới hạn kích thước/số chunk và gắn với người upload), lưu local hoặc Cloudinary. Video lưu trên server **không công khai**: chỉ truy cập được qua link có chữ ký và hạn dùng (xem mục *Video được bảo vệ*).
- **Thông báo:** thông báo trong app (lưu DB, đẩy realtime qua SignalR `courseHub` và gửi kèm email) cho duyệt khoá học, khoá học mới chờ duyệt, khiếu nại.
- **Thanh Toán (Payment):** Tích hợp cổng thanh toán **PayOS**: webhook/redirect có xác thực chữ ký, xử lý idempotent, tự huỷ đơn hết hạn và hoàn lại coupon, đơn 0đ ghi danh ngay không qua PayOS.
- **Bảo Mật:** Hệ thống xác thực và phân quyền dựa trên **JWT (JSON Web Token)**.
- **Thông Báo:** Hệ thống thông báo thời gian thực thông qua **SignalR**.
- **Email:** Gửi thông báo và xác nhận qua Gmail SMTP.
- **Observability:** Structured logging với **Serilog**, correlation ID theo từng request, Health Check tách riêng liveness (`/healthz`) và readiness (`/readiness`, kiểm tra DB), và xuất trace/metric qua **OpenTelemetry (OTLP)** khi cấu hình.

## 🏗️ Kiến Trúc Hệ Thống (Clean Architecture)

Dự án tuân thủ nghiêm ngặt mô hình **Clean Architecture** nhằm đảm bảo tính linh hoạt, dễ bảo trì và mở rộng:

1.  **Domain:** Chứa các Entity, Value Object, Aggregate Root và Domain Logic lõi.
2.  **Application:** Chứa các Use Cases, Interfaces, DTOs và Commands/Queries (mediator tự viết ở `Domain/Mediation` + `Application/Dispatching`, cùng API với MediatR 12).
3.  **Infrastructure:** Triển khai các interface từ Application (Database Persistence, External Services như PayOS).
4.  **API:** Lớp Presentation cung cấp các RESTful API endpoints.

## 🛠️ Công Nghệ Sử Dụng

| Công nghệ                 | Mục đích                             |
| :------------------------ | :------------------------------------ |
| **.NET 10.0**             | Framework chính cho Backend           |
| **Entity Framework Core** | ORM để giao tiếp với Database         |
| **PostgreSQL**            | Cơ sở dữ liệu quan hệ                 |
| **Mediator nội bộ**       | Thực hiện mô hình CQRS (thay MediatR, từ v13 có phí) |
| **Mapperly**              | Ánh xạ Entity → DTO sinh code lúc build (thiếu thuộc tính = lỗi build) |
| **SignalR**               | Truyền thông thời gian thực           |
| **PayOS**                 | Cổng thanh toán                       |
| **Serilog**               | Structured logging (console + file)   |
| **Docker**                | Đóng gói & triển khai                 |

## 🚀 Hướng Dẫn Cài Đặt

### 📋 Yêu Cầu Hệ Thống

- [.NET SDK 10.0](https://dotnet.microsoft.com/download/dotnet/10.0)
- [PostgreSQL](https://www.postgresql.org/downloads/)

### ⚙️ Cấu Hình

1.  **Clone repository:**

    ```bash
    git clone https://github.com/Lolisuki18/EducationPlatformBE.git
    cd EducationPlatform
    ```

2.  **Cấu hình file `appsettings.json`:**
    Tạo file `src/API/appsettings.json` từ file `src/API/appsettings.Example.json` và cập nhật các thông tin sau:
    - `ConnectionStrings`: Thông tin kết nối PostgreSQL.
    - `PayOS`: Thông tin API Key từ trang quản trị PayOS. **Bắt buộc** (ứng dụng kiểm tra lúc khởi động và từ chối chạy nếu thiếu).
    - `CorsSettings:AllowedOrigins`: Danh sách origin của frontend. **Bắt buộc ở Production**.
    - `EmailSettings`: Cấu hình tài khoản gửi mail.
    - `JwtSettings:SecretKey`: **Bắt buộc tối thiểu 32 ký tự** (256-bit). Ứng dụng sẽ từ chối khởi động nếu key ngắn hơn mức này. Có thể tạo nhanh bằng:
      ```bash
      openssl rand -base64 48
      ```

3.  **Cập nhật Database:**
    Mặc định ứng dụng tự migrate + seed khi khởi động (có khoá advisory của PostgreSQL nên nhiều instance khởi động cùng lúc vẫn an toàn). Cũng có thể chạy thủ công:
    ```bash
    dotnet ef database update --project src/Infrastructure --startup-project src/API
    ```
    Khi triển khai nhiều instance, nên tách migration ra thành một bước riêng và tắt auto-migrate trên các instance phục vụ traffic:
    ```bash
    dotnet API.dll --migrate        # chạy migration + seed rồi thoát (init container / release step)
    # và đặt Database__AutoMigrate=false cho các instance chạy API
    ```

### ▶️ Chạy Dự Án

```bash
dotnet run --project src/API
```

Sau khi khởi chạy, bạn có thể truy cập Swagger UI tại: `https://localhost:7025/swagger` (hoặc cổng cấu hình tương ứng).

Health check endpoints (dùng cho container orchestration):

- `GET /healthz` — liveness: tiến trình còn sống (không kiểm tra dependency, nên DB chập chờn không làm container bị restart).
- `GET /readiness` — readiness: kết nối được tới database, an toàn để nhận traffic.

### 🎬 Video được bảo vệ

File trong `Storage/videos` không còn phục vụ công khai. `GET /media/videos/...` cần `?exp=...&sig=...` hợp lệ, nếu không trả 403. Link này được API tự cấp:

- `GET /api/enrollments/{id}` (học viên đã ghi danh hoặc admin): mọi `videoUrl` lưu trên server được thay bằng link có chữ ký, sống `Media:UrlLifetimeMinutes` phút (mặc định 240).
- `GET /api/courses/{id}` cho admin / giáo viên chủ khoá: tương tự.
- Video ngoài (https://…, ví dụ YouTube) giữ nguyên.
- Video upload lên **Cloudinary** được lưu với kiểu phân phối `authenticated`, nên URL gốc không xem được. API đổi nó thành link đã ký (`/video/authenticated/s--chữ-ký--/...`) mỗi khi trả `videoUrl` cho người được phép xem. Link ký chỉ có chữ ký, **không tự hết hạn**, trừ khi tài khoản Cloudinary bật add-on *Token-based authentication* và bạn đặt `Media:CloudinaryTokenKey`: khi đó link kèm token và hết hạn sau `Media:UrlLifetimeMinutes`.
  - Ảnh và tài liệu (PDF…) trên Cloudinary vẫn công khai.
  - Video đã upload **trước đây** là kiểu `upload` (công khai) và không tự đổi. Muốn bảo vệ chúng, đổi kiểu trong Cloudinary (Admin API `rename` với `to_type=authenticated`, public_id giữ nguyên) rồi sửa `video/upload/` thành `video/authenticated/` trong cột `VideoUrl`.
  - Chưa chạy thử với tài khoản Cloudinary thật: phần ký link được test offline, còn upload/xoá/phát lại cần kiểm tra một lần trên tài khoản của bạn.
- Khoá ký lấy từ `Media:SigningKey`, để trống thì suy ra từ `JwtSettings:SecretKey`. Link `videoUrl` của giáo viên nhập vào chỉ được là đường dẫn trong storage hoặc `https://`; đặt `Media:AllowedExternalHosts` để giới hạn thêm domain.

### 📜 Phân trang cursor cho đánh giá

`GET /api/v1/courses/{courseId}/reviews/feed?limit=&cursor=` trả `items` và `nextCursor` (null khi hết; xem `CursorPage` trong Swagger). Truyền lại `nextCursor` để lấy trang kế tiếp; ổn định khi có đánh giá mới được thêm và không tốn `OFFSET`. Endpoint đánh số trang cũ vẫn dùng được.

### 💸 Thanh toán trùng & hoàn tiền (admin)

Khi PayOS báo thanh toán cho đơn đã trả, hệ thống ghi một `DuplicatePayment` thay vì chỉ ghi log. Admin xử lý qua `GET /api/v2/admin/payments/duplicates?status=` và `POST .../duplicates/{id}/refund` (đã hoàn tiền, `note` = mã giao dịch) hoặc `POST .../duplicates/{id}/dismiss` (không cần hoàn, `note` = lý do). Metric `education_payments_duplicates_total` và cảnh báo tương ứng trỏ tới endpoint này.

### 📈 Giám sát (Prometheus + Grafana)

```powershell
docker compose -f docker-compose.yml -f deploy/monitoring/docker-compose.monitoring.yml up -d
```

Grafana http://localhost:3001 (dashboard *Education Platform* đã được provision), Prometheus http://localhost:9090.

Cùng stack này có **trace và log tập trung**: API gửi OTLP tới collector, collector chuyển metric → Prometheus, trace → Tempo, log → Loki. Mỗi request là một trace gồm span HTTP, một span cho mỗi command/query (tên request, ví dụ `LoginCommand`) và một span cho mỗi câu SQL. Log mang sẵn `trace_id`, nên trong Grafana *Explore* có thể nhảy từ log sang trace và ngược lại. Header `X-Correlation-Id` (nếu client gửi, hoặc server tự sinh) có ở log (`CorrelationId`), ở response và ở span (`correlation.id`): tìm trace trong Tempo bằng `{ span.correlation.id = "..." }`. Chỉ bật khi đặt `OpenTelemetry:OtlpEndpoint`; log ghi cả ra console như cũ. Lưu ý log của EF Core ở mức Information khá nhiều (mỗi câu SQL): ở production nên đặt `Serilog:MinimumLevel:Override:Microsoft.EntityFrameworkCore` = `Warning`. Luật cảnh báo ở `deploy/monitoring/prometheus-alerts.yml` (14 luật, kiểm bằng `promtool` và test `MonitoringContractTests`). Alertmanager/kênh nhận cảnh báo chưa được cấu hình: cần nối vào hệ thống thông báo của bạn.

### 🔥 Load test (k6)

```powershell
docker compose -f docker-compose.yml -f loadtests/docker-compose.loadtest.yml up --build -d
./loadtests/run.ps1 login
./loadtests/run.ps1 webhook -Env RATE=100,DURATION=60s
./loadtests/run.ps1 checkout -Env VUS=25
./loadtests/run.ps1 browse -Env RATE=300,DURATION=30s   # khách vào xem danh sách/chi tiết khoá học, đánh giá
```

Overlay load test tắt rate limit và dùng cổng thanh toán giả (`PayOS__UseFakeGateway=true`, **bị từ chối khi chạy Production**). Chỉ dùng cho môi trường dev. Ba kịch bản (`loadtests/k6/`) đều có ngưỡng pass/fail. Lần chạy đầu sau khi khởi động container có thể chậm hơn nhiều vì chưa warm-up.

Kết quả tham khảo (máy dev, một instance, Docker Desktop): kịch bản `browse` 400 req/s chạy ổn với p95 dưới 10 ms nhờ output cache của các endpoint công khai; **tắt cache** (`OutputCache__Enabled=false`) thì cùng tải làm API quá tải (p95 ~2,6 s, mất hàng nghìn iteration), tức là cache đang gánh phần lớn tải đọc và truy vấn danh sách khoá học là điểm nghẽn nếu cache bị bỏ qua (ví dụ người dùng admin/giáo viên không được cache). Chưa cần HybridCache/Redis cache ở quy mô này; hãy đo lại bằng `browse` trước khi thêm.

Lưu ý khi đọc kết quả trên Docker Desktop (Windows/WSL2): đồng hồ của máy ảo Docker có thể lệch vài chục giây so với máy thật và nhảy lại khi đồng bộ, khiến k6 báo `max` khoảng 1m12s (thậm chí `min` âm) dù server không hề chậm (log API không có request nào quá vài giây). Hãy nhìn p95/p99 và `http_req_failed`, không nhìn `max`. Chạy nightly trên GitHub Actions (`.github/workflows/load-test.yml`) không gặp lỗi này.

### 🔔 Thông báo

`GET /api/notifications?unreadOnly=&pageIndex=&pageSize=`, `GET /api/notifications/unread-count`, `POST /api/notifications/{id}/read`, `POST /api/notifications/read-all`. Thông báo mới cũng được đẩy realtime tới mọi kết nối `/courseHub` của người nhận qua sự kiện `Notification`. Tắt email đi kèm bằng `Notifications:EmailEnabled=false`. Thông báo tự xoá sau `Retention:NotificationDays` ngày.

### 🔐 Quên mật khẩu & đổi mật khẩu

- `POST /api/auth/forgot-password` `{ "email" }`: gửi mã 6 số (hiệu lực 10 phút, chỉ lưu dạng băm, gửi lại cách nhau ≥ 60 giây). Luôn trả `202` với cùng một nội dung dù email có tồn tại hay không, để không lộ ai đã đăng ký. Chỉ tài khoản đã xác thực, đang hoạt động mới nhận được mã.
- `POST /api/auth/reset-password` `{ "email", "otp", "newPassword" }`: đặt mật khẩu mới bằng mã trên. Mã dùng một lần; đoán sai nhiều lần thì khoá theo email một thời gian. Thành công thì **đăng xuất mọi thiết bị**.
- `POST /api/auth/change-password` `{ "currentPassword", "newPassword" }` (cần đăng nhập): đổi mật khẩu, đăng xuất các thiết bị khác và trả token mới cho thiết bị đang dùng. Nhập sai mật khẩu hiện tại nhiều lần thì bị khoá tạm.
- Mỗi lần kết thúc mọi phiên (đổi / đặt lại mật khẩu, đăng xuất mọi thiết bị, phát hiện dùng lại refresh token, xoá tài khoản) cả **access token đã cấp trước đó cũng bị từ chối ngay** (`401`), không đợi hết hạn: access token mang thời điểm cấp (`iat`) và bị so với cột `Users.TokensValidFrom`. Chỉ so theo giây, nên token cấp trong cùng giây với thao tác vẫn được chấp nhận (token mới của `change-password` cần điều đó). Endpoint `refresh-token` và `logout` được miễn kiểm tra này để client luôn tự phục hồi được.
- Chủ tài khoản nhận email "Your password was changed" sau mỗi lần đổi hoặc đặt lại mật khẩu, để biết nếu không phải mình làm.

### 🛡️ Sự kiện bảo mật

Các sự kiện sau được ghi log có cấu trúc (`Security event {SecurityEvent}`, mức Warning cho thất bại, email luôn được che) và đếm bằng metric `education.security.events` với tag `event`: `login_failed`, `login_locked_out`, `login_succeeded`, `password_reset_requested`, `password_reset_completed`, `password_reset_failed`, `password_changed`, `password_change_failed`, `account_deleted`, `account_deleted_by_admin`, `account_deletion_refused`, `all_sessions_revoked`. Có thể đặt cảnh báo trên đột biến của `login_failed` / `login_locked_out` (cùng `education.auth.lockouts` và `education.auth.refresh_token_replays` có sẵn). Chỉ tính các lần ứng dụng từ chối, không tính lỗi hạ tầng.

### 🔒 Dữ liệu cá nhân (xuất dữ liệu & xoá tài khoản)

- `GET /api/user/me/export`: tải bản sao dữ liệu của chính mình (hồ sơ, ghi danh, đơn hàng, đánh giá, khiếu nại, thông báo, khoá học đang dạy) dưới dạng JSON. Không bao giờ có hash mật khẩu, mã OTP hay token.
- `DELETE /api/user/me` (body `{ "password": "..." }`): người dùng tự xoá tài khoản, phải nhập lại mật khẩu. `DELETE /api/user/{id}` (admin): xoá theo yêu cầu của người khác. Cả hai giới hạn 5 lần / 10 phút.
- Đây là **ẩn danh hoá, không xoá dòng**: đơn hàng, ghi danh và đánh giá vẫn trỏ tới người dùng nên dòng `Users` được giữ lại nhưng email, số điện thoại, tên, giới thiệu, mã OTP bị xoá (email/sđt được giải phóng, đăng ký lại bằng chính chúng được), mật khẩu bị thay bằng giá trị ngẫu nhiên, mọi phiên đăng nhập bị thu hồi. Thông báo của người đó bị xoá, các dòng audit cũ chứa email/sđt cũng bị xoá và audit mới không còn ghi các trường này.
- Không cho xoá khi: còn đơn đang chờ thanh toán, giáo viên còn khoá học đã xuất bản (admin phải gỡ trước), hoặc là admin cuối cùng (HTTP 409).
- Còn được giữ lại có chủ đích: đơn hàng (nghĩa vụ kế toán), nội dung đánh giá và khiếu nại (hiển thị dưới tên "Deleted user").

### 📚 Phiên bản nội dung khóa học

Nội dung khóa (chương, bài, quiz, tài liệu, bài tập) được chia thành các **phiên bản**. Bản đang bán không bao giờ bị sửa trực tiếp; giáo viên sửa trên bản nháp:

1. `POST /api/courses/{id}/draft` tạo bản nháp (bản sao của bản đang bán), khóa vẫn bán bình thường.
2. Sửa bằng các endpoint trong `CourseContentController` (`/api/courses/{id}/chapters`, `/lessons`, `/quizzes`, `/materials`, `/assignments`, `PUT .../price`). Thông tin mô tả chỉ đổi được trước khi khóa được duyệt lần đầu; giá đổi được bất cứ lúc nào.
3. `POST /api/courses/{id}/submit` nộp duyệt. Admin duyệt đạt thì bản nháp thành bản đang bán, bản cũ thành `Superseded`; bị từ chối thì khóa đang bán không bị ảnh hưởng, giáo viên sửa tiếp và nộp lại.

Học viên được ghim vào phiên bản lúc ghi danh nên tiến độ không đổi khi giáo viên phát hành bản mới. `GET /api/enrollments/{id}` trả `newerVersionAvailable`; `GET /api/enrollments/{id}/upgrade` cho xem trước sẽ giữ/mất gì (bài bị xóa, bài mới, bài phải làm lại, tỷ lệ hoàn thành sau khi chuyển) mà không đổi gì; học viên chủ động gọi `POST /api/enrollments/{id}/upgrade` để chuyển sang bản đang bán, tiến độ ở phần hai bản cùng có được giữ, phần bị xóa thì bỏ, tỷ lệ hoàn thành tính lại theo bản mới. Quiz đổi đáp án đúng ở bản mới thì kết quả cũ bị bỏ và bài học chứa nó phải làm lại (đổi chữ hay đổi lựa chọn thì giữ). Admin (và giáo viên của khóa) xem khác biệt giữa hai phiên bản bằng `GET /api/courses/{id}/versions/diff` (mặc định: bản đang chờ duyệt so với bản đang bán; tham số `from`, `to` để chọn bản). Giáo viên bỏ bản nháp bằng `DELETE /api/courses/{id}/draft` (bản đang bán không đổi, file chỉ bản nháp dùng bị xóa). Khi bản mới được duyệt, học viên đang học dở nhận thông báo; học viên chưa bắt đầu được job nền chuyển thẳng sang bản mới. Admin xem số liệu phiên bản (chờ duyệt, thời gian duyệt trung bình, tỷ lệ bị từ chối, học viên còn ở bản cũ) ở `GET /api/courses/versions/stats`. Job nền cũng xóa file upload cũ hơn 7 ngày không còn lesson, tài liệu, ảnh bìa hay khiếu nại nào dùng (chỉ storage cục bộ, bỏ qua `temp/` và `.txt`). Khi khóa đang bán, giáo viên vẫn sửa được tiêu đề, mô tả, ảnh bìa... nhưng thay đổi chỉ nằm trong bản nháp (`pendingDetails` của version), người mua vẫn thấy bản cũ cho đến khi admin duyệt; admin thấy các thay đổi này ở `GET /api/courses/{id}/versions/diff`; ảnh bìa cũ bị xóa sau khi duyệt nếu không còn nơi nào dùng. Số liệu duyệt chỉ tính các lần admin quyết định thật (`ReviewedAt`/`ReviewApproved`). Job quét file mồ côi mặc định chỉ chạy thử (`Storage:UnattachedSweepMode` = `DryRun`, ghi log những file sẽ xóa); đặt `Delete` để xóa thật, `Off` để tắt, `Storage:UnattachedSweepDays` chỉnh tuổi file (mặc định 7). Giáo viên có thể quay lại một bản cũ còn tồn tại (còn học viên đang học) bằng `POST /api/courses/{id}/draft?basedOn={versionId}`. Job nền chạy trên một instance tại một thời điểm (khóa advisory của PostgreSQL). Preview/diff trả DTO riêng (`UpgradePreviewDTO`, `CourseVersionDiffDTO`). Mọi thay đổi trên bản nháp đều có trong bảng `AuditLog` (ai sửa, giá trị cũ/mới). Giáo viên xem thống kê học tập của từng khóa ở `GET /api/statistics/teacher/courses/{courseId}/learning`: số học viên, tỷ lệ hoàn thành, từng bài (bao nhiêu người học, bao nhiêu người xong), từng câu quiz (tỷ lệ đúng, số lần thử trung bình), cùng danh sách bài bị bỏ nhiều nhất và quiz khó nhất. Học viên còn ở bản cũ vẫn được tính vào bài tương ứng của bản đang bán. Ảnh bìa đổi bằng `PUT /api/courses/{id}/thumbnail` (multipart, trường `file`, chỉ trước khi duyệt lần đầu). Các endpoint sửa nội dung nhận header `If-Match: <revision>` (lấy từ `versions[].revision` của chi tiết khóa hoặc `ETag` của lần sửa trước); sai revision thì 409. Video/tài liệu bị xóa hoặc thay trong bản nháp được xóa khỏi storage ngay nếu không phiên bản nào còn dùng. `CourseVersionCleanupService` mỗi 24 giờ xóa các bản `Superseded` không còn học viên nào ghim, cùng các file video/tài liệu mà không phiên bản nào còn dùng.

### 🔀 Phiên bản API

Mọi endpoint truy cập được qua `/api/...` (như trước đây, = v1), `/api/v1/...` và `/api/v2/...`. Swagger có hai tài liệu: `/swagger/v1/swagger.json` và `/swagger/v2/swagger.json`.

**v2 khác v1 ở đúng hai điểm** (còn lại giữ nguyên để chuyển đổi dễ):

| | v1 | v2 |
|---|---|---|
| Đơn hàng đã thanh toán | `status: "Pending"` (tên cũ, giữ để không phá client) | `status: "Paid"` |
| Lỗi do controller tự trả (403 ở `/academic/grades`, 400 chữ ký PayOS return) | envelope `ApiResponse` (`isSuccess:false`) | RFC 9457 `application/problem+json`, giống mọi lỗi khác |

Bộ lọc `?status=` của danh sách đơn hàng nhận cả `Pending` lẫn `Paid` ở cả hai phiên bản. Giá trị lưu trong DB không đổi (số 2), nên không có migration.

**Hợp đồng OpenAPI**: hai tài liệu được commit tại `EducationPlatform/tests/IntegrationTests/Contracts/openapi.v1.json` và `openapi.v2.json`. Integration test so sánh tài liệu sinh ra với bản đã commit, nên đổi/xóa một endpoint hoặc trường mà không chủ ý sẽ làm test đỏ. Khi thay đổi là cố ý: đặt `UPDATE_OPENAPI_SNAPSHOTS=1`, chạy `OpenApiContractTests` một lần, xem diff rồi commit. Sinh client từ hợp đồng này (không cần chạy server): `./scripts/generate-api-client.ps1 -Version v2` (TypeScript, dùng `openapi-typescript`; Flutter dùng `openapi-generator-cli -g dart-dio -i <file>`). Script sinh client chưa được chạy thử trong repo này.

### 🐳 Chạy toàn bộ môi trường dev bằng Docker Compose

```bash
docker compose up --build
```

Khởi động PostgreSQL, API (http://localhost:8080, Swagger ở trang gốc) và **Mailpit** (http://localhost:8025): mọi email (mã OTP, thông báo) rơi vào hộp thư giả này nên không cần cấu hình SMTP. Có dữ liệu demo và tài khoản admin `admin@example.com` / `Admin-dev-only-1`. Đổi giá trị bằng file `.env` (xem `.env.example`). **Chỉ dùng cho phát triển.**

### 🐳 Chạy bằng Docker

```bash
docker build -t education-platform-be .
docker run -p 8080:8080 --env-file .env education-platform-be
```

Image dùng nền `aspnet:10.0-noble-chiseled` (không shell, không curl, chạy bằng user `app`). `HEALTHCHECK` chạy `dotnet API.dll --healthcheck`: ứng dụng tự gọi `/healthz` của chính nó và thoát với mã 0/1.

Khi chạy sau reverse proxy / load balancer (nginx, Traefik, ...) phải khai báo proxy tin cậy để rate limit và HTTPS redirect thấy đúng IP/scheme của client:

```
ForwardedHeaders__TrustAll=true                 # chỉ khi app chỉ truy cập được qua proxy (mạng Docker nội bộ)
# hoặc liệt kê cụ thể
ForwardedHeaders__KnownProxies__0=10.0.0.5
ForwardedHeaders__KnownNetworks__0=172.16.0.0/12
```

Production cũng cần `CorsSettings__AllowedOrigins__0=https://app.example.com`.

### 🚢 Triển khai production

`docker-compose.prod.yml` + `deploy/Caddyfile` là bộ triển khai một máy: **Caddy** (TLS tự động bằng Let's Encrypt) → API (scale được) → PostgreSQL, Redis. Khác môi trường dev: image lấy từ registry (CI đã build + quét), **mọi bí mật bắt buộc phải điền** (thiếu là compose từ chối chạy), chỉ Caddy mở cổng, không có demo data / Swagger / mail catcher, và **migration chạy bằng job riêng** (`migrate`: `dotnet API.dll --migrate`) trước khi API khởi động, API chạy với `Database__AutoMigrate=false`.

```powershell
cp .env.prod.example .env.prod   # điền đủ giá trị
docker compose -f docker-compose.prod.yml --env-file .env.prod up -d
docker compose -f docker-compose.prod.yml --env-file .env.prod up -d --scale api=3   # nhiều instance
```

Triển khai bản mới: đặt `API_IMAGE=...:<git sha>` (không dùng `latest` để rollout lặp lại được) rồi chạy lại lệnh `up -d`; `migrate` chạy lại trước, nếu migration lỗi thì API cũ vẫn chạy. Caddy chỉ tin header `X-Forwarded-*` từ mạng nội bộ `172.29.0.0/24`. Đây là cấu hình mẫu cho một VPS; chưa được chạy thử trên server thật trong repo này.

### 💾 Sao lưu & khôi phục

Stack production có service `backup` (`deploy/backup/backup.sh`): mỗi `BACKUP_INTERVAL_SECONDS` (mặc định 1 ngày) chạy `pg_dump` định dạng custom, kiểm tra file đọc lại được rồi mới đổi tên thành `db-<thời gian>.dump`; kèm `storage-<thời gian>.tar.gz` (video, file đã upload). Giữ `BACKUP_KEEP_DAYS` ngày (mặc định 14) trong volume `backups`. Container báo *unhealthy* nếu lần backup thành công gần nhất cũ hơn 2 chu kỳ.

**Volume `backups` nằm cùng máy với database**: mất ổ đĩa là mất cả hai. Hãy sao chép nó ra nơi khác (object storage, máy khác) bằng công cụ của bạn, ví dụ `rclone` theo cron. Phần này không có sẵn vì cần tài khoản lưu trữ ngoài.

Backup chưa kiểm chứng thì chưa phải backup. Thử khôi phục vào một Postgres tạm (không đụng DB thật):

```powershell
docker run --rm -v backups:/b alpine ls /b          # xem các file
sh deploy/backup/restore-drill.sh path/to/db-XXXX.dump
```

Script dựng container Postgres tạm, `pg_restore`, kiểm số bảng/migration/user rồi xoá container; thoát mã 0 khi dữ liệu hợp lệ. Nên chạy định kỳ (mỗi tháng) và sau mỗi lần đổi hạ tầng. Khôi phục thật: `pg_restore --clean --if-exists --no-owner -d educationplatform db-XXXX.dump` trên DB đã dừng API. Đã thử drill trên bản dump của stack dev (29 bảng, 19 migration); chưa thử trên server production thật. Backup theo thời điểm (PITR/WAL) chưa có: mất tối đa một chu kỳ dữ liệu.

### 🧠 Redis (khi chạy nhiều instance)

Mặc định mỗi instance giữ trạng thái trong bộ nhớ, đủ cho một instance. Đặt `Redis__ConnectionString=host:6379` để chia sẻ giữa các instance:

- đếm đăng nhập sai / khóa tài khoản (`ep:login-failures:*`);
- vô hiệu hóa tức thì cache trạng thái tài khoản (khóa, đổi vai trò, đăng xuất mọi nơi) qua pub/sub;
- rate limit (`ep:rate:{policy}:{user|ip}`, cửa sổ cố định, một script Lua nguyên tử): giới hạn áp dụng cho cả cụm chứ không phải từng instance;
- backplane SignalR, để thông báo gửi từ instance này tới được người dùng đang kết nối instance khác.

**Redis sập thì sao?** Không ai bị từ chối chỉ vì Redis: rate limit, khóa đăng nhập và cache trạng thái tự rơi về bộ nhớ của từng instance (như khi chưa có Redis), ghi cảnh báo tối đa mỗi phút một dòng và tăng counter `education.redis.fallbacks{component=rate_limit|login_lockout|status_cache}` để đặt cảnh báo. Khi Redis trở lại, instance tự dùng lại nó.

Email không đi qua Redis: chúng nằm trong bảng `OutboxEmails` của PostgreSQL (bền vững, retry có backoff, nhiều instance không gửi trùng nhờ `FOR UPDATE SKIP LOCKED`). Cache báo cáo thống kê vẫn là bộ nhớ từng instance.
`docker compose` đã có sẵn dịch vụ Redis cho môi trường dev. Nếu cổng 8080 trên máy bị chiếm, đặt `API_PORT=8081` trong `.env`.

## 🔑 Biến Môi Trường (Environment Variables)

**Không bao giờ commit secrets vào Git.** Thay vào đó, hãy sử dụng biến môi trường hoặc CI/CD secrets.

| Biến                        | Mô tả                                          | Bắt buộc                     |
| :-------------------------- | :--------------------------------------------- | :--------------------------- |
| `TEST_DB_CONNECTION_STRING` | Chuỗi kết nối PostgreSQL cho Integration Tests | Khi chạy test                |
| `SEED_DEFAULT_PASSWORD`     | Mật khẩu mặc định khi seed tài khoản hệ thống  | Không (Mặc định: `18102004`) |

Các khoá cấu hình vận hành (đặt trong `appsettings.json` hoặc dạng biến môi trường `A__B`):

| Khoá                                  | Mặc định                | Ý nghĩa                                                                  |
| :------------------------------------ | :---------------------- | :----------------------------------------------------------------------- |
| `RateLimiting:Enabled`                | `true`                  | Bật/tắt rate limit (theo user, hoặc theo IP khi chưa đăng nhập)          |
| `Database:AutoMigrate`                | `true`                  | Tự migrate + seed lúc khởi động                                          |
| `Database:SeedDemoData`               | chỉ Development        | Seed user/khoá học/đơn hàng giả. **Không bật ở Production**              |
| `Admin:Email` / `Admin:Password`      | (trống)                 | Tài khoản admin đầu tiên, chỉ tạo khi chưa có admin nào (mật khẩu ≥ 8 ký tự, có chữ và số) |
| `Retention:*`                         | bật, 7 / 365 / 7 ngày   | Dọn refresh session hết hạn, audit log cũ, tài khoản không xác thực email |
| `JwtSettings:ExpiryMinutes`           | `60`                    | Thời hạn access token (cho phép số lẻ)                                   |
| `Media:*`                             | khoá suy ra từ JWT, 240 phút | Chữ ký video, thời hạn link, danh sách host ngoài được phép          |
| `Notifications:EmailEnabled`          | `true`                  | Gửi email kèm mỗi thông báo trong app                                    |
| `OutputCache:Enabled` / `PublicSeconds` | bật, 30 giây          | Cache GET công khai (danh sách khoá học, lớp, môn…) — **chỉ cho khách chưa đăng nhập** |
| `Caching:Enabled`                     | `true`                  | Cache 2 phút cho báo cáo thống kê (theo người dùng và tham số)           |
| `Swagger:Enabled`                     | chỉ Development         | Bật Swagger UI                                                           |
| `Security:UseHttpsRedirection`        | `true` ngoài Development | HTTPS redirect + HSTS                                                    |
| `Logging:File:Enabled`                | chỉ Development         | Ghi log ra file `logs/` (container nên chỉ log ra console)               |
| `Upload:MaxChunkBytes` / `MaxChunksPerUpload` / `MaxTotalBytesPerUpload` | 32MB / 2000 / 2GB | Giới hạn upload video theo chunk |
| `Orders:ExpiredOrderCleanupEnabled`   | `true`                  | Job huỷ đơn chưa thanh toán sau ~20 phút và hoàn lại coupon              |
| `OpenTelemetry:OtlpEndpoint`          | (trống = tắt)           | Địa chỉ OTLP collector để xuất trace + metric                            |

### Chạy Integration Tests cục bộ

Không cần cài PostgreSQL nếu máy có Docker: test tự dựng một container `postgres:16-alpine` (Testcontainers). Thứ tự ưu tiên: biến `TEST_DB_CONNECTION_STRING` → container Testcontainers (tắt bằng `TESTCONTAINERS_DISABLED=true`) → `ConnectionStrings:Test` trong `tests/IntegrationTests/appsettings.json`.


```bash
# Thiết lập biến môi trường trước khi chạy test
$env:TEST_DB_CONNECTION_STRING = "Host=localhost;Database=EducationPlatformDB_Test;Username=postgres;Password=<your_password>"
dotnet test EducationPlatform/tests/IntegrationTests
```

> **Tài khoản & mật khẩu:** hệ thống không còn tự tạo tài khoản mặc định. Ở Production hãy đặt `Admin__Email` + `Admin__Password` cho lần chạy đầu tiên. Nếu DB được seed bởi phiên bản cũ, tài khoản admin trong đó có mật khẩu mặc định đã bị lộ trong source: **đổi ngay**, ứng dụng sẽ ghi log mức Critical mỗi lần khởi động cho đến khi bạn đổi. Dữ liệu demo cũ (user `studentN@gmail.com`, khoá học, đơn hàng giả) cần được xoá thủ công.
>
> Chính sách mật khẩu: 8–72 byte, có ít nhất một chữ và một số. Mã OTP chỉ nằm trong email (DB lưu hash), gửi lại tối đa 1 lần/60 giây. Email được gửi nền qua hàng đợi có retry nên SMTP lỗi không làm chậm hay hỏng request.
>
> CI chạy unit test kèm coverage (tối thiểu 80% dòng cho Domain + Application, xem `.github/scripts/check-coverage.py`) rồi mới chạy integration test.

> **Lưu ý bảo mật:** File `appsettings.json` đã được thêm vào `.gitignore`. Chỉ sử dụng `appsettings.Example.json` làm template.

## 📝 Logging

Ứng dụng dùng **Serilog** để ghi log có cấu trúc:

- Console (khi chạy local/dev).
- File, xoay vòng theo ngày, lưu tại `logs/log-YYYYMMDD.txt` (giữ tối đa 14 ngày).

Mỗi request được gắn một `CorrelationId` (đọc từ header `X-Correlation-Id` nếu có, hoặc tự sinh) — được trả về trong response header và xuất hiện trong mọi dòng log của request đó, giúp truy vết log giữa các service/background task dễ dàng hơn.

## 🔄 CI/CD

- **`.github/workflows/dotnet-ci.yml`**: chạy trên mọi push/PR vào `main`, `develop`, `master`.
  - Job `build-and-test`: kiểm tra format, build, quét lỗ hổng NuGet, chạy toàn bộ test (unit + integration, có service PostgreSQL đi kèm), kiểm tra ngưỡng coverage.
  - Job `docker` (chạy sau khi test pass): build Docker image trên mọi PR (Dockerfile hỏng sẽ làm PR đỏ), quét bằng **Trivy** (fail khi có lỗ hổng CRITICAL/HIGH đã có bản vá), quét repo tìm secret/cấu hình không an toàn, xuất **SBOM** (CycloneDX, tải về ở phần artifact của run), kiểm tra `docker-compose.prod.yml` hợp lệ, và chỉ khi push vào `main` mới đẩy image lên Docker Hub (tag `latest` và tag theo commit SHA). Cần secret `DOCKERHUB_USERNAME`, `DOCKERHUB_TOKEN`.
- **`.github/dependabot.yml`**: mỗi tuần mở PR nâng NuGet (gộp minor/patch thành một PR), GitHub Actions và image Docker. Bỏ qua bản major của EF Core/ASP.NET/image .NET (app đang ở .NET 10 LTS).
- **`.github/workflows/load-test.yml`**: mỗi đêm (và chạy tay được) dựng stack với overlay load test rồi chạy 4 kịch bản k6; vượt ngưỡng p95/tỉ lệ lỗi thì run đỏ. Không chạy trên PR vì runner dùng chung nên số đo dao động, hãy xem theo xu hướng.
- **`.github/workflows/codeql.yml`**: quét bảo mật tĩnh (CodeQL) cho code C#.

> Lưu ý về phiên bản khóa học: `POST /api/courses/{id}/draft?basedOn={versionId}` tạo bản nháp từ một bản cũ để quay lại nội dung đó; chương, bài và quiz được khôi phục, nhưng **mô tả và ảnh bìa không** (chúng nằm trên khóa học, không thuộc phiên bản) nên bản nháp vẫn giữ mô tả/ảnh hiện tại. Job dọn dẹp nền dùng khoá advisory của PostgreSQL để chỉ chạy trên một instance; khoá này gắn với một connection nên **không dùng được qua PgBouncer ở chế độ transaction pooling** (dùng session pooling hoặc kết nối thẳng).
