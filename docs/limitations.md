# ⚠️ Giới hạn đã biết

[← README](../README.md)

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
- Các migration `AddAssignmentSubmissions`, `AddCertificates`, `AddRefundRequests`, `AddAssignmentLineage`, `AddLessonDiscussions`, `AddWishlist`, `AddReviewReply`, `AddCouponScopeAndQuestionModeration`, `AddCourseLastAnnouncement`, `AddRefundStatusConcurrency`, `AddLearningFeatures`, `AddBundles`, `AddSubmissionAttachments`, `AddAssignmentDueDays`, `AddDeadlineReminders` mới chỉ chạy được trên DB của test, chưa áp lên DB thật.
- Chưa làm: chứng chỉ dạng PDF, giỏ hàng tự chọn nhiều khóa (mới có combo do giáo viên gom sẵn), đăng nhập Google/2FA, chia doanh thu và rút tiền cho giáo viên, quét file mồ côi trên Cloudinary; chưa đo hiệu năng các truy vấn thống kê/bài nộp trên dữ liệu lớn.

**Khi đọc số đo**

- Trên Docker Desktop (Windows/WSL2), đồng hồ của máy ảo có thể lệch vài chục giây so với máy thật và nhảy lại khi đồng bộ, khiến k6 báo `max` khoảng 1m12s (thậm chí `min` âm) dù server không chậm (log API không có request nào quá vài giây). Hãy nhìn p95/p99 và `http_req_failed`, không nhìn `max`. Chạy nightly trên GitHub Actions không gặp lỗi này.

**Về rollback phiên bản khóa học:** xem [giới hạn của `basedOn`](features.md#1-luồng-của-giáo-viên-và-duyệt-nội-dung) (không khôi phục mô tả/ảnh bìa).
