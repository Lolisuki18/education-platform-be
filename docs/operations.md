# 🚢 Vận hành & triển khai

[← README](../README.md)

## 🐳 Chạy bằng Docker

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

## 🚢 Triển khai production

`docker-compose.prod.yml` + `deploy/Caddyfile` là bộ triển khai một máy: **Caddy** (TLS tự động bằng Let's Encrypt) → API (scale được) → PostgreSQL, Redis. Khác môi trường dev: image lấy từ registry (CI đã build + quét), **mọi bí mật bắt buộc phải điền** (thiếu là compose từ chối chạy), chỉ Caddy mở cổng, không có demo data / Swagger / mail catcher, và **migration chạy bằng job riêng** (`migrate`: `dotnet API.dll --migrate`) trước khi API khởi động, API chạy với `Database__AutoMigrate=false`.

```powershell
cp .env.prod.example .env.prod   # điền đủ giá trị
docker compose -f docker-compose.prod.yml --env-file .env.prod up -d
docker compose -f docker-compose.prod.yml --env-file .env.prod up -d --scale api=3   # nhiều instance
```

Triển khai bản mới: đặt `API_IMAGE=...:<git sha>` (không dùng `latest` để rollout lặp lại được) rồi chạy lại lệnh `up -d`; `migrate` chạy lại trước, nếu migration lỗi thì API cũ vẫn chạy. Caddy chỉ tin header `X-Forwarded-*` từ mạng nội bộ `172.29.0.0/24`.

## 💾 Sao lưu & khôi phục

Stack production có service `backup` (`deploy/backup/backup.sh`): mỗi `BACKUP_INTERVAL_SECONDS` (mặc định 1 ngày) chạy `pg_dump` định dạng custom, kiểm tra file đọc lại được rồi mới đổi tên thành `db-<thời gian>.dump`; kèm `storage-<thời gian>.tar.gz` (video, file đã upload). Giữ `BACKUP_KEEP_DAYS` ngày (mặc định 14) trong volume `backups`. Container báo *unhealthy* nếu lần backup thành công gần nhất cũ hơn 2 chu kỳ.

**Volume `backups` nằm cùng máy với database**: mất ổ đĩa là mất cả hai. Hãy sao chép nó ra nơi khác (object storage, máy khác) bằng công cụ của bạn, ví dụ `rclone` theo cron. Phần này không có sẵn vì cần tài khoản lưu trữ ngoài.

Backup chưa kiểm chứng thì chưa phải backup. Thử khôi phục vào một Postgres tạm (không đụng DB thật):

```powershell
docker run --rm -v backups:/b alpine ls /b          # xem các file
sh deploy/backup/restore-drill.sh path/to/db-XXXX.dump
```

Script dựng container Postgres tạm, `pg_restore`, kiểm số bảng/migration/user rồi xoá container; thoát mã 0 khi dữ liệu hợp lệ. Nên chạy định kỳ (mỗi tháng) và sau mỗi lần đổi hạ tầng. Khôi phục thật: `pg_restore --clean --if-exists --no-owner -d educationplatform db-XXXX.dump` trên DB đã dừng API.

## 🧠 Redis (khi chạy nhiều instance)

Mặc định mỗi instance giữ trạng thái trong bộ nhớ, đủ cho một instance. Đặt `Redis__ConnectionString=host:6379` để chia sẻ giữa các instance:

- đếm đăng nhập sai / khóa tài khoản (`ep:login-failures:*`);
- vô hiệu hóa tức thì cache trạng thái tài khoản (khóa, đổi vai trò, đăng xuất mọi nơi) qua pub/sub;
- rate limit (`ep:rate:{policy}:{user|ip}`, cửa sổ cố định, một script Lua nguyên tử): giới hạn áp dụng cho cả cụm chứ không phải từng instance;
- backplane SignalR, để thông báo gửi từ instance này tới được người dùng đang kết nối instance khác.

**Redis sập thì sao?** Không ai bị từ chối chỉ vì Redis: rate limit, khóa đăng nhập và cache trạng thái tự rơi về bộ nhớ của từng instance (như khi chưa có Redis), ghi cảnh báo tối đa mỗi phút một dòng và tăng counter `education.redis.fallbacks{component=rate_limit|login_lockout|status_cache}` để đặt cảnh báo. Khi Redis trở lại, instance tự dùng lại nó.

Email không đi qua Redis: chúng nằm trong bảng `OutboxEmails` của PostgreSQL (bền vững, retry có backoff, nhiều instance không gửi trùng nhờ `FOR UPDATE SKIP LOCKED`). Cache báo cáo thống kê vẫn là bộ nhớ từng instance.

## 📈 Giám sát (Prometheus + Grafana)

```powershell
docker compose -f docker-compose.yml -f deploy/monitoring/docker-compose.monitoring.yml up -d
```

Grafana http://localhost:3001 (dashboard *Education Platform* đã được provision), Prometheus http://localhost:9090.

Cùng stack này có **trace và log tập trung**: API gửi OTLP tới collector, collector chuyển metric → Prometheus, trace → Tempo, log → Loki. Mỗi request là một trace gồm span HTTP, một span cho mỗi command/query (tên request, ví dụ `LoginCommand`) và một span cho mỗi câu SQL. Log mang sẵn `trace_id`, nên trong Grafana *Explore* có thể nhảy từ log sang trace và ngược lại. Header `X-Correlation-Id` (nếu client gửi, hoặc server tự sinh) có ở log (`CorrelationId`), ở response và ở span (`correlation.id`): tìm trace trong Tempo bằng `{ span.correlation.id = "..." }`. Chỉ bật khi đặt `OpenTelemetry:OtlpEndpoint`; log ghi cả ra console như cũ. Log của EF Core ở mức Information khá nhiều (mỗi câu SQL): ở production nên đặt `Serilog:MinimumLevel:Override:Microsoft.EntityFrameworkCore` = `Warning`. Luật cảnh báo ở `deploy/monitoring/prometheus-alerts.yml` (14 luật, kiểm bằng `promtool` và test `MonitoringContractTests`).

## 🔥 Load test (k6)

```powershell
docker compose -f docker-compose.yml -f loadtests/docker-compose.loadtest.yml up --build -d
./loadtests/run.ps1 login
./loadtests/run.ps1 webhook -Env RATE=100,DURATION=60s
./loadtests/run.ps1 checkout -Env VUS=25
./loadtests/run.ps1 browse -Env RATE=300,DURATION=30s   # khách vào xem danh sách/chi tiết khoá học, đánh giá
```

Overlay load test tắt rate limit và dùng cổng thanh toán giả (`PayOS__UseFakeGateway=true`, **bị từ chối khi chạy Production**). Chỉ dùng cho môi trường dev. Bốn kịch bản (`loadtests/k6/`) đều có ngưỡng pass/fail. Lần chạy đầu sau khi khởi động container có thể chậm hơn nhiều vì chưa warm-up.

Kết quả tham khảo (máy dev, một instance, Docker Desktop): kịch bản `browse` 400 req/s chạy ổn với p95 dưới 10 ms nhờ output cache của các endpoint công khai; **tắt cache** (`OutputCache__Enabled=false`) thì cùng tải làm API quá tải (p95 ~2,6 s, mất hàng nghìn iteration), tức là cache đang gánh phần lớn tải đọc và truy vấn danh sách khoá học là điểm nghẽn nếu cache bị bỏ qua (ví dụ người dùng admin/giáo viên không được cache). Chưa cần HybridCache/Redis cache ở quy mô này; hãy đo lại bằng `browse` trước khi thêm.

## 📝 Logging

**Serilog** ghi log có cấu trúc ra console (local/dev) và file xoay vòng theo ngày tại `logs/log-YYYYMMDD.txt` (giữ tối đa 14 ngày). Mỗi request được gắn một `CorrelationId` (đọc từ header `X-Correlation-Id` nếu có, hoặc tự sinh), trả về trong response header và xuất hiện trong mọi dòng log của request đó, giúp truy vết giữa các service/background task.

## 🔄 CI/CD

- **`.github/workflows/dotnet-ci.yml`**: chạy trên mọi push/PR vào `main`, `develop`, `master`.
  - Job `build-and-test`: kiểm tra format, build, quét lỗ hổng NuGet, chạy toàn bộ test (unit + integration, có service PostgreSQL đi kèm), kiểm tra ngưỡng coverage (tối thiểu 80% dòng cho Domain + Application, gộp cả unit và integration test, xem `.github/scripts/check-coverage.py`).
  - Job `docker` (chạy sau khi test pass): build Docker image trên mọi PR (Dockerfile hỏng sẽ làm PR đỏ), quét bằng **Trivy** (fail khi có lỗ hổng CRITICAL/HIGH đã có bản vá), quét repo tìm secret/cấu hình không an toàn, xuất **SBOM** (CycloneDX, tải ở phần artifact của run), kiểm tra `docker-compose.prod.yml` hợp lệ, và chỉ khi push vào `main` mới đẩy image lên Docker Hub (tag `latest` và tag theo commit SHA). Cần secret `DOCKERHUB_USERNAME`, `DOCKERHUB_TOKEN`.
- **`.github/dependabot.yml`**: mỗi tuần mở PR nâng NuGet (gộp minor/patch thành một PR), GitHub Actions và image Docker. Bỏ qua bản major của EF Core/ASP.NET/Npgsql/image .NET (app đang ở .NET 10 LTS).
- **`.github/workflows/load-test.yml`**: mỗi đêm (và chạy tay được) dựng stack với overlay load test rồi chạy 4 kịch bản k6; vượt ngưỡng p95/tỉ lệ lỗi thì run đỏ. Không chạy trên PR vì runner dùng chung nên số đo dao động, hãy xem theo xu hướng.
- **`.github/workflows/codeql.yml`**: quét bảo mật tĩnh (CodeQL) cho code C#.
