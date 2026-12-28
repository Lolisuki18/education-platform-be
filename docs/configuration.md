# 🔑 Cấu hình & biến môi trường

[← README](../README.md)

**Không bao giờ commit secrets vào Git.** Dùng biến môi trường hoặc CI/CD secrets; `appsettings.json` đã nằm trong `.gitignore`, chỉ dùng `appsettings.Example.json` làm template. Khóa đặt trong `appsettings.json` hoặc dạng biến môi trường `A__B` (ví dụ `Database__AutoMigrate`).

## Bắt buộc để chạy ứng dụng

| Khóa | Ghi chú |
| :--- | :--- |
| `ConnectionStrings` | Kết nối PostgreSQL |
| `PayOS` | Bắt buộc, thiếu thì ứng dụng không khởi động |
| `JwtSettings:SecretKey` | Tối thiểu 32 ký tự |
| `CorsSettings:AllowedOrigins` | Bắt buộc ở Production |
| `EmailSettings` | Tài khoản gửi mail |

## Tài khoản & bảo mật

| Khóa | Mặc định | Ý nghĩa |
| :--- | :--- | :--- |
| `Admin:Email` / `Admin:Password` | (trống) | Tài khoản admin **đầu tiên**, chỉ tạo khi chưa có admin nào (mật khẩu ≥ 8 ký tự, có chữ và số). Đây là cách duy nhất để có admin ở Production |
| `SEED_DEFAULT_PASSWORD` (biến môi trường) | `Demo@Dev-only-1` | Mật khẩu của các **tài khoản demo** do `Database:SeedDemoData` tạo (chỉ Development). Không liên quan tới admin ở trên. Đặt giá trị riêng nếu dùng chung môi trường |
| `Database:SeedDemoData` | chỉ Development | Seed user/khoá học/đơn hàng giả. **Không bật ở Production** |
| `JwtSettings:ExpiryMinutes` | `60` | Thời hạn access token (cho phép số lẻ) |
| `RateLimiting:Enabled` | `true` | Rate limit theo user, hoặc theo IP khi chưa đăng nhập |
| `Security:UseHttpsRedirection` | `true` ngoài Development | HTTPS redirect + HSTS |
| `Swagger:Enabled` | chỉ Development | Bật Swagger UI |
| `ForwardedHeaders__*` | — | Xem [Chạy bằng Docker](operations.md#-chạy-bằng-docker) |

## Media & lưu trữ

| Khóa | Mặc định | Ý nghĩa |
| :--- | :--- | :--- |
| `Media:*` | khoá suy ra từ JWT, 240 phút | Chữ ký video, thời hạn link, host ngoài được phép (`SigningKey`, `UrlLifetimeMinutes`, `AllowedExternalHosts`, `CloudinaryTokenKey`) |
| `Upload:MaxChunkBytes` / `MaxChunksPerUpload` / `MaxTotalBytesPerUpload` | 32MB / 2000 / 2GB | Giới hạn upload video theo chunk |
| `Storage:UnattachedSweepMode` / `UnattachedSweepDays` | `DryRun` / `7` | Xem [Dọn dẹp file](features.md#4-dọn-dẹp-file-và-phiên-bản-cũ-courseversioncleanupservice) |

## Vận hành, cache & dữ liệu

| Khóa | Mặc định | Ý nghĩa |
| :--- | :--- | :--- |
| `Database:AutoMigrate` | `true` | Tự migrate + seed lúc khởi động |
| `Retention:*` | bật, 7 / 365 / 7 ngày | Dọn refresh session hết hạn, audit log cũ, tài khoản không xác thực email (và `NotificationDays` cho thông báo) |
| `Notifications:EmailEnabled` | `true` | Gửi email kèm mỗi thông báo trong app |
| `Reminders:Enabled` | `false` | Nhắc học viên bỏ dở khóa học và bài tập sắp hết hạn (xem [Nhắc học](features.md#-nhắc-học)) |
| `OutputCache:Enabled` / `PublicSeconds` | bật, 30 giây | Cache GET công khai (danh sách khoá học, lớp, môn…), **chỉ cho khách chưa đăng nhập** |
| `Caching:Enabled` | `true` | Cache 2 phút cho báo cáo thống kê (theo người dùng và tham số) |
| `Orders:ExpiredOrderCleanupEnabled` | `true` | Job huỷ đơn chưa thanh toán sau ~20 phút và hoàn lại coupon |
| `Refunds:WindowDays` / `MaxCompletionPercent` | `7` / `20` | Học viên được xin hoàn tiền trong bao nhiêu ngày sau khi trả tiền, và khi đã học tối đa bao nhiêu % khóa |
| `Redis__ConnectionString` | (trống) | Chia sẻ trạng thái giữa các instance, xem [Redis](operations.md#-redis-khi-chạy-nhiều-instance) |
| `OpenTelemetry:OtlpEndpoint` | (trống = tắt) | Địa chỉ OTLP collector để xuất trace + metric |
| `Logging:File:Enabled` | chỉ Development | Ghi log ra file `logs/` (container nên chỉ log ra console) |
| `TEST_DB_CONNECTION_STRING` | — | Chuỗi kết nối PostgreSQL cho integration test (xem [Chạy test](../README.md#-chạy-test)) |

> **Từ phiên bản cũ:** hệ thống không còn tự tạo tài khoản mặc định. Nếu DB được seed bởi phiên bản cũ, tài khoản admin trong đó có mật khẩu mặc định đã bị lộ trong source: **đổi ngay**, ứng dụng ghi log mức Critical mỗi lần khởi động cho đến khi bạn đổi. Dữ liệu demo cũ (user `studentN@gmail.com`, khoá học, đơn hàng giả) cần được xoá thủ công.
