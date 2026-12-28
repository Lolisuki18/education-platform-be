# 🧩 Tính năng chi tiết

[← README](../README.md)

## 🎬 Video được bảo vệ

File trong `Storage/videos` không phục vụ công khai. `GET /media/videos/...` cần `?exp=...&sig=...` hợp lệ, nếu không trả 403. Link này do API tự cấp:

- `GET /api/enrollments/{id}` (học viên đã ghi danh hoặc admin): mọi `videoUrl` lưu trên server được thay bằng link có chữ ký, sống `Media:UrlLifetimeMinutes` phút (mặc định 240).
- `GET /api/courses/{id}` cho admin / giáo viên chủ khoá: tương tự.
- Video ngoài (https://…, ví dụ YouTube) giữ nguyên.
- Video upload lên **Cloudinary** được lưu với kiểu phân phối `authenticated`, nên URL gốc không xem được. API đổi nó thành link đã ký (`/video/authenticated/s--chữ-ký--/...`) mỗi khi trả `videoUrl` cho người được phép xem. Link ký chỉ có chữ ký, **không tự hết hạn**, trừ khi tài khoản Cloudinary bật add-on *Token-based authentication* và bạn đặt `Media:CloudinaryTokenKey`: khi đó link kèm token và hết hạn sau `Media:UrlLifetimeMinutes`.
  - Ảnh và tài liệu (PDF…) trên Cloudinary vẫn công khai.
  - Video đã upload **trước đây** là kiểu `upload` (công khai) và không tự đổi. Muốn bảo vệ chúng, đổi kiểu trong Cloudinary (Admin API `rename` với `to_type=authenticated`, public_id giữ nguyên) rồi sửa `video/upload/` thành `video/authenticated/` trong cột `VideoUrl`.
- Khoá ký lấy từ `Media:SigningKey`, để trống thì suy ra từ `JwtSettings:SecretKey`. `videoUrl` giáo viên nhập chỉ được là đường dẫn trong storage hoặc `https://`; đặt `Media:AllowedExternalHosts` để giới hạn thêm domain.

## 📜 Phân trang cursor cho đánh giá

`GET /api/v1/courses/{courseId}/reviews/feed?limit=&cursor=` trả `items` và `nextCursor` (null khi hết; xem `CursorPage` trong Swagger). Truyền lại `nextCursor` để lấy trang kế tiếp; ổn định khi có đánh giá mới được thêm và không tốn `OFFSET`. Endpoint đánh số trang cũ vẫn dùng được.

## 💸 Thanh toán trùng & hoàn tiền (admin)

Khi PayOS báo thanh toán cho đơn đã trả, hệ thống ghi một `DuplicatePayment` thay vì chỉ ghi log. Admin xử lý qua `GET /api/v2/admin/payments/duplicates?status=` và `POST .../duplicates/{id}/refund` (đã hoàn tiền, `note` = mã giao dịch) hoặc `POST .../duplicates/{id}/dismiss` (không cần hoàn, `note` = lý do). Metric `education_payments_duplicates_total` và cảnh báo tương ứng trỏ tới endpoint này.

## 🔔 Thông báo

`GET /api/notifications?unreadOnly=&pageIndex=&pageSize=`, `GET /api/notifications/unread-count`, `POST /api/notifications/{id}/read`, `POST /api/notifications/read-all`. Thông báo mới cũng được đẩy realtime tới mọi kết nối `/courseHub` của người nhận qua sự kiện `Notification`. Tắt email đi kèm bằng `Notifications:EmailEnabled=false`. Thông báo tự xoá sau `Retention:NotificationDays` ngày.

## 🔐 Quên mật khẩu & đổi mật khẩu

- `POST /api/auth/forgot-password` `{ "email" }`: gửi mã 6 số (hiệu lực 10 phút, chỉ lưu dạng băm, gửi lại cách nhau ≥ 60 giây). Luôn trả `202` với cùng một nội dung dù email có tồn tại hay không, để không lộ ai đã đăng ký. Chỉ tài khoản đã xác thực, đang hoạt động mới nhận được mã.
- `POST /api/auth/reset-password` `{ "email", "otp", "newPassword" }`: đặt mật khẩu mới bằng mã trên. Mã dùng một lần; đoán sai nhiều lần thì khoá theo email một thời gian. Thành công thì **đăng xuất mọi thiết bị**.
- `POST /api/auth/change-password` `{ "currentPassword", "newPassword" }` (cần đăng nhập): đổi mật khẩu, đăng xuất các thiết bị khác và trả token mới cho thiết bị đang dùng. Nhập sai mật khẩu hiện tại nhiều lần thì bị khoá tạm.
- Mỗi lần kết thúc mọi phiên (đổi / đặt lại mật khẩu, đăng xuất mọi thiết bị, phát hiện dùng lại refresh token, xoá tài khoản), **access token đã cấp trước đó cũng bị từ chối ngay** (`401`), không đợi hết hạn: access token mang thời điểm cấp (`iat`) và bị so với cột `Users.TokensValidFrom`. Chỉ so theo giây, nên token cấp trong cùng giây với thao tác vẫn được chấp nhận (token mới của `change-password` cần điều đó). `refresh-token` và `logout` được miễn kiểm tra này để client luôn tự phục hồi được.
- Chủ tài khoản nhận email "Your password was changed" sau mỗi lần đổi hoặc đặt lại mật khẩu, để biết nếu không phải mình làm.
- Chính sách mật khẩu: 8–72 byte, có ít nhất một chữ và một số. Mã OTP chỉ nằm trong email (DB lưu hash), gửi lại tối đa 1 lần/60 giây. Email gửi nền qua hàng đợi có retry nên SMTP lỗi không làm chậm hay hỏng request.

## 🛡️ Sự kiện bảo mật

Các sự kiện sau được ghi log có cấu trúc (`Security event {SecurityEvent}`, mức Warning cho thất bại, email luôn được che) và đếm bằng metric `education.security.events` với tag `event`: `login_failed`, `login_locked_out`, `login_succeeded`, `password_reset_requested`, `password_reset_completed`, `password_reset_failed`, `password_changed`, `password_change_failed`, `account_deleted`, `account_deleted_by_admin`, `account_deletion_refused`, `all_sessions_revoked`. Có thể đặt cảnh báo trên đột biến của `login_failed` / `login_locked_out` (cùng `education.auth.lockouts` và `education.auth.refresh_token_replays` có sẵn). Chỉ tính các lần ứng dụng từ chối, không tính lỗi hạ tầng.

## 🔒 Dữ liệu cá nhân (xuất dữ liệu & xoá tài khoản)

- `GET /api/user/me/export`: tải bản sao dữ liệu của chính mình (hồ sơ, ghi danh, đơn hàng, đánh giá, khiếu nại, thông báo, khoá học đang dạy) dưới dạng JSON. Không bao giờ có hash mật khẩu, mã OTP hay token.
- `DELETE /api/user/me` (body `{ "password": "..." }`): người dùng tự xoá tài khoản, phải nhập lại mật khẩu. `DELETE /api/user/{id}` (admin): xoá theo yêu cầu của người khác. Cả hai giới hạn 5 lần / 10 phút.
- Đây là **ẩn danh hoá, không xoá dòng**: đơn hàng, ghi danh và đánh giá vẫn trỏ tới người dùng nên dòng `Users` được giữ lại nhưng email, số điện thoại, tên, giới thiệu, mã OTP bị xoá (email/sđt được giải phóng, đăng ký lại bằng chính chúng được), mật khẩu bị thay bằng giá trị ngẫu nhiên, mọi phiên đăng nhập bị thu hồi. Thông báo của người đó bị xoá, các dòng audit cũ chứa email/sđt cũng bị xoá và audit mới không còn ghi các trường này.
- Không cho xoá khi: còn đơn đang chờ thanh toán, giáo viên còn khoá học đã xuất bản (admin phải gỡ trước), hoặc là admin cuối cùng (HTTP 409).
- Giữ lại có chủ đích: đơn hàng (nghĩa vụ kế toán), nội dung đánh giá và khiếu nại (hiển thị dưới tên "Deleted user").

## 📚 Phiên bản nội dung khóa học

Nội dung khóa (chương, bài, quiz, tài liệu, bài tập) được chia thành các **phiên bản**. Bản đang bán không bao giờ bị sửa trực tiếp; giáo viên sửa trên bản nháp.

### 1. Luồng của giáo viên và duyệt nội dung

1. `POST /api/courses/{id}/draft` tạo bản nháp (bản sao của bản đang bán); khóa vẫn bán bình thường. Thêm `?basedOn={versionId}` để bắt đầu từ một bản cũ còn tồn tại (còn học viên đang học), ví dụ để hoàn tác một bản phát hành lỗi.
2. Sửa bằng các endpoint trong `CourseContentController` (`/api/courses/{id}/chapters`, `/lessons`, `/quizzes`, `/materials`, `/assignments`, `PUT .../price`). Giá đổi được bất cứ lúc nào. Các endpoint này nhận header `If-Match: <revision>` (lấy từ `versions[].revision` của chi tiết khóa hoặc `ETag` của lần sửa trước); sai revision thì 409.
3. Khi khóa đang bán, giáo viên vẫn sửa được tiêu đề, mô tả, ảnh bìa (`PUT /api/courses/{id}/thumbnail`, multipart, trường `file`) nhưng thay đổi chỉ nằm trong bản nháp (`pendingDetails` của version): người mua vẫn thấy bản cũ cho đến khi admin duyệt. Ảnh bìa cũ bị xóa sau khi duyệt nếu không còn nơi nào dùng.
4. `POST /api/courses/{id}/submit` nộp duyệt. Admin duyệt đạt thì bản nháp thành bản đang bán, bản cũ thành `Superseded`; bị từ chối thì khóa đang bán không bị ảnh hưởng, giáo viên sửa tiếp và nộp lại.
5. `DELETE /api/courses/{id}/draft` bỏ bản nháp (bản đang bán không đổi, file chỉ bản nháp dùng bị xóa). Video/tài liệu bị xóa hoặc thay trong bản nháp được xóa khỏi storage ngay nếu không phiên bản nào còn dùng.

Admin (và giáo viên của khóa) xem khác biệt giữa hai phiên bản, kể cả thay đổi mô tả/ảnh bìa đang chờ, bằng `GET /api/courses/{id}/versions/diff` (mặc định: bản đang chờ duyệt so với bản đang bán; tham số `from`, `to` để chọn bản). Admin xem số liệu phiên bản (chờ duyệt, thời gian duyệt trung bình, tỷ lệ bị từ chối, học viên còn ở bản cũ) ở `GET /api/courses/versions/stats`; số liệu duyệt chỉ tính các lần admin quyết định thật (`ReviewedAt`/`ReviewApproved`). Mọi thay đổi trên bản nháp đều có trong bảng `AuditLog` (ai sửa, giá trị cũ/mới).

> **Giới hạn của rollback (`basedOn`):** chương, bài, quiz được khôi phục, nhưng **mô tả và ảnh bìa không**: chúng nằm trên khóa học chứ không thuộc phiên bản, nên bản nháp giữ mô tả/ảnh hiện tại.

### 2. Học viên: ghim phiên bản và nâng cấp tiến độ

Học viên được ghim vào phiên bản lúc ghi danh nên tiến độ không đổi khi giáo viên phát hành bản mới.

- `GET /api/enrollments/{id}` trả `newerVersionAvailable`. Khi bản mới được duyệt, học viên đang học dở nhận thông báo; học viên chưa bắt đầu được job nền chuyển thẳng sang bản mới.
- `GET /api/enrollments/{id}/upgrade` xem trước sẽ giữ/mất gì (bài bị xóa, bài mới, bài phải làm lại, tỷ lệ hoàn thành sau khi chuyển) mà không đổi gì (DTO `UpgradePreviewDTO`).
- `POST /api/enrollments/{id}/upgrade`: học viên chủ động chuyển sang bản đang bán. Tiến độ ở phần hai bản cùng có được giữ, phần bị xóa thì bỏ, tỷ lệ hoàn thành tính lại theo bản mới.
- **Quiz:** đổi *đáp án đúng* ở bản mới thì kết quả cũ bị bỏ và bài học chứa nó phải làm lại; đổi chữ hay đổi lựa chọn thì giữ.

### 3. Thống kê học tập cho giáo viên

`GET /api/statistics/teacher/courses/{courseId}/learning` (chỉ giáo viên của khóa; người khác nhận 404): số học viên, tỷ lệ hoàn thành, từng bài (bao nhiêu người học, bao nhiêu người xong), từng câu quiz (tỷ lệ đúng, số lần thử trung bình), cùng danh sách bài bị bỏ nhiều nhất và quiz khó nhất. Học viên còn ở bản cũ vẫn được tính vào bài tương ứng của bản đang bán (theo bài gốc `Source*ID`). Chỉ tính theo bản đang bán, chưa phân trang.

### 4. Dọn dẹp file và phiên bản cũ (`CourseVersionCleanupService`)

Job nền chạy mỗi 24 giờ, **một instance tại một thời điểm** (khóa advisory PostgreSQL; xem [lưu ý PgBouncer](limitations.md)). Mỗi lượt:

1. Chuyển học viên chưa bắt đầu học sang bản đang bán.
2. Quét file upload mồ côi: file cũ hơn `Storage:UnattachedSweepDays` ngày (mặc định 7) mà không còn lesson, tài liệu, ảnh bìa hay khiếu nại nào dùng (chỉ storage cục bộ, bỏ qua `temp/` và `.txt`).
3. Xóa các bản `Superseded` không còn học viên nào ghim, cùng các file video/tài liệu mà không phiên bản nào còn dùng.

| Khóa | Giá trị | Ý nghĩa |
| :--- | :--- | :--- |
| `Storage:UnattachedSweepMode` | `DryRun` (mặc định) / `Delete` / `Off` | `DryRun` chỉ ghi log những file sẽ xóa; `Delete` xóa thật; `Off` tắt bước quét |
| `Storage:UnattachedSweepDays` | `7` | Tuổi tối thiểu của file trước khi bị coi là mồ côi |

## 📝 Nộp bài tập & chấm điểm

- Học viên gửi (hoặc thay, cho tới khi được chấm) bài làm bằng văn bản: `PUT /api/enrollments/{enrollmentId}/assignments/{assignmentId}/submission` `{ "content" }` (tối đa 10.000 ký tự). Chỉ nộp được bài tập thuộc **phiên bản khóa học học viên đang học**. Xem lại bài, điểm và nhận xét: `GET` cùng đường dẫn.
- Giáo viên của khóa xem bài đã nộp (bài chờ chấm lên đầu) bằng `GET /api/courses/{courseId}/submissions?ungradedOnly=&pageIndex=&pageSize=` và chấm bằng `POST /api/submissions/{id}/grade` `{ "score", "feedback" }` (điểm từ 0 tới `maxScore` của bài tập; chấm lại được). Học viên nhận thông báo khi được chấm; bài đã chấm thì không sửa được nữa.
- Chưa có: đính kèm file, và điểm bài tập chưa được tính vào tỷ lệ hoàn thành khóa học (chỉ việc đã nộp bài được dùng để xét cấp chứng chỉ).

Khi học viên chuyển sang bản mới của khóa, bài nộp đi theo sang bài tập tương ứng của bản mới (nhờ `SourceAssignmentID`, giống bài học và quiz). Bài nộp là văn bản cá nhân nên có trong bản xuất dữ liệu và bị xóa khi tài khoản bị xóa.

## 💬 Hỏi đáp theo bài

- Học viên của khóa hỏi dưới một bài của phiên bản mình đang học: `POST /api/courses/{courseId}/lessons/{lessonId}/questions` `{ "body" }` (tối đa 2.000 ký tự). Giáo viên của khóa trả lời, học viên hỏi được tiếp: `POST /api/questions/{id}/answers`. Bên kia nhận thông báo.
- `GET /api/courses/{courseId}/lessons/{lessonId}/questions?pageIndex=&pageSize=` (mới nhất trước, kèm các câu trả lời) cho giáo viên và học viên của khóa; người khác nhận 403.
- Cuộc hỏi đáp gắn với **bài học gốc** (`SourceLessonID`) nên học viên ở các phiên bản khác nhau thấy chung một cuộc trò chuyện và không mất khi giáo viên phát hành bản mới. Câu hỏi và trả lời của một người bị xóa khi tài khoản bị xóa, và có trong bản xuất dữ liệu.

**Kiểm duyệt và riêng tư.** `POST /api/courses/.../questions` nhận thêm `isPrivate` (chỉ giáo viên và người hỏi thấy). Giáo viên hoặc chính người hỏi gỡ câu hỏi bằng `POST /api/questions/{id}/hide` (không xóa hẳn; giáo viên vẫn thấy, gắn `isHidden`, và khôi phục bằng `POST /api/questions/{id}/restore`; câu hỏi đã gỡ không nhận trả lời mới). `PUT /api/questions/{id}/best-answer` `{ "answerID" }` (giáo viên hoặc người hỏi; `null` để bỏ chọn) đánh dấu câu trả lời giải quyết được vấn đề, hiện ở `bestAnswerID`. Gửi câu hỏi/trả lời giới hạn 10 lần/phút.

## 📣 Thông báo của giáo viên & trả lời đánh giá

- `POST /api/courses/{courseId}/announcements` `{ "title", "message" }` (giáo viên của khóa): thông báo cho mọi học viên của khóa (trong ứng dụng, và qua email khi `Notifications:EmailEnabled`). Mỗi khóa chỉ được thông báo một lần trong 10 phút, dù tiêu đề khác (409); người nhận được lưu và gửi theo lô (một lần lưu cho mỗi 500 học viên, email vào hộp thư đi bằng một lần lưu), không tốn một lượt DB cho mỗi học viên. Mọi thông báo của hệ thống (chấm bài, hoàn tiền, hỏi đáp...) cũng được gửi email theo cấu hình đó.
- `PUT /api/courses/{courseId}/reviews/{reviewId}/reply` `{ "body" }` và `DELETE` cùng đường dẫn: giáo viên của khóa trả lời công khai một đánh giá (mỗi đánh giá một câu trả lời, gửi lại thì thay thế). Hiện ở `teacherReply`, `teacherRepliedAt` của danh sách đánh giá; học viên được thông báo.

## 🎟️ Mã giảm giá

Admin tạo mã (`POST /api/admin/coupons`) giảm theo số tiền cố định (`discountAmount`) hoặc theo phần trăm (`discountPercent` 1–100, khi đó `discountAmount` bị bỏ qua), có thể giới hạn cho một khóa (`courseID`; để trống là mọi khóa). Mã không đúng khóa bị bỏ qua khi tạo đơn và không bị tính lượt dùng. Phần trăm tính trên giá gốc của khóa; tổng giảm không vượt quá giá.

- **Mỗi học viên dùng một mã một lần**, dù mã còn lượt. Đơn đã huỷ không tính.
- **Mã của giáo viên:** `GET` / `POST /api/teacher/coupons` (bắt buộc `courseID` là khóa của mình), `PUT /api/teacher/coupons/{id}/status` `{ "isActive" }`. Phần giảm **trừ vào phần của giáo viên**: nền tảng vẫn nhận 15% trên giá trước khi trừ mã này, nhưng không quá số tiền học viên trả. Ví dụ giá 10.000, mã 50%: học viên trả 5.000, nền tảng 1.500, giáo viên 3.500.

## 📎 File đính kèm bài tập

Học viên đính kèm **một file** vào câu trả lời, hoặc nộp chỉ file, không cần chữ (PDF, PNG hoặc JPEG, tối đa 5 MB): `PUT /api/enrollments/{enrollmentId}/assignments/{assignmentId}/submission/attachment` (multipart, trường `file`). Gửi lại là thay file cũ; đã chấm điểm thì không đổi được. Tải về ở `GET /api/submissions/{submissionId}/attachment`, chỉ học viên đó và giáo viên của khóa.

Loại file được xác định theo nội dung, không theo đuôi. File nằm trong database (riêng tư, xóa cùng bài nộp) và **không** nằm trong file xuất dữ liệu cá nhân, chỉ có tên. Quét virus bằng ClamAV là **tùy chọn** (mặc định tắt): đặt `ANTIVIRUS_HOST=clamav` và `COMPOSE_PROFILES=antivirus` trong `.env.prod` (ngoài Docker: `AntiVirus__Host`, `AntiVirus__Port`). Khi đã bật mà ClamAV không trả lời thì upload bị từ chối. Chỉ file bài nộp được quét, các loại upload khác thì chưa.

## ⏰ Hạn nộp bài

Bài tập có thêm `dueDays` (1–365, để trống là không hạn) khi tạo hoặc sửa: số ngày **tính từ lúc học viên ghi danh**, vì mỗi người vào khóa một lúc. Nộp trễ vẫn được nhận; bài nộp trả về `dueAt` và `isLate`. Sửa lại hoặc đổi file sau hạn thì tính là trễ. Khi `Reminders:Enabled=true`, học viên chưa nộp được nhắc **một lần** khi còn dưới 2 ngày (thông báo trong app, kèm email); tắt nhắc học thì cũng tắt nhắc hạn. Đổi hạn là đổi nội dung khóa (cần bản nháp); `PUT` bài tập mà không gửi `dueDays` sẽ bỏ hạn.

## 📤 Xuất điểm cả lớp

`GET /api/courses/{courseId}/grades/export` (giáo viên của khóa) trả về CSV mở được bằng Excel: mỗi bài nộp một dòng, học viên chưa nộp gì vẫn có một dòng. Mỗi dòng có số quiz đã trả lời đúng (`quiz_correct` / `quiz_total`; được làm lại, đúng một lần là tính), hạn nộp và cột `late`. Nếu Excel dồn hết vào một cột thì thêm `?separator=;`. Giờ nộp và giờ chấm là UTC. 

## 📥 Nhập câu hỏi từ file

`POST /api/courses/{courseId}/lessons/{lessonId}/quizzes/import` (giáo viên của khóa, multipart, trường `file`): thêm nhiều quiz một lúc từ file CSV lưu dạng **CSV UTF-8**, ngăn cột bằng `,` hoặc `;`. Dòng đầu là tên cột; lựa chọn và đáp án ngăn nhau bằng `|`:

```csv
question,type,options,answers,note
Thủ đô của Việt Nam?,single,Hà Nội|Huế,Hà Nội,
Số nào chẵn?,multiple,1|2|4,2|4,Chọn nhiều
Trái Đất hình cầu,truefalse,,true,
```

Tối đa 200 câu / 256 KB. Sai một dòng là **không nhập dòng nào** (400 kèm số dòng). Nhập lại cùng file sẽ tạo câu hỏi trùng. Như mọi thay đổi nội dung, khóa đang bán cần tạo bản nháp trước.

## 📦 Combo khóa học

Giáo viên bán 2–10 khóa đang bán của mình với một giá rẻ hơn tổng giá lẻ: `GET` / `POST /api/teacher/bundles` `{ "title", "price", "courseIDs" }`, `PUT /api/teacher/bundles/{id}/status?isActive=`. Ai cũng xem được combo đang bán ở `GET /api/bundles`; học viên mua bằng `POST /api/bundles/{id}/orders`.

- Một lần thanh toán tạo **mỗi khóa một đơn**, dùng chung mã PayOS. Số tiền chia theo tỷ lệ giá từng khóa (đồng nguyên), nên doanh thu và ghi danh vẫn tính theo khóa.
- Không áp mã giảm giá cho combo. Đã sở hữu một khóa trong combo thì không mua được (409).
- **Hoàn tiền cả gói:** yêu cầu hoàn một khóa sẽ tạo yêu cầu cho mọi khóa trong lần mua đó, và mọi khóa phải đủ điều kiện. Admin duyệt hoặc từ chối một yêu cầu thì cả nhóm được quyết định cùng lúc; số tiền chuyển lại là **tổng** các yêu cầu cùng `orderCode`.

## ⏯️ Xem tiếp video

`POST /api/enrollments/progress/lesson` nhận thêm `positionSeconds` (bỏ qua thì giữ vị trí đã lưu); `GET /api/enrollments/{id}` trả `lastPositionSeconds` theo từng bài. Client tự quyết định tần suất gửi (ví dụ 15 giây một lần); việc lưu vị trí không ghi vào `AuditLog`.

## 👀 Học thử bài miễn phí

Giáo viên đặt `isPreview` khi thêm hoặc sửa bài học (đi qua bản nháp và duyệt như mọi thay đổi nội dung; bỏ qua khi sửa thì giữ nguyên). `GET /api/courses/{id}/preview` (không cần đăng nhập) trả các bài học thử của bản đang bán: tiêu đề, mô tả và link video có chữ ký. Không kèm quiz, tài liệu, bài tập.

## 🗒️ Ghi chú theo bài học

Ghi chú riêng của học viên, có thể gắn mốc video (`atSecond`), tối đa 2.000 ký tự: `GET` / `POST /api/courses/{courseId}/lessons/{lessonId}/notes`, `PUT` / `DELETE /api/notes/{noteId}`. Ghi chú đi theo bài học khi đổi phiên bản, có trong bản xuất dữ liệu và bị xóa khi xóa tài khoản.

## ⏰ Nhắc học

Khi `Reminders:Enabled=true`, job chạy mỗi ngày nhắc học viên chưa hoàn thành khóa và đã nghỉ từ 7 đến 30 ngày (thông báo trong app, kèm email). Mỗi đợt nghỉ chỉ nhắc một lần. Người dùng tắt bằng `PUT /api/user/me/study-reminders?enabled=false`.

## ❤️ Danh sách yêu thích & gợi ý khóa học

`GET /api/wishlist`, `PUT /api/wishlist/{courseId}` (lưu một khóa đang bán, lưu lại không đổi gì), `DELETE /api/wishlist/{courseId}`. `GET /api/courses/recommended?limit=` gợi ý khóa cùng môn và cùng khối với các khóa học viên đã học hoặc đã lưu (khớp môn ưu tiên hơn khớp khối), trong cùng mức khớp thì khóa nhiều học viên hơn đứng trước; bỏ khóa đã sở hữu; chưa có lịch sử thì trả các khóa phổ biến nhất.

## 🎓 Chứng chỉ hoàn thành

`POST /api/enrollments/{id}/certificate` cấp chứng chỉ khi học viên hoàn thành khóa **và đã nộp bài cho mọi bài tập** của phiên bản mình học (chưa cần được chấm); 400 nếu chưa đủ; gọi lại trả đúng chứng chỉ đã cấp, kể cả khi khóa được thêm bài sau đó). `GET` cùng đường dẫn đọc lại. Ai cũng kiểm tra được một mã dạng `EP-7K3Q-XM29-HD4B` (60 bit ngẫu nhiên, không đoán được) qua `GET /api/certificates/{code}` (không cần đăng nhập): trả tên học viên, khóa học, giáo viên và ngày cấp, không trả gì thêm. `GET /api/certificates/{code}/document` (công khai, cùng rate limit) trả trang HTML khổ A4 ngang có mã QR trỏ về trang kiểm tra (địa chỉ lấy từ `App:PublicApiUrl`, đã đặt sẵn trong `docker-compose.prod.yml` từ `API_DOMAIN`; chưa đặt thì dùng header `Host`, chỉ nên như vậy khi chạy local); người dùng chọn "In → Lưu thành PDF" của trình duyệt để có PDF (giữ nguyên tiếng Việt, server không cần font hay thư viện native; image chiseled không có fontconfig nên không dùng QuestPDF/Skia). Mọi chuỗi do người dùng nhập đều được HTML-encode và trang có CSP chặn script. Chưa có PDF dựng ở server.

