# 📚 Education Platform — Backend API

[![CI](https://github.com/Lolisuki18/education-platform-be/actions/workflows/dotnet-ci.yml/badge.svg)](https://github.com/Lolisuki18/education-platform-be/actions/workflows/dotnet-ci.yml)
![.NET](https://img.shields.io/badge/.NET-10.0-512bd4?style=flat-square&logo=dotnet)
![PostgreSQL](https://img.shields.io/badge/Database-PostgreSQL-336791?style=flat-square&logo=postgresql)
![Clean Architecture](https://img.shields.io/badge/Architecture-Clean_Architecture-blue?style=flat-square)

Backend của **Education Platform**, nền tảng học và dạy trực tuyến: khóa học có phiên bản, video được bảo vệ bằng link ký, thanh toán qua PayOS, kèm sẵn bộ công cụ vận hành.

[Tính năng](#-tính-năng) · [Kiến trúc](#️-kiến-trúc) · [Chạy nhanh](#-chạy-nhanh) · [Chạy thủ công](#️-chạy-thủ-công) · [Test](#-chạy-test) · [Tài liệu](#-tài-liệu)

## ✨ Tính năng

| Nhóm | Có gì |
| :--- | :--- |
| 📘 **Khóa học** | Chương, bài, tài liệu, quiz, bài tập; [phiên bản nội dung](docs/features.md#-phiên-bản-nội-dung-khóa-học) để sửa khi khóa đang bán |
| 🎓 **Học tập** | Tiến độ, [nộp và chấm bài](docs/features.md#-nộp-bài-tập--chấm-điểm), [chứng chỉ](docs/features.md#-chứng-chỉ-hoàn-thành) có mã kiểm tra, [hỏi đáp theo bài](docs/features.md#-hỏi-đáp-theo-bài) |
| 🎬 **Media** | Upload video theo chunk (local hoặc Cloudinary), [chỉ xem qua link ký](docs/features.md#-video-được-bảo-vệ) |
| 💳 **Thanh toán** | PayOS qua webhook có chữ ký, [mã giảm giá](docs/features.md#️-mã-giảm-giá), [hoàn tiền](docs/features.md#-hoàn-tiền-cho-học-viên), xử lý thanh toán trùng |
| 🔐 **Tài khoản** | JWT + refresh token, [quên/đổi mật khẩu](docs/features.md#-quên-mật-khẩu--đổi-mật-khẩu), [xuất và xóa dữ liệu cá nhân](docs/features.md#-dữ-liệu-cá-nhân-xuất-dữ-liệu--xoá-tài-khoản) |
| 🔔 **Thông báo** | Trong app, realtime qua SignalR (`/courseHub`) và email có retry |
| 📈 **Vận hành** | Serilog, OpenTelemetry, health check, Redis (tùy chọn), backup |

## 🏗️ Kiến trúc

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

Production đặt **Caddy** (TLS tự động) phía trước API; xem [Triển khai production](docs/operations.md#-triển-khai-production).

### Công nghệ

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

## 🚀 Chạy nhanh

Chỉ cần Docker:

```bash
git clone https://github.com/Lolisuki18/education-platform-be.git
cd education-platform-be
docker compose up --build
```

| Dịch vụ | Địa chỉ |
| :--- | :--- |
| API + Swagger | http://localhost:8080 |
| Mailpit (hộp thư giả nhận mã OTP, thông báo) | http://localhost:8025 |

Có sẵn dữ liệu demo và tài khoản admin `admin@example.com` / `Admin-dev-only-1`. Đổi cổng hoặc giá trị bằng file `.env` (xem `.env.example`, ví dụ `API_PORT=8081`). **Chỉ dùng cho phát triển.**

## ⚙️ Chạy thủ công

Cần [.NET SDK 10.0](https://dotnet.microsoft.com/download/dotnet/10.0) và [PostgreSQL](https://www.postgresql.org/downloads/). Các lệnh dưới đây chạy trong thư mục `EducationPlatform/`.

**1. Cấu hình:** tạo `src/API/appsettings.json` từ `src/API/appsettings.Example.json`.

| Khóa | Ghi chú |
| :--- | :--- |
| `ConnectionStrings` | Kết nối PostgreSQL |
| `PayOS` | Bắt buộc, thiếu thì ứng dụng không khởi động |
| `JwtSettings:SecretKey` | Tối thiểu 32 ký tự, tạo bằng `openssl rand -base64 48` |
| `CorsSettings:AllowedOrigins` | Bắt buộc ở Production |
| `EmailSettings` | Tài khoản gửi mail |

Danh sách đầy đủ: [Cấu hình & biến môi trường](docs/configuration.md).

**2. Chạy:**

```bash
dotnet run --project src/API --launch-profile https
```

Database được tự migrate và seed khi khởi động. Swagger: https://localhost:7029/swagger

<details>
<summary>Migrate thủ công (nên dùng khi chạy nhiều instance)</summary>

```bash
dotnet ef database update --project src/Infrastructure --startup-project src/API
```

Hoặc tách thành một bước release, rồi đặt `Database__AutoMigrate=false` cho các instance chạy API:

```bash
dotnet API.dll --migrate
```

</details>

**Health check:** `GET /healthz` (tiến trình còn sống) và `GET /readiness` (kết nối được database; Redis lỗi chỉ báo Degraded).

## 🧪 Chạy test

```bash
dotnet test EducationPlatform/EducationPlatform.sln
```

Integration test tự dựng PostgreSQL và Redis bằng Testcontainers nên chỉ cần Docker đang chạy. Muốn dùng database có sẵn, đặt `TEST_DB_CONNECTION_STRING`; thứ tự ưu tiên là biến này → Testcontainers (tắt bằng `TESTCONTAINERS_DISABLED=true`) → `ConnectionStrings:Test` trong `tests/IntegrationTests/appsettings.json`.

## 📁 Cấu trúc thư mục

```text
EducationPlatform/
  src/         API, Application, Domain, Infrastructure
  tests/       UnitTests, IntegrationTests
deploy/        Caddy, backup, monitoring
loadtests/     kịch bản k6
scripts/       sinh client từ OpenAPI
docs/          tài liệu chi tiết
```

## 📖 Tài liệu

| Tài liệu | Nội dung |
| :--- | :--- |
| [Tính năng chi tiết](docs/features.md) | Endpoint và quy tắc nghiệp vụ, phiên bản API |
| [Cấu hình](docs/configuration.md) | Toàn bộ khóa và biến môi trường |
| [Vận hành & triển khai](docs/operations.md) | Docker, production, backup, Redis, giám sát, load test, CI/CD |
| [Giới hạn đã biết](docs/limitations.md) | Đọc trước khi triển khai thật |
