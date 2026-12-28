# 📚 Education Platform - Backend (API)

![.NET Version](https://img.shields.io/badge/.NET-10.0-512bd4?style=flat-square&logo=dotnet)
![Database](https://img.shields.io/badge/Database-PostgreSQL-336791?style=flat-square&logo=postgresql)
![Architecture](https://img.shields.io/badge/Architecture-Clean_Architecture-blue?style=flat-square)

Repository backend của **Education Platform**, nền tảng quản lý giáo dục cho việc học và dạy trực tuyến. Dự án theo Clean Architecture, có xử lý media (upload chunk, video có chữ ký), thanh toán tự động qua PayOS, phiên bản hóa nội dung khóa học và bộ công cụ vận hành (logging, trace, metric, backup).

## Mục lục

- [Tổng quan](#tổng-quan): [tính năng](#-tính-năng-chính) · [kiến trúc](#️-kiến-trúc-hệ-thống) · [công nghệ](#️-công-nghệ-sử-dụng)
- [Cài đặt & chạy](#-hướng-dẫn-cài-đặt) · [Cấu hình & biến môi trường](#-cấu-hình--biến-môi-trường)
- Tính năng chi tiết: [Video được bảo vệ](#-video-được-bảo-vệ) · [Phân trang cursor](#-phân-trang-cursor-cho-đánh-giá) · [Thanh toán trùng](#-thanh-toán-trùng--hoàn-tiền-admin) · [Thông báo](#-thông-báo) · [Mật khẩu](#-quên-mật-khẩu--đổi-mật-khẩu) · [Sự kiện bảo mật](#️-sự-kiện-bảo-mật) · [Dữ liệu cá nhân](#-dữ-liệu-cá-nhân-xuất-dữ-liệu--xoá-tài-khoản) · [Phiên bản nội dung khóa học](#-phiên-bản-nội-dung-khóa-học) · [Phiên bản API](#-phiên-bản-api)
- Vận hành: [Docker](#-chạy-toàn-bộ-môi-trường-dev-bằng-docker-compose) · [Production](#-triển-khai-production) · [Backup](#-sao-lưu--khôi-phục) · [Redis](#-redis-khi-chạy-nhiều-instance) · [Giám sát](#-giám-sát-prometheus--grafana) · [Load test](#-load-test-k6) · [Logging](#-logging) · [CI/CD](#-cicd)
- [Chạy test](#chạy-integration-tests-cục-bộ) · [Trạng thái hiện tại & điểm cần lưu ý](#-trạng-thái-hiện-tại--điểm-cần-lưu-ý)

## 🌟 Tính Năng Chính

- **Quản lý khóa học:** Chương (Chapter), Bài học (Lesson), Tài liệu (Material), Bài tập (Assignment), Quiz, Chính sách; nội dung được chia **phiên bản** để sửa khi khóa đang bán (xem [Phiên bản nội dung khóa học](#-phiên-bản-nội-dung-khóa-học)).
- **Quản lý học thuật:** Môn học (Subject) và hệ thống chấm điểm (Grading).
- **Học tập:** nộp và chấm bài tập, chứng chỉ hoàn thành có mã kiểm tra công khai, thống kê học tập cho giáo viên.
- **Media:** upload video theo chunk (có giới hạn kích thước/số chunk, gắn với người upload), lưu local hoặc Cloudinary. Video trên server **không công khai**: chỉ truy cập qua link có chữ ký và hạn dùng.
- **Thanh toán:** tích hợp **PayOS**: webhook có xác thực chữ ký (redirect chỉ chuyển trang, không ghi nhận thanh toán), xử lý idempotent, tự huỷ đơn hết hạn và hoàn lại coupon, đơn 0đ ghi danh ngay không qua PayOS; học viên xin hoàn tiền, admin duyệt (xem [Hoàn tiền](#-hoàn-tiền-cho-học-viên)).
- **Bảo mật:** xác thực và phân quyền bằng **JWT**.
- **Thông báo:** lưu DB, đẩy realtime qua **SignalR** (`/courseHub`) và gửi kèm email (Gmail SMTP, đi qua hàng đợi `OutboxEmails` có retry), dùng cho duyệt khóa học, khóa mới chờ duyệt, khiếu nại.
- **Observability:** logging có cấu trúc (**Serilog**), correlation ID theo request, health check tách liveness (`/healthz`) và readiness (`/readiness`, kiểm tra DB và Redis nếu có cấu hình; Redis lỗi chỉ báo Degraded, không đưa instance ra khỏi vòng quay), trace/metric qua **OpenTelemetry (OTLP)** khi cấu hình.

## 🏗️ Kiến Trúc Hệ Thống

Dự án theo **Clean Architecture** để dễ bảo trì và mở rộng:

1. **Domain:** Entity, Value Object, Aggregate Root và logic lõi.
2. **Application:** Use case, interface, DTO, Command/Query (mediator tự viết ở `Domain/Mediation` + `Application/Dispatching`, cùng API với MediatR 12).
3. **Infrastructure:** triển khai interface của Application (persistence, dịch vụ ngoài như PayOS).
4. **API:** lớp Presentation cung cấp RESTful API.

Bức tranh tổng thể khi chạy:

```mermaid
flowchart LR
    Client[Web / Mobile client] -->|HTTPS REST + SignalR| API
    PayOS[PayOS] -->|webhook / redirect| API
    API --> PG[(PostgreSQL)]
    API -.->|tùy chọn: rate limit, khóa đăng nhập, backplane SignalR| Redis[(Redis)]
    API -->|SMTP, qua hàng đợi OutboxEmails| Mail[Gmail SMTP / Mailpit]
    API -->|upload / video có chữ ký| Storage[(Storage cục bộ hoặc Cloudinary)]
    API -->|OTLP| OTel[OTLP Collector]
    OTel --> Prom[Prometheus]
    OTel --> Tempo[Tempo]
    OTel --> Loki[Loki]
    Prom --> Grafana
    Tempo --> Grafana
    Loki --> Grafana
```

Production đặt **Caddy** (TLS tự động) phía trước API; xem [Triển khai production](#-triển-khai-production).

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

### 📋 Yêu cầu hệ thống

- [.NET SDK 10.0](https://dotnet.microsoft.com/download/dotnet/10.0)
- [PostgreSQL](https://www.postgresql.org/downloads/)

### ⚙️ Cấu hình

1.  **Clone repository:**

    ```bash
    git clone https://github.com/Lolisuki18/EducationPlatformBE.git
    cd EducationPlatform
    ```

2.  **Cấu hình file `appsettings.json`:**
    Tạo `src/API/appsettings.json` từ `src/API/appsettings.Example.json` và cập nhật (danh sách đầy đủ các khóa ở [Cấu hình & biến môi trường](#-cấu-hình--biến-môi-trường)):
    - `ConnectionStrings`: kết nối PostgreSQL.
    - `PayOS`: API key từ trang quản trị PayOS. **Bắt buộc** (ứng dụng kiểm tra lúc khởi động và từ chối chạy nếu thiếu).
    - `CorsSettings:AllowedOrigins`: danh sách origin của frontend. **Bắt buộc ở Production**.
    - `EmailSettings`: tài khoản gửi mail.
    - `JwtSettings:SecretKey`: **tối thiểu 32 ký tự** (256-bit), ngắn hơn thì ứng dụng từ chối khởi động. Tạo nhanh bằng:
      ```bash
      openssl rand -base64 48
      ```

3.  **Cập nhật Database:**
    Mặc định ứng dụng tự migrate + seed khi khởi động (có khoá advisory của PostgreSQL nên nhiều instance khởi động cùng lúc vẫn an toàn). Cũng có thể chạy thủ công:
    ```bash
    dotnet ef database update --project src/Infrastructure --startup-project src/API
    ```
    Khi triển khai nhiều instance, nên tách migration thành một bước riêng và tắt auto-migrate trên các instance phục vụ traffic:
    ```bash
    dotnet API.dll --migrate        # chạy migration + seed rồi thoát (init container / release step)
    # và đặt Database__AutoMigrate=false cho các instance chạy API
    ```

### ▶️ Chạy dự án

```bash
dotnet run --project src/API
```

Swagger UI: `https://localhost:7025/swagger` (hoặc cổng cấu hình tương ứng).

Health check (dùng cho container orchestration):

- `GET /healthz` — liveness: tiến trình còn sống (không kiểm tra dependency, nên DB chập chờn không làm container bị restart).
- `GET /readiness` — readiness: kết nối được tới database, an toàn để nhận traffic. Khi có `Redis:ConnectionString`, kiểm tra thêm Redis, nhưng Redis mất chỉ báo Degraded (vẫn 200) vì API vẫn chạy được, chỉ mất trạng thái dùng chung (khóa đăng nhập, rate limit phân tán).

## 🧩 Tính Năng Chi Tiết

### 🎬 Video được bảo vệ

File trong `Storage/videos` không phục vụ công khai. `GET /media/videos/...` cần `?exp=...&sig=...` hợp lệ, nếu không trả 403. Link này do API tự cấp:

- `GET /api/enrollments/{id}` (học viên đã ghi danh hoặc admin): mọi `videoUrl` lưu trên server được thay bằng link có chữ ký, sống `Media:UrlLifetimeMinutes` phút (mặc định 240).
- `GET /api/courses/{id}` cho admin / giáo viên chủ khoá: tương tự.
- Video ngoài (https://…, ví dụ YouTube) giữ nguyên.
- Video upload lên **Cloudinary** được lưu với kiểu phân phối `authenticated`, nên URL gốc không xem được. API đổi nó thành link đã ký (`/video/authenticated/s--chữ-ký--/...`) mỗi khi trả `videoUrl` cho người được phép xem. Link ký chỉ có chữ ký, **không tự hết hạn**, trừ khi tài khoản Cloudinary bật add-on *Token-based authentication* và bạn đặt `Media:CloudinaryTokenKey`: khi đó link kèm token và hết hạn sau `Media:UrlLifetimeMinutes`.
  - Ảnh và tài liệu (PDF…) trên Cloudinary vẫn công khai.
  - Video đã upload **trước đây** là kiểu `upload` (công khai) và không tự đổi. Muốn bảo vệ chúng, đổi kiểu trong Cloudinary (Admin API `rename` với `to_type=authenticated`, public_id giữ nguyên) rồi sửa `video/upload/` thành `video/authenticated/` trong cột `VideoUrl`.
- Khoá ký lấy từ `Media:SigningKey`, để trống thì suy ra từ `JwtSettings:SecretKey`. `videoUrl` giáo viên nhập chỉ được là đường dẫn trong storage hoặc `https://`; đặt `Media:AllowedExternalHosts` để giới hạn thêm domain.

### 📜 Phân trang cursor cho đánh giá

`GET /api/v1/courses/{courseId}/reviews/feed?limit=&cursor=` trả `items` và `nextCursor` (null khi hết; xem `CursorPage` trong Swagger). Truyền lại `nextCursor` để lấy trang kế tiếp; ổn định khi có đánh giá mới được thêm và không tốn `OFFSET`. Endpoint đánh số trang cũ vẫn dùng được.

### 💸 Thanh toán trùng & hoàn tiền (admin)

Khi PayOS báo thanh toán cho đơn đã trả, hệ thống ghi một `DuplicatePayment` thay vì chỉ ghi log. Admin xử lý qua `GET /api/v2/admin/payments/duplicates?status=` và `POST .../duplicates/{id}/refund` (đã hoàn tiền, `note` = mã giao dịch) hoặc `POST .../duplicates/{id}/dismiss` (không cần hoàn, `note` = lý do). Metric `education_payments_duplicates_total` và cảnh báo tương ứng trỏ tới endpoint này.

### 🔔 Thông báo

`GET /api/notifications?unreadOnly=&pageIndex=&pageSize=`, `GET /api/notifications/unread-count`, `POST /api/notifications/{id}/read`, `POST /api/notifications/read-all`. Thông báo mới cũng được đẩy realtime tới mọi kết nối `/courseHub` của người nhận qua sự kiện `Notification`. Tắt email đi kèm bằng `Notifications:EmailEnabled=false`. Thông báo tự xoá sau `Retention:NotificationDays` ngày.

### 🔐 Quên mật khẩu & đổi mật khẩu

- `POST /api/auth/forgot-password` `{ "email" }`: gửi mã 6 số (hiệu lực 10 phút, chỉ lưu dạng băm, gửi lại cách nhau ≥ 60 giây). Luôn trả `202` với cùng một nội dung dù email có tồn tại hay không, để không lộ ai đã đăng ký. Chỉ tài khoản đã xác thực, đang hoạt động mới nhận được mã.
- `POST /api/auth/reset-password` `{ "email", "otp", "newPassword" }`: đặt mật khẩu mới bằng mã trên. Mã dùng một lần; đoán sai nhiều lần thì khoá theo email một thời gian. Thành công thì **đăng xuất mọi thiết bị**.
- `POST /api/auth/change-password` `{ "currentPassword", "newPassword" }` (cần đăng nhập): đổi mật khẩu, đăng xuất các thiết bị khác và trả token mới cho thiết bị đang dùng. Nhập sai mật khẩu hiện tại nhiều lần thì bị khoá tạm.
- Mỗi lần kết thúc mọi phiên (đổi / đặt lại mật khẩu, đăng xuất mọi thiết bị, phát hiện dùng lại refresh token, xoá tài khoản), **access token đã cấp trước đó cũng bị từ chối ngay** (`401`), không đợi hết hạn: access token mang thời điểm cấp (`iat`) và bị so với cột `Users.TokensValidFrom`. Chỉ so theo giây, nên token cấp trong cùng giây với thao tác vẫn được chấp nhận (token mới của `change-password` cần điều đó). `refresh-token` và `logout` được miễn kiểm tra này để client luôn tự phục hồi được.
- Chủ tài khoản nhận email "Your password was changed" sau mỗi lần đổi hoặc đặt lại mật khẩu, để biết nếu không phải mình làm.
- Chính sách mật khẩu: 8–72 byte, có ít nhất một chữ và một số. Mã OTP chỉ nằm trong email (DB lưu hash), gửi lại tối đa 1 lần/60 giây. Email gửi nền qua hàng đợi có retry nên SMTP lỗi không làm chậm hay hỏng request.

### 🛡️ Sự kiện bảo mật

Các sự kiện sau được ghi log có cấu trúc (`Security event {SecurityEvent}`, mức Warning cho thất bại, email luôn được che) và đếm bằng metric `education.security.events` với tag `event`: `login_failed`, `login_locked_out`, `login_succeeded`, `password_reset_requested`, `password_reset_completed`, `password_reset_failed`, `password_changed`, `password_change_failed`, `account_deleted`, `account_deleted_by_admin`, `account_deletion_refused`, `all_sessions_revoked`. Có thể đặt cảnh báo trên đột biến của `login_failed` / `login_locked_out` (cùng `education.auth.lockouts` và `education.auth.refresh_token_replays` có sẵn). Chỉ tính các lần ứng dụng từ chối, không tính lỗi hạ tầng.

### 🔒 Dữ liệu cá nhân (xuất dữ liệu & xoá tài khoản)

- `GET /api/user/me/export`: tải bản sao dữ liệu của chính mình (hồ sơ, ghi danh, đơn hàng, đánh giá, khiếu nại, thông báo, khoá học đang dạy) dưới dạng JSON. Không bao giờ có hash mật khẩu, mã OTP hay token.
- `DELETE /api/user/me` (body `{ "password": "..." }`): người dùng tự xoá tài khoản, phải nhập lại mật khẩu. `DELETE /api/user/{id}` (admin): xoá theo yêu cầu của người khác. Cả hai giới hạn 5 lần / 10 phút.
- Đây là **ẩn danh hoá, không xoá dòng**: đơn hàng, ghi danh và đánh giá vẫn trỏ tới người dùng nên dòng `Users` được giữ lại nhưng email, số điện thoại, tên, giới thiệu, mã OTP bị xoá (email/sđt được giải phóng, đăng ký lại bằng chính chúng được), mật khẩu bị thay bằng giá trị ngẫu nhiên, mọi phiên đăng nhập bị thu hồi. Thông báo của người đó bị xoá, các dòng audit cũ chứa email/sđt cũng bị xoá và audit mới không còn ghi các trường này.
- Không cho xoá khi: còn đơn đang chờ thanh toán, giáo viên còn khoá học đã xuất bản (admin phải gỡ trước), hoặc là admin cuối cùng (HTTP 409).
- Giữ lại có chủ đích: đơn hàng (nghĩa vụ kế toán), nội dung đánh giá và khiếu nại (hiển thị dưới tên "Deleted user").

### 📚 Phiên bản nội dung khóa học

Nội dung khóa (chương, bài, quiz, tài liệu, bài tập) được chia thành các **phiên bản**. Bản đang bán không bao giờ bị sửa trực tiếp; giáo viên sửa trên bản nháp.

#### 1. Luồng của giáo viên và duyệt nội dung

1. `POST /api/courses/{id}/draft` tạo bản nháp (bản sao của bản đang bán); khóa vẫn bán bình thường. Thêm `?basedOn={versionId}` để bắt đầu từ một bản cũ còn tồn tại (còn học viên đang học), ví dụ để hoàn tác một bản phát hành lỗi.
2. Sửa bằng các endpoint trong `CourseContentController` (`/api/courses/{id}/chapters`, `/lessons`, `/quizzes`, `/materials`, `/assignments`, `PUT .../price`). Giá đổi được bất cứ lúc nào. Các endpoint này nhận header `If-Match: <revision>` (lấy từ `versions[].revision` của chi tiết khóa hoặc `ETag` của lần sửa trước); sai revision thì 409.
3. Khi khóa đang bán, giáo viên vẫn sửa được tiêu đề, mô tả, ảnh bìa (`PUT /api/courses/{id}/thumbnail`, multipart, trường `file`) nhưng thay đổi chỉ nằm trong bản nháp (`pendingDetails` của version): người mua vẫn thấy bản cũ cho đến khi admin duyệt. Ảnh bìa cũ bị xóa sau khi duyệt nếu không còn nơi nào dùng.
4. `POST /api/courses/{id}/submit` nộp duyệt. Admin duyệt đạt thì bản nháp thành bản đang bán, bản cũ thành `Superseded`; bị từ chối thì khóa đang bán không bị ảnh hưởng, giáo viên sửa tiếp và nộp lại.
5. `DELETE /api/courses/{id}/draft` bỏ bản nháp (bản đang bán không đổi, file chỉ bản nháp dùng bị xóa). Video/tài liệu bị xóa hoặc thay trong bản nháp được xóa khỏi storage ngay nếu không phiên bản nào còn dùng.

Admin (và giáo viên của khóa) xem khác biệt giữa hai phiên bản, kể cả thay đổi mô tả/ảnh bìa đang chờ, bằng `GET /api/courses/{id}/versions/diff` (mặc định: bản đang chờ duyệt so với bản đang bán; tham số `from`, `to` để chọn bản). Admin xem số liệu phiên bản (chờ duyệt, thời gian duyệt trung bình, tỷ lệ bị từ chối, học viên còn ở bản cũ) ở `GET /api/courses/versions/stats`; số liệu duyệt chỉ tính các lần admin quyết định thật (`ReviewedAt`/`ReviewApproved`). Mọi thay đổi trên bản nháp đều có trong bảng `AuditLog` (ai sửa, giá trị cũ/mới).

> **Giới hạn của rollback (`basedOn`):** chương, bài, quiz được khôi phục, nhưng **mô tả và ảnh bìa không**: chúng nằm trên khóa học chứ không thuộc phiên bản, nên bản nháp giữ mô tả/ảnh hiện tại.

#### 2. Học viên: ghim phiên bản và nâng cấp tiến độ

Học viên được ghim vào phiên bản lúc ghi danh nên tiến độ không đổi khi giáo viên phát hành bản mới.

- `GET /api/enrollments/{id}` trả `newerVersionAvailable`. Khi bản mới được duyệt, học viên đang học dở nhận thông báo; học viên chưa bắt đầu được job nền chuyển thẳng sang bản mới.
- `GET /api/enrollments/{id}/upgrade` xem trước sẽ giữ/mất gì (bài bị xóa, bài mới, bài phải làm lại, tỷ lệ hoàn thành sau khi chuyển) mà không đổi gì (DTO `UpgradePreviewDTO`).
- `POST /api/enrollments/{id}/upgrade`: học viên chủ động chuyển sang bản đang bán. Tiến độ ở phần hai bản cùng có được giữ, phần bị xóa thì bỏ, tỷ lệ hoàn thành tính lại theo bản mới.
- **Quiz:** đổi *đáp án đúng* ở bản mới thì kết quả cũ bị bỏ và bài học chứa nó phải làm lại; đổi chữ hay đổi lựa chọn thì giữ.

#### 3. Thống kê học tập cho giáo viên

`GET /api/statistics/teacher/courses/{courseId}/learning` (chỉ giáo viên của khóa; người khác nhận 404): số học viên, tỷ lệ hoàn thành, từng bài (bao nhiêu người học, bao nhiêu người xong), từng câu quiz (tỷ lệ đúng, số lần thử trung bình), cùng danh sách bài bị bỏ nhiều nhất và quiz khó nhất. Học viên còn ở bản cũ vẫn được tính vào bài tương ứng của bản đang bán (theo bài gốc `Source*ID`). Chỉ tính theo bản đang bán, chưa phân trang.

#### 4. Dọn dẹp file và phiên bản cũ (`CourseVersionCleanupService`)

Job nền chạy mỗi 24 giờ, **một instance tại một thời điểm** (khóa advisory PostgreSQL; xem [lưu ý PgBouncer](#-trạng-thái-hiện-tại--điểm-cần-lưu-ý)). Mỗi lượt:

1. Chuyển học viên chưa bắt đầu học sang bản đang bán.
2. Quét file upload mồ côi: file cũ hơn `Storage:UnattachedSweepDays` ngày (mặc định 7) mà không còn lesson, tài liệu, ảnh bìa hay khiếu nại nào dùng (chỉ storage cục bộ, bỏ qua `temp/` và `.txt`).
3. Xóa các bản `Superseded` không còn học viên nào ghim, cùng các file video/tài liệu mà không phiên bản nào còn dùng.

| Khóa | Giá trị | Ý nghĩa |
| :--- | :--- | :--- |
| `Storage:UnattachedSweepMode` | `DryRun` (mặc định) / `Delete` / `Off` | `DryRun` chỉ ghi log những file sẽ xóa; `Delete` xóa thật; `Off` tắt bước quét |
| `Storage:UnattachedSweepDays` | `7` | Tuổi tối thiểu của file trước khi bị coi là mồ côi |

### 📝 Nộp bài tập & chấm điểm

- Học viên gửi (hoặc thay, cho tới khi được chấm) bài làm bằng văn bản: `PUT /api/enrollments/{enrollmentId}/assignments/{assignmentId}/submission` `{ "content" }` (tối đa 10.000 ký tự). Chỉ nộp được bài tập thuộc **phiên bản khóa học học viên đang học**. Xem lại bài, điểm và nhận xét: `GET` cùng đường dẫn.
- Giáo viên của khóa xem bài đã nộp (bài chờ chấm lên đầu) bằng `GET /api/courses/{courseId}/submissions?ungradedOnly=&pageIndex=&pageSize=` và chấm bằng `POST /api/submissions/{id}/grade` `{ "score", "feedback" }` (điểm từ 0 tới `maxScore` của bài tập; chấm lại được). Học viên nhận thông báo khi được chấm; bài đã chấm thì không sửa được nữa.
- Chưa có: đính kèm file, và điểm bài tập chưa được tính vào tỷ lệ hoàn thành khóa học (chỉ việc đã nộp bài được dùng để xét cấp chứng chỉ).

Khi học viên chuyển sang bản mới của khóa, bài nộp đi theo sang bài tập tương ứng của bản mới (nhờ `SourceAssignmentID`, giống bài học và quiz). Bài nộp là văn bản cá nhân nên có trong bản xuất dữ liệu và bị xóa khi tài khoản bị xóa.

### 💬 Hỏi đáp theo bài

- Học viên của khóa hỏi dưới một bài của phiên bản mình đang học: `POST /api/courses/{courseId}/lessons/{lessonId}/questions` `{ "body" }` (tối đa 2.000 ký tự). Giáo viên của khóa trả lời, học viên hỏi được tiếp: `POST /api/questions/{id}/answers`. Bên kia nhận thông báo.
- `GET /api/courses/{courseId}/lessons/{lessonId}/questions?pageIndex=&pageSize=` (mới nhất trước, kèm các câu trả lời) cho giáo viên và học viên của khóa; người khác nhận 403.
- Cuộc hỏi đáp gắn với **bài học gốc** (`SourceLessonID`) nên học viên ở các phiên bản khác nhau thấy chung một cuộc trò chuyện và không mất khi giáo viên phát hành bản mới. Câu hỏi và trả lời của một người bị xóa khi tài khoản bị xóa, và có trong bản xuất dữ liệu.

**Kiểm duyệt và riêng tư.** `POST /api/courses/.../questions` nhận thêm `isPrivate` (chỉ giáo viên và người hỏi thấy). Giáo viên hoặc chính người hỏi gỡ câu hỏi bằng `POST /api/questions/{id}/hide` (không xóa hẳn; giáo viên vẫn thấy, gắn `isHidden`, và khôi phục bằng `POST /api/questions/{id}/restore`; câu hỏi đã gỡ không nhận trả lời mới). `PUT /api/questions/{id}/best-answer` `{ "answerID" }` (giáo viên hoặc người hỏi; `null` để bỏ chọn) đánh dấu câu trả lời giải quyết được vấn đề, hiện ở `bestAnswerID`. Gửi câu hỏi/trả lời giới hạn 10 lần/phút.

### 📣 Thông báo của giáo viên & trả lời đánh giá

- `POST /api/courses/{courseId}/announcements` `{ "title", "message" }` (giáo viên của khóa): thông báo cho mọi học viên của khóa (trong ứng dụng, và qua email khi `Notifications:EmailEnabled`). Mỗi khóa chỉ được thông báo một lần trong 10 phút, dù tiêu đề khác (409); người nhận được lưu và gửi theo lô (một lần lưu cho mỗi 500 học viên, email vào hộp thư đi bằng một lần lưu), không tốn một lượt DB cho mỗi học viên. Mọi thông báo của hệ thống (chấm bài, hoàn tiền, hỏi đáp...) cũng được gửi email theo cấu hình đó.
- `PUT /api/courses/{courseId}/reviews/{reviewId}/reply` `{ "body" }` và `DELETE` cùng đường dẫn: giáo viên của khóa trả lời công khai một đánh giá (mỗi đánh giá một câu trả lời, gửi lại thì thay thế). Hiện ở `teacherReply`, `teacherRepliedAt` của danh sách đánh giá; học viên được thông báo.

### 🎟️ Mã giảm giá

Admin tạo mã (`POST /api/admin/coupons`) giảm theo số tiền cố định (`discountAmount`) hoặc theo phần trăm (`discountPercent` 1–100, khi đó `discountAmount` bị bỏ qua), có thể giới hạn cho một khóa (`courseID`; để trống là mọi khóa). Mã không đúng khóa bị bỏ qua khi tạo đơn và không bị tính lượt dùng. Phần trăm tính trên giá gốc của khóa; tổng giảm không vượt quá giá. Chưa có: giáo viên tự tạo mã cho khóa của mình (cần quy tắc ai chịu phần giảm trong hoa hồng), và giới hạn mỗi học viên một lần.

### ❤️ Danh sách yêu thích & gợi ý khóa học

`GET /api/wishlist`, `PUT /api/wishlist/{courseId}` (lưu một khóa đang bán, lưu lại không đổi gì), `DELETE /api/wishlist/{courseId}`. `GET /api/courses/recommended?limit=` gợi ý khóa cùng môn và cùng khối với các khóa học viên đã học hoặc đã lưu (khớp môn ưu tiên hơn khớp khối), trong cùng mức khớp thì khóa nhiều học viên hơn đứng trước; bỏ khóa đã sở hữu; chưa có lịch sử thì trả các khóa phổ biến nhất.

### 🎓 Chứng chỉ hoàn thành

`POST /api/enrollments/{id}/certificate` cấp chứng chỉ khi học viên hoàn thành khóa **và đã nộp bài cho mọi bài tập** của phiên bản mình học (chưa cần được chấm); 400 nếu chưa đủ; gọi lại trả đúng chứng chỉ đã cấp, kể cả khi khóa được thêm bài sau đó). `GET` cùng đường dẫn đọc lại. Ai cũng kiểm tra được một mã dạng `EP-7K3Q-XM29-HD4B` (60 bit ngẫu nhiên, không đoán được) qua `GET /api/certificates/{code}` (không cần đăng nhập): trả tên học viên, khóa học, giáo viên và ngày cấp, không trả gì thêm. `GET /api/certificates/{code}/document` (công khai, cùng rate limit) trả trang HTML khổ A4 ngang có mã QR trỏ về trang kiểm tra (địa chỉ lấy từ `App:PublicApiUrl`, đã đặt sẵn trong `docker-compose.prod.yml` từ `API_DOMAIN`; chưa đặt thì dùng header `Host`, chỉ nên như vậy khi chạy local); người dùng chọn "In → Lưu thành PDF" của trình duyệt để có PDF (giữ nguyên tiếng Việt, server không cần font hay thư viện native; image chiseled không có fontconfig nên không dùng QuestPDF/Skia). Mọi chuỗi do người dùng nhập đều được HTML-encode và trang có CSP chặn script. Chưa có PDF dựng ở server.

### 💰 Hoàn tiền cho học viên

1. `POST /api/orders/{orderId}/refund-request` `{ "reason" }`: chỉ cho đơn đã thanh toán (không phải đơn 0đ), trong `Refunds:WindowDays` ngày (mặc định 7) kể từ lúc trả tiền, khi học viên chưa học quá `Refunds:MaxCompletionPercent`% khóa (mặc định 20) và chưa nhận chứng chỉ. Mỗi đơn chỉ yêu cầu được một lần. `GET /api/refund-requests/mine` xem các yêu cầu của mình.
2. Admin xem hàng chờ ở `GET /api/v2/admin/refunds?status=Pending` (cũ nhất trước), **hoàn tiền thủ công trên trang quản trị PayOS** (PayOS không có API hoàn tiền) rồi ghi lại: `POST /api/v2/admin/refunds/{id}/approve` `{ "note": "<mã giao dịch>" }` hoặc `.../reject` `{ "note": "<lý do>" }`.
3. Khi duyệt: đơn chuyển sang trạng thái `Refunded` (không còn tính vào doanh thu), **ghi danh của học viên bị xóa cùng tiến độ, bài nộp và chứng chỉ** (học viên mua lại được nếu muốn) và học viên nhận thông báo. Từ chối thì học viên giữ khóa học.

### 🔀 Phiên bản API

Mọi endpoint truy cập được qua `/api/...` (như trước đây, = v1), `/api/v1/...` và `/api/v2/...`. Swagger có hai tài liệu: `/swagger/v1/swagger.json` và `/swagger/v2/swagger.json`.

**v2 khác v1 ở đúng hai điểm** (còn lại giữ nguyên để chuyển đổi dễ):

| | v1 | v2 |
|---|---|---|
| Đơn hàng đã thanh toán | `status: "Pending"` (tên cũ, giữ để không phá client) | `status: "Paid"` |
| Lỗi do controller tự trả (403 ở `/academic/grades`) | envelope `ApiResponse` (`isSuccess:false`) | RFC 9457 `application/problem+json`, giống mọi lỗi khác |

> `v1` trả `"Pending"` cho đơn **đã thanh toán** là chủ ý, không phải lỗi: tên trạng thái cũ này đã được client hiện có dựa vào, đổi thành `"Paid"` sẽ làm hỏng chúng. Client mới nên dùng v2.

Bộ lọc `?status=` của danh sách đơn hàng nhận cả `Pending` lẫn `Paid` ở cả hai phiên bản. Giá trị lưu trong DB không đổi (số 2), nên không có migration.

**Hợp đồng OpenAPI:** hai tài liệu được commit tại `EducationPlatform/tests/IntegrationTests/Contracts/openapi.v1.json` và `openapi.v2.json`. Integration test so sánh tài liệu sinh ra với bản đã commit, nên đổi/xóa một endpoint hoặc trường mà không chủ ý sẽ làm test đỏ. Khi thay đổi là cố ý: đặt `UPDATE_OPENAPI_SNAPSHOTS=1`, chạy `OpenApiContractTests` một lần, xem diff rồi commit. Sinh client từ hợp đồng này (không cần chạy server): `./scripts/generate-api-client.ps1 -Version v2` (TypeScript, dùng `openapi-typescript`; Flutter dùng `openapi-generator-cli -g dart-dio -i <file>`).

## 🔑 Cấu Hình & Biến Môi Trường

**Không bao giờ commit secrets vào Git.** Dùng biến môi trường hoặc CI/CD secrets; `appsettings.json` đã nằm trong `.gitignore`, chỉ dùng `appsettings.Example.json` làm template. Khóa đặt trong `appsettings.json` hoặc dạng biến môi trường `A__B` (ví dụ `Database__AutoMigrate`).

### Bắt buộc để chạy ứng dụng

| Khóa | Ghi chú |
| :--- | :--- |
| `ConnectionStrings` | Kết nối PostgreSQL |
| `PayOS` | Bắt buộc, thiếu thì ứng dụng không khởi động |
| `JwtSettings:SecretKey` | Tối thiểu 32 ký tự |
| `CorsSettings:AllowedOrigins` | Bắt buộc ở Production |
| `EmailSettings` | Tài khoản gửi mail |

### Tài khoản & bảo mật

| Khóa | Mặc định | Ý nghĩa |
| :--- | :--- | :--- |
| `Admin:Email` / `Admin:Password` | (trống) | Tài khoản admin **đầu tiên**, chỉ tạo khi chưa có admin nào (mật khẩu ≥ 8 ký tự, có chữ và số). Đây là cách duy nhất để có admin ở Production |
| `SEED_DEFAULT_PASSWORD` (biến môi trường) | `Demo@Dev-only-1` | Mật khẩu của các **tài khoản demo** do `Database:SeedDemoData` tạo (chỉ Development). Không liên quan tới admin ở trên. Đặt giá trị riêng nếu dùng chung môi trường |
| `Database:SeedDemoData` | chỉ Development | Seed user/khoá học/đơn hàng giả. **Không bật ở Production** |
| `JwtSettings:ExpiryMinutes` | `60` | Thời hạn access token (cho phép số lẻ) |
| `RateLimiting:Enabled` | `true` | Rate limit theo user, hoặc theo IP khi chưa đăng nhập |
| `Security:UseHttpsRedirection` | `true` ngoài Development | HTTPS redirect + HSTS |
| `Swagger:Enabled` | chỉ Development | Bật Swagger UI |
| `ForwardedHeaders__*` | — | Xem [Chạy bằng Docker](#-chạy-bằng-docker) |

### Media & lưu trữ

| Khóa | Mặc định | Ý nghĩa |
| :--- | :--- | :--- |
| `Media:*` | khoá suy ra từ JWT, 240 phút | Chữ ký video, thời hạn link, host ngoài được phép (`SigningKey`, `UrlLifetimeMinutes`, `AllowedExternalHosts`, `CloudinaryTokenKey`) |
| `Upload:MaxChunkBytes` / `MaxChunksPerUpload` / `MaxTotalBytesPerUpload` | 32MB / 2000 / 2GB | Giới hạn upload video theo chunk |
| `Storage:UnattachedSweepMode` / `UnattachedSweepDays` | `DryRun` / `7` | Xem [Dọn dẹp file](#4-dọn-dẹp-file-và-phiên-bản-cũ-courseversioncleanupservice) |

### Vận hành, cache & dữ liệu

| Khóa | Mặc định | Ý nghĩa |
| :--- | :--- | :--- |
| `Database:AutoMigrate` | `true` | Tự migrate + seed lúc khởi động |
| `Retention:*` | bật, 7 / 365 / 7 ngày | Dọn refresh session hết hạn, audit log cũ, tài khoản không xác thực email (và `NotificationDays` cho thông báo) |
| `Notifications:EmailEnabled` | `true` | Gửi email kèm mỗi thông báo trong app |
| `OutputCache:Enabled` / `PublicSeconds` | bật, 30 giây | Cache GET công khai (danh sách khoá học, lớp, môn…), **chỉ cho khách chưa đăng nhập** |
| `Caching:Enabled` | `true` | Cache 2 phút cho báo cáo thống kê (theo người dùng và tham số) |
| `Orders:ExpiredOrderCleanupEnabled` | `true` | Job huỷ đơn chưa thanh toán sau ~20 phút và hoàn lại coupon |
| `Refunds:WindowDays` / `MaxCompletionPercent` | `7` / `20` | Học viên được xin hoàn tiền trong bao nhiêu ngày sau khi trả tiền, và khi đã học tối đa bao nhiêu % khóa |
| `Redis__ConnectionString` | (trống) | Chia sẻ trạng thái giữa các instance, xem [Redis](#-redis-khi-chạy-nhiều-instance) |
| `OpenTelemetry:OtlpEndpoint` | (trống = tắt) | Địa chỉ OTLP collector để xuất trace + metric |
| `Logging:File:Enabled` | chỉ Development | Ghi log ra file `logs/` (container nên chỉ log ra console) |
| `TEST_DB_CONNECTION_STRING` | — | Chuỗi kết nối PostgreSQL cho integration test (xem [Chạy test](#chạy-integration-tests-cục-bộ)) |

> **Từ phiên bản cũ:** hệ thống không còn tự tạo tài khoản mặc định. Nếu DB được seed bởi phiên bản cũ, tài khoản admin trong đó có mật khẩu mặc định đã bị lộ trong source: **đổi ngay**, ứng dụng ghi log mức Critical mỗi lần khởi động cho đến khi bạn đổi. Dữ liệu demo cũ (user `studentN@gmail.com`, khoá học, đơn hàng giả) cần được xoá thủ công.

## 🐳 Vận Hành & Triển Khai

### 🐳 Chạy toàn bộ môi trường dev bằng Docker Compose

```bash
docker compose up --build
```

Khởi động PostgreSQL, Redis, API (http://localhost:8080, Swagger ở trang gốc) và **Mailpit** (http://localhost:8025): mọi email (mã OTP, thông báo) rơi vào hộp thư giả này nên không cần cấu hình SMTP. Có dữ liệu demo và tài khoản admin `admin@example.com` / `Admin-dev-only-1`. Đổi giá trị bằng file `.env` (xem `.env.example`; nếu cổng 8080 bị chiếm, đặt `API_PORT=8081`). **Chỉ dùng cho phát triển.**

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

Triển khai bản mới: đặt `API_IMAGE=...:<git sha>` (không dùng `latest` để rollout lặp lại được) rồi chạy lại lệnh `up -d`; `migrate` chạy lại trước, nếu migration lỗi thì API cũ vẫn chạy. Caddy chỉ tin header `X-Forwarded-*` từ mạng nội bộ `172.29.0.0/24`.

### 💾 Sao lưu & khôi phục

Stack production có service `backup` (`deploy/backup/backup.sh`): mỗi `BACKUP_INTERVAL_SECONDS` (mặc định 1 ngày) chạy `pg_dump` định dạng custom, kiểm tra file đọc lại được rồi mới đổi tên thành `db-<thời gian>.dump`; kèm `storage-<thời gian>.tar.gz` (video, file đã upload). Giữ `BACKUP_KEEP_DAYS` ngày (mặc định 14) trong volume `backups`. Container báo *unhealthy* nếu lần backup thành công gần nhất cũ hơn 2 chu kỳ.

**Volume `backups` nằm cùng máy với database**: mất ổ đĩa là mất cả hai. Hãy sao chép nó ra nơi khác (object storage, máy khác) bằng công cụ của bạn, ví dụ `rclone` theo cron. Phần này không có sẵn vì cần tài khoản lưu trữ ngoài.

Backup chưa kiểm chứng thì chưa phải backup. Thử khôi phục vào một Postgres tạm (không đụng DB thật):

```powershell
docker run --rm -v backups:/b alpine ls /b          # xem các file
sh deploy/backup/restore-drill.sh path/to/db-XXXX.dump
```

Script dựng container Postgres tạm, `pg_restore`, kiểm số bảng/migration/user rồi xoá container; thoát mã 0 khi dữ liệu hợp lệ. Nên chạy định kỳ (mỗi tháng) và sau mỗi lần đổi hạ tầng. Khôi phục thật: `pg_restore --clean --if-exists --no-owner -d educationplatform db-XXXX.dump` trên DB đã dừng API.

### 🧠 Redis (khi chạy nhiều instance)

Mặc định mỗi instance giữ trạng thái trong bộ nhớ, đủ cho một instance. Đặt `Redis__ConnectionString=host:6379` để chia sẻ giữa các instance:

- đếm đăng nhập sai / khóa tài khoản (`ep:login-failures:*`);
- vô hiệu hóa tức thì cache trạng thái tài khoản (khóa, đổi vai trò, đăng xuất mọi nơi) qua pub/sub;
- rate limit (`ep:rate:{policy}:{user|ip}`, cửa sổ cố định, một script Lua nguyên tử): giới hạn áp dụng cho cả cụm chứ không phải từng instance;
- backplane SignalR, để thông báo gửi từ instance này tới được người dùng đang kết nối instance khác.

**Redis sập thì sao?** Không ai bị từ chối chỉ vì Redis: rate limit, khóa đăng nhập và cache trạng thái tự rơi về bộ nhớ của từng instance (như khi chưa có Redis), ghi cảnh báo tối đa mỗi phút một dòng và tăng counter `education.redis.fallbacks{component=rate_limit|login_lockout|status_cache}` để đặt cảnh báo. Khi Redis trở lại, instance tự dùng lại nó.

Email không đi qua Redis: chúng nằm trong bảng `OutboxEmails` của PostgreSQL (bền vững, retry có backoff, nhiều instance không gửi trùng nhờ `FOR UPDATE SKIP LOCKED`). Cache báo cáo thống kê vẫn là bộ nhớ từng instance.

### 📈 Giám sát (Prometheus + Grafana)

```powershell
docker compose -f docker-compose.yml -f deploy/monitoring/docker-compose.monitoring.yml up -d
```

Grafana http://localhost:3001 (dashboard *Education Platform* đã được provision), Prometheus http://localhost:9090.

Cùng stack này có **trace và log tập trung**: API gửi OTLP tới collector, collector chuyển metric → Prometheus, trace → Tempo, log → Loki. Mỗi request là một trace gồm span HTTP, một span cho mỗi command/query (tên request, ví dụ `LoginCommand`) và một span cho mỗi câu SQL. Log mang sẵn `trace_id`, nên trong Grafana *Explore* có thể nhảy từ log sang trace và ngược lại. Header `X-Correlation-Id` (nếu client gửi, hoặc server tự sinh) có ở log (`CorrelationId`), ở response và ở span (`correlation.id`): tìm trace trong Tempo bằng `{ span.correlation.id = "..." }`. Chỉ bật khi đặt `OpenTelemetry:OtlpEndpoint`; log ghi cả ra console như cũ. Log của EF Core ở mức Information khá nhiều (mỗi câu SQL): ở production nên đặt `Serilog:MinimumLevel:Override:Microsoft.EntityFrameworkCore` = `Warning`. Luật cảnh báo ở `deploy/monitoring/prometheus-alerts.yml` (14 luật, kiểm bằng `promtool` và test `MonitoringContractTests`).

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

### 📝 Logging

**Serilog** ghi log có cấu trúc ra console (local/dev) và file xoay vòng theo ngày tại `logs/log-YYYYMMDD.txt` (giữ tối đa 14 ngày). Mỗi request được gắn một `CorrelationId` (đọc từ header `X-Correlation-Id` nếu có, hoặc tự sinh), trả về trong response header và xuất hiện trong mọi dòng log của request đó, giúp truy vết giữa các service/background task.

### 🔄 CI/CD

- **`.github/workflows/dotnet-ci.yml`**: chạy trên mọi push/PR vào `main`, `develop`, `master`.
  - Job `build-and-test`: kiểm tra format, build, quét lỗ hổng NuGet, chạy toàn bộ test (unit + integration, có service PostgreSQL đi kèm), kiểm tra ngưỡng coverage (tối thiểu 80% dòng cho Domain + Application, xem `.github/scripts/check-coverage.py`).
  - Job `docker` (chạy sau khi test pass): build Docker image trên mọi PR (Dockerfile hỏng sẽ làm PR đỏ), quét bằng **Trivy** (fail khi có lỗ hổng CRITICAL/HIGH đã có bản vá), quét repo tìm secret/cấu hình không an toàn, xuất **SBOM** (CycloneDX, tải ở phần artifact của run), kiểm tra `docker-compose.prod.yml` hợp lệ, và chỉ khi push vào `main` mới đẩy image lên Docker Hub (tag `latest` và tag theo commit SHA). Cần secret `DOCKERHUB_USERNAME`, `DOCKERHUB_TOKEN`.
- **`.github/dependabot.yml`**: mỗi tuần mở PR nâng NuGet (gộp minor/patch thành một PR), GitHub Actions và image Docker. Bỏ qua bản major của EF Core/ASP.NET/image .NET (app đang ở .NET 10 LTS).
- **`.github/workflows/load-test.yml`**: mỗi đêm (và chạy tay được) dựng stack với overlay load test rồi chạy 4 kịch bản k6; vượt ngưỡng p95/tỉ lệ lỗi thì run đỏ. Không chạy trên PR vì runner dùng chung nên số đo dao động, hãy xem theo xu hướng.
- **`.github/workflows/codeql.yml`**: quét bảo mật tĩnh (CodeQL) cho code C#.

## 🧪 Chạy Test

### Chạy integration tests cục bộ

Không cần cài PostgreSQL nếu máy có Docker: test tự dựng một container `postgres:16-alpine` (Testcontainers). Thứ tự ưu tiên: biến `TEST_DB_CONNECTION_STRING` → container Testcontainers (tắt bằng `TESTCONTAINERS_DISABLED=true`) → `ConnectionStrings:Test` trong `tests/IntegrationTests/appsettings.json`.

```powershell
# Thiết lập biến môi trường trước khi chạy test
$env:TEST_DB_CONNECTION_STRING = "Host=localhost;Database=EducationPlatformDB_Test;Username=postgres;Password=<your_password>"
dotnet test EducationPlatform/tests/IntegrationTests
```

## ⚠️ Trạng Thái Hiện Tại & Điểm Cần Lưu Ý

Các mục dưới đây không phải hướng dẫn chuẩn mà là giới hạn đã biết hoặc phần chưa được kiểm chứng ngoài môi trường test, để người triển khai không bị bất ngờ.

**Giới hạn khi triển khai**

- **PgBouncer:** khóa advisory của job nền gắn với một connection, nên **không dùng được qua PgBouncer ở chế độ transaction pooling** (mỗi câu lệnh có thể đi qua connection khác, khóa mất tác dụng). Dùng session pooling hoặc kết nối thẳng.
- **Backup:** volume `backups` cùng máy với database (cần tự sao chép ra ngoài); chưa có backup theo thời điểm (PITR/WAL), mất tối đa một chu kỳ dữ liệu.
- **Cổng thanh toán giả:** `PayOS__UseFakeGateway` chỉ dành cho load test/dev và bị từ chối ở Production.

**Chưa kiểm chứng thật**

- Cloudinary: phần ký link được test offline; upload/xoá/phát lại cần kiểm tra một lần trên tài khoản thật.
- Script sinh client (`generate-api-client.ps1`) chưa được chạy thử trong repo này.
- Cấu hình production mẫu (`docker-compose.prod.yml`) chưa được chạy thử trên server thật; drill khôi phục mới thử trên bản dump của stack dev (29 bảng, 19 migration).
- Alertmanager / kênh nhận cảnh báo chưa được cấu hình: cần nối vào hệ thống thông báo của bạn.
- Thống kê học tập của giáo viên chưa đo trên dữ liệu lớn (truy vấn gom nhóm ở DB, không phân trang).
- Tìm khóa học theo tên dùng chỉ mục trigram (`pg_trgm`, migration `AddCourseTitleSearchIndex`); nếu tài khoản DB không có quyền tạo extension thì migration vẫn chạy nhưng tìm kiếm không có chỉ mục (chậm hơn khi dữ liệu lớn).
- Bài tập bị xóa khỏi bản mới của khóa: bài đã nộp cho nó sẽ mất khi bản cũ bị dọn (không còn học viên nào dùng). Bản sao bài tập từ trước khi có `SourceAssignmentID` được gán nguồn theo tên bài trong migration `AddAssignmentLineage`, nên bài đã đổi tên có thể không nối được.
- Giới hạn tần suất cho các endpoint công khai tra mã (kiểm tra chứng chỉ): 30 lần/phút mỗi client (policy `lookup`).
- Hỏi đáp: gửi câu hỏi/trả lời giới hạn 10 lần/phút mỗi người (policy `discussion`). Khi một yêu cầu hoàn tiền đang chờ duyệt, khóa đó không cấp được chứng chỉ; duyệt hoàn tiền chỉ xóa khóa khỏi tài khoản nếu học viên không còn đơn đã thanh toán nào khác cho khóa đó.
- Doanh thu, thống kê tổng hợp và thống kê giáo viên đều loại các đơn `Refunded`; thống kê giáo viên có thêm `refundedOrders`, `refundedAmount`.
- Hoàn tiền: bước trả tiền thật làm thủ công trên PayOS, hệ thống chỉ ghi lại; chưa có luồng tự động.
- Các migration `AddAssignmentSubmissions`, `AddCertificates`, `AddRefundRequests`, `AddAssignmentLineage`, `AddLessonDiscussions`, `AddWishlist`, `AddReviewReply`, `AddCouponScopeAndQuestionModeration`, `AddCourseLastAnnouncement`, `AddRefundStatusConcurrency` mới chỉ chạy được trên DB của test, chưa áp lên DB thật.
- Chưa làm: chứng chỉ dạng PDF, giỏ hàng nhiều khóa, đăng nhập Google/2FA, chia doanh thu và rút tiền cho giáo viên, quét file mồ côi trên Cloudinary; chưa đo hiệu năng các truy vấn thống kê/bài nộp trên dữ liệu lớn.

**Khi đọc số đo**

- Trên Docker Desktop (Windows/WSL2), đồng hồ của máy ảo có thể lệch vài chục giây so với máy thật và nhảy lại khi đồng bộ, khiến k6 báo `max` khoảng 1m12s (thậm chí `min` âm) dù server không chậm (log API không có request nào quá vài giây). Hãy nhìn p95/p99 và `http_req_failed`, không nhìn `max`. Chạy nightly trên GitHub Actions không gặp lỗi này.

**Về rollback phiên bản khóa học:** xem [giới hạn của `basedOn`](#1-luồng-của-giáo-viên-và-duyệt-nội-dung) (không khôi phục mô tả/ảnh bìa).