## 💰 Hoàn tiền cho học viên

1. `POST /api/orders/{orderId}/refund-request` `{ "reason" }`: chỉ cho đơn đã thanh toán (không phải đơn 0đ), trong `Refunds:WindowDays` ngày (mặc định 7) kể từ lúc trả tiền, khi học viên chưa học quá `Refunds:MaxCompletionPercent`% khóa (mặc định 20) và chưa nhận chứng chỉ. Mỗi đơn chỉ yêu cầu được một lần. `GET /api/refund-requests/mine` xem các yêu cầu của mình.
2. Admin xem hàng chờ ở `GET /api/v2/admin/refunds?status=Pending` (cũ nhất trước), **hoàn tiền thủ công trên trang quản trị PayOS** (PayOS không có API hoàn tiền) rồi ghi lại: `POST /api/v2/admin/refunds/{id}/approve` `{ "note": "<mã giao dịch>" }` hoặc `.../reject` `{ "note": "<lý do>" }`.
3. Khi duyệt: đơn chuyển sang trạng thái `Refunded` (không còn tính vào doanh thu), **ghi danh của học viên bị xóa cùng tiến độ, bài nộp và chứng chỉ** (học viên mua lại được nếu muốn) và học viên nhận thông báo. Từ chối thì học viên giữ khóa học.

## 🔀 Phiên bản API

Mọi endpoint truy cập được qua `/api/...` (như trước đây, = v1), `/api/v1/...` và `/api/v2/...`. Swagger có hai tài liệu: `/swagger/v1/swagger.json` và `/swagger/v2/swagger.json`.

**v2 khác v1 ở đúng hai điểm** (còn lại giữ nguyên để chuyển đổi dễ):

| | v1 | v2 |
|---|---|---|
| Đơn hàng đã thanh toán | `status: "Pending"` (tên cũ, giữ để không phá client) | `status: "Paid"` |
| Lỗi do controller tự trả (403 ở `/academic/grades`) | envelope `ApiResponse` (`isSuccess:false`) | RFC 9457 `application/problem+json`, giống mọi lỗi khác |

> `v1` trả `"Pending"` cho đơn **đã thanh toán** là chủ ý, không phải lỗi: tên trạng thái cũ này đã được client hiện có dựa vào, đổi thành `"Paid"` sẽ làm hỏng chúng. Client mới nên dùng v2.

Bộ lọc `?status=` của danh sách đơn hàng nhận cả `Pending` lẫn `Paid` ở cả hai phiên bản. Giá trị lưu trong DB không đổi (số 2), nên không có migration.

**Hợp đồng OpenAPI:** hai tài liệu được commit tại `EducationPlatform/tests/IntegrationTests/Contracts/openapi.v1.json` và `openapi.v2.json`. Integration test so sánh tài liệu sinh ra với bản đã commit, nên đổi/xóa một endpoint hoặc trường mà không chủ ý sẽ làm test đỏ. Khi thay đổi là cố ý: đặt `UPDATE_OPENAPI_SNAPSHOTS=1`, chạy `OpenApiContractTests` một lần, xem diff rồi commit. Sinh client từ hợp đồng này (không cần chạy server): `./scripts/generate-api-client.ps1 -Version v2` (TypeScript, dùng `openapi-typescript`; Flutter dùng `openapi-generator-cli -g dart-dio -i <file>`).
