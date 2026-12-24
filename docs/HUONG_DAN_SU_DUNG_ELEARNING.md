# HƯỚNG DẪN SỬ DỤNG HỆ THỐNG THI TRỰC TUYẾN & ĐÀO TẠO SỐ ELEARNING
*(Tài liệu hướng dẫn chi tiết toàn bộ các tính năng dành cho Học viên, Giáo viên và Quản trị viên)*

---

## 📌 THÔNG TIN TÀI LIỆU
- **Tên hệ thống:** Hệ thống Thi Trực Tuyến & Đào tạo Số ELearning
- **Phiên bản:** 2.0 (PostgreSQL 17, .NET 10 Web API, React 19 / TypeScript / Vite)
- **Bản Word (.docx):** `HUONG_DAN_SU_DUNG_ELEARNING.docx` chưa cập nhật theo file này. Khi hai bản khác nhau thì theo file `.md`.
- **Ngày ban hành:** Tháng 10 / 2026. **Cập nhật:** 24/12/2026
- **Bản gửi cho người dùng:** `huong-dan/HUONG_DAN_SU_DUNG.md`; bản cho trợ lý AI: `huong-dan/HUONG_DAN_CHO_AI.md`. Tài liệu này có thông tin kỹ thuật và tài khoản mẫu, chỉ dùng nội bộ.
- **Địa chỉ** `http://localhost:5173` trong tài liệu là của máy phát triển; khi dùng thật hãy thay bằng địa chỉ của trung tâm.

---

## MỤC LỤC TÀI LIỆU
1. [Phần 1: Giới thiệu Tổng quan, Đăng ký & Đăng nhập Hệ thống](#phần-1-giới-thiệu-tổng-quan-đăng-ký--đăng-nhập-hệ-thống)
2. [Phần 2: Cẩm nang Sử dụng dành cho Học viên (Student Guide)](#phần-2-cẩm-nang-sử-dụng-dành-cho-học-viên-student-guide)
3. [Phần 3: Cẩm nang Nghiệp vụ dành cho Giáo viên & Quản trị viên (Admin & Teacher Guide)](#phần-3-cẩm-nang-nghiệp-vụ-dành-cho-giáo-viên--quản-trị-viên-admin--teacher-guide)
4. [Phần 4: Cơ chế Bảo mật & Đảm bảo Tính Toàn vẹn](#phần-4-cơ-chế-bảo-mật--đảm-bảo-tính-toàn-vẹn)
5. [Phần 5: Bảng Tổng hợp Tính năng & Phím tắt Thao tác](#phần-5-bảng-tổng-hợp-tính-năng--phím-tắt-thao-tác)
6. [Phần 6: Câu hỏi Thường gặp (FAQ) & Xử lý Sự cố](#phần-6-câu-hỏi-thường-gặp-faq--xử-lý-sự-cố)
7. [Phần 7: Phụ lục Hướng dẫn Khởi chạy (Dành cho Kỹ thuật)](#phần-7-phụ-lục-hướng-dẫn-khởi-chạy-dành-cho-kỹ-thuật)

---

## PHẦN 1: GIỚI THIỆU TỔNG QUAN, ĐĂNG KÝ & ĐĂNG NHẬP HỆ THỐNG

### 1.1. Giới thiệu Nền tảng ELearning
ELearning là giải pháp thi trực tuyến và đào tạo số chuyên nghiệp, được xây dựng theo chuẩn kiến trúc Clean Architecture hiện đại: Backend .NET Core API hiệu năng cao kết hợp cơ sở dữ liệu quan hệ PostgreSQL 17 và giao diện người dùng React / TypeScript / Vite mượt mà, phản hồi tức thì.

**Các đặc tính nổi bật:**
- **Tự động lưu bài tức thời (Autosave):** Từng câu trả lời của thí sinh được tự lưu về máy chủ khoảng nửa giây sau khi ngừng sửa, có dòng trạng thái đã lưu / chưa lưu trên màn hình.
- **Chống gian lận & Giám sát làm bài:** Tự động phát hiện và ghi nhận các sự kiện thí sinh chuyển tab, mất tiêu điểm hoặc thoát cửa sổ làm bài.
- **Hỗ trợ đa dạng loại câu hỏi:** Trắc nghiệm 1 đáp án, Trắc nghiệm nhiều lựa chọn (hỗ trợ chấm từng phần Partial Scoring), Đúng / Sai, Điền từ ngữ / Số học (hỗ trợ sai số dung sai), và Tự luận (gửi ảnh bài làm, giáo viên chấm tay kèm nhận xét).
- **Kho Video bài giảng đa nguồn:** Tích hợp phát YouTube (chuẩn, Shorts, Live), Google Drive preview và Video tệp trực tiếp MP4/WebM không quảng cáo.
- **Đề thi nhiều phiên bản (Multi-version):** Cho phép xuất bản phiên bản mới mà vẫn bảo lưu nguyên vẹn lịch sử kết quả của các phiên bản cũ.
- **Quản trị linh hoạt:** Bật/tắt tự đăng ký học viên, mở/khóa xem chi tiết đáp án chỉ bằng 1 cú nhấp chuột.

---

### 1.2. Hướng dẫn Đăng ký Tài khoản (Dành cho Học viên mới)
Khi tính năng tự đăng ký được Quản trị viên kích hoạt:
1. Mở trình duyệt Web, truy cập liên kết: `http://localhost:5173/register` (hoặc bấm **Đăng ký ngay** tại trang Đăng nhập).
2. Điền đầy đủ các thông tin:
   - **Tên đăng nhập (Username):** Viết liền không dấu, từ 3 đến 50 ký tự (Ví dụ: `nguyenvanan`).
   - **Họ và tên đầy đủ:** Nhập tên có dấu (Ví dụ: `Nguyễn Văn An`).
   - **Địa chỉ Email:** Nhập email cá nhân đang dùng (có thể dùng để đăng nhập).
   - **Mật khẩu:** Nhập mật khẩu tối thiểu 8 ký tự (nên gồm cả chữ và số).
   - **Xác nhận mật khẩu:** Nhập lại chính xác mật khẩu vừa đặt.
3. Tích ô đồng ý điều khoản rồi nhấn **Đăng ký**.

> ⚠️ **Lưu ý khi tính năng Tự đăng ký bị khóa:**  
> Trang Đăng nhập không còn lời mời đăng ký. Mở thẳng trang Đăng ký thì thấy thông báo chức năng tự đăng ký đang tạm khóa và nút **Đăng ký (Đang tạm khóa)** không bấm được. Hãy liên hệ quản trị viên hoặc giáo viên để được cấp tài khoản.

---

### 1.3. Hướng dẫn Đăng nhập Hệ thống
1. Truy cập địa chỉ hệ thống trên trình duyệt: `http://localhost:5173/login`.
2. Nhập **Tên đăng nhập** (hoặc email) và **Mật khẩu** được cấp.
3. Bấm nút **Đăng nhập**. Hệ thống tự mở trang đầu tiên theo tài khoản:
   - **Học viên:** trang **Thông tin** (`/student/attendance`).
   - **Quản trị viên:** trang **Tổng quan** (`/admin/dashboard`).
   - **Giáo viên:** trang đầu tiên mà tài khoản có quyền; mặc định là **Điểm danh** (`/admin/attendance`).
   - **Trợ giảng:** trang **Lịch dạy & lương của tôi** (`/admin/my-teaching`) khi chưa được cấp thêm quyền.

> 💡 Máy phát triển có sẵn tài khoản mẫu `admin`, `teacher01`, `student01`, `student02`; mật khẩu xem ở `09-van-hanh.md` mục 3. Hệ thống dùng thật không có các tài khoản học viên và giáo viên mẫu này.

---

### 1.4. Đổi Mật khẩu & Quản lý Thông tin Cá nhân
Để bảo vệ tài khoản, người dùng nên đổi mật khẩu ngay sau lần đăng nhập đầu tiên:
1. Bấm vào tên người dùng → **Tài khoản** (`/profile`) → **Đổi mật khẩu**.
2. Nhập Mật khẩu hiện tại, sau đó nhập Mật khẩu mới và Xác nhận lại.
3. Bấm **Đổi mật khẩu**.
4. Khi cần kết thúc phiên làm việc trên máy tính công cộng, bấm menu Avatar -> Chọn **Đăng xuất** để xóa phiên đăng nhập an toàn.

---

## PHẦN 2: CẨM NANG SỬ DỤNG DÀNH CHO HỌC VIÊN (STUDENT GUIDE)

### 2.1. Thanh Điều Hướng & Các Phân Hệ Chính
Menu của học viên có bốn mục (trên điện thoại nằm ở thanh dưới cùng):
- **Thông tin (`/student/attendance`):** điểm danh, điểm BTVN, nhận xét và Điểm tháng.
- **Phòng luyện (`/student/exams`):** đề luyện theo mục, các đề được giao, bảng xếp hạng.
- **Video bài giảng (`/student/videos`):** video của lớp mình, kèm tài liệu và đề luyện.
- **Lịch sử thi (`/student/history`):** các lượt đã làm.

---

### 2.2. Phòng Luyện & Các Đề Được Giao
- **Phòng luyện:** mỗi mục là một ô ghi số đề và tiến độ đã làm; trang này không liệt kê đề. Bấm vào ô để mở mục:
  - Mục có mục con thì hiện tiếp các ô mục con, và ô **Đề chung** nếu có đề nằm ngay trong mục. Bấm tiếp vào ô để thấy đề.
  - Mục không có mục con thì hiện danh sách đề, 9 đề mỗi trang, có ô tìm trong mục.
- **Tìm nhanh ở Phòng luyện:** bấm nút tên mục để lọc các ô, hoặc gõ vào ô tìm kiếm để tìm đề trong toàn Phòng luyện (hiện tối đa 30 đề).
- **Các đề được giao (`/student/exams/assigned`):** mở từ ô cùng tên ở Phòng luyện; bảng mọi đề chấm điểm bạn được phép làm và đề luyện được giao cho bạn, đề giao sau nằm trên; lọc theo trạng thái và tìm theo tên. Hạn nộp ghi ở đây là hạn **của riêng bạn**: giáo viên có thể đặt giờ đóng khác nhau cho từng lớp hoặc từng học viên.
- **Đề của mọi học viên và đề được gán:** có đề ai cũng làm được, có đề chỉ dành cho lớp hoặc học viên được gán.
- **Bảng xếp hạng:** xếp hạng theo tháng trong lớp, theo điểm trung bình; bằng điểm thì ai làm nhiều đề hơn đứng trên.

Trước khi vào làm, hãy đọc thời lượng, số lượt còn lại và hướng dẫn của đề.

---

### 2.3. Quy Trình Làm Bài Thi Trực Tuyến Từ A Đến Z (Exam Player)
Khi bấm **Bắt đầu làm bài**, học viên sẽ bước vào giao diện phòng thi chuyên nghiệp:

#### 1. Các thành phần trên màn hình phòng thi
- **Đồng hồ đếm ngược (Exam Timer):** Luôn hiển thị ở góc trên màn hình. Đồng hồ đổi màu khi còn 5 phút, và đổi màu lần nữa kèm chữ "Sắp hết giờ" khi còn 1 phút. Đề không giới hạn giờ thì không có đồng hồ.
- **Tiến độ làm bài:** Hiển thị số câu đã hoàn thành (Ví dụ: *Đã trả lời 18/40 câu*).
- **Bảng danh sách câu hỏi (Question Navigation Panel):** Đánh số từ câu 1 đến câu N. Mã màu trực quan:
  - *Màu xám:* Câu hỏi chưa trả lời.
  - *Màu xanh dương:* Câu hỏi đã chọn hoặc đã điền đáp án thành công.
  - *Cả ô màu vàng, có lá cờ:* Câu hỏi được bạn đánh dấu xem lại.
- **Nút "Đánh dấu xem lại":** Cho phép bạn gắn cờ những câu phân vân để dễ dàng click quay lại kiểm tra trước khi nộp bài.

#### 2. Hướng dẫn thao tác theo từng dạng câu hỏi

| Dạng câu hỏi | Thao tác của Học sinh | Đặc điểm tính điểm |
| :--- | :--- | :--- |
| **Trắc nghiệm chọn 1 (Single Choice)** | Click vào nút tròn (Radio) của 1 phương án duy nhất (A, B, C hoặc D). Muốn đổi đáp án chỉ cần click phương án khác. | Đúng nhận trọn điểm, sai nhận 0 điểm. |
| **Trắc nghiệm nhiều đáp án (Multiple Choice)** | Click vào ô vuông (Checkbox) của các phương án đúng. Câu hỏi có thể có 2, 3 hoặc nhiều đáp án đúng. | Phải chọn đúng và đủ mới có điểm. Riêng câu được giáo viên bật *chấm từng phần* thì đúng một phần vẫn có điểm, chọn sai bị trừ. |
| **Đúng / Sai (True / False)** | Click chọn nút "Đúng" hoặc nút "Sai" theo nhận định của đề bài. | Chấm điểm chuẩn xác theo đáp án. |
| **Điền từ ngữ / Số học (Fill In)** | Nhập trực tiếp câu trả lời vào ô trống. Với câu hỏi số học, có thể nhập số nguyên hoặc thập phân (hỗ trợ dấu chấm hoặc dấu phẩy). | Hỗ trợ dung sai sai số (Tolerance) và không phân biệt chữ hoa/thường. |
| **Tự luận (Essay)** | Làm bài trên giấy, chụp lại rồi bấm **Chọn ảnh từ máy** để gửi ảnh (không có ô gõ lời giải; tối đa 10 ảnh mỗi câu, mỗi ảnh 10 MB). Có thể xóa, đổi thứ tự trang trước khi nộp. | Đầu câu ghi rõ số điểm hoặc "không tính điểm". Câu có điểm được giáo viên chấm sau khi nộp. |

> 💡 **Cơ chế Lưu bài tự động (Autosave):**  
> Hệ thống gửi câu trả lời về máy chủ khoảng nửa giây sau khi bạn ngừng sửa. Nhìn dòng trạng thái ở đầu trang: còn *chưa lưu* thì đừng đóng trình duyệt. Khi mất mạng, hệ thống tự gửi lại lúc có mạng. Câu đã lưu vẫn còn khi bạn đăng nhập lại, kể cả trên máy khác, nhưng **đồng hồ vẫn chạy** trong lúc bạn rời trang.

#### 3. Ghi nhận khi rời trang làm bài
- Hệ thống ghi lại các lần chuyển tab, rời cửa sổ, thoát toàn màn hình, mất mạng và dán nội dung để giáo viên xem. Bạn không bị chặn và không có hộp thoại cảnh báo.
- Mở cùng một bài ở nhiều tab thì có cảnh báo; hãy chỉ giữ một tab.

#### 4. Nộp bài thi
- **Nộp bài chủ động:** bấm **Nộp bài** ở cuối trang. Hộp thoại cho biết đã trả lời bao nhiêu câu, còn bao nhiêu câu bỏ trống, đang đánh dấu xem lại hoặc chưa lưu. Bấm **Nộp bài** để hoàn tất, hoặc **Làm tiếp**. Sau khi nộp không sửa được câu trả lời.
- **Ảnh bài làm đang tải lên:** phải chờ tải xong mới nộp được; ảnh lỗi thì thử lại hoặc nộp không kèm ảnh.
- **Hết giờ:** hệ thống tự nộp các câu đã lưu.

---

### 2.4. Tra Cứu Kết Quả & Xem Lời Giải Chi Tiết
Sau khi nộp bài, màn hình kết quả hiển thị những phần mà đề cho phép xem:
- **Vòng điểm:** Điểm đạt được trên điểm tối đa (Ví dụ: 8.5 / 10) và tỉ lệ phần trăm.
- **Đánh giá kết quả:** Hiển thị huy hiệu **ĐẠT** (Màu xanh lá) nếu đạt trên điểm chuẩn quy định, hoặc **CHƯA ĐẠT** (Màu đỏ) nếu dưới điểm chuẩn.
- **Thống kê:** Thời gian làm bài và số câu trả lời đúng.
- **Đề có tự luận chờ chấm:** thấy trước *điểm phần tự động chấm*; tổng điểm và Đạt / Chưa đạt có sau khi giáo viên chấm xong.
- **Tải bài làm của tôi (.md):** tải file ghi lại các câu trả lời của mình (không có đáp án).
- **Chính sách xem lại đề thi (Review Policy):**
  - *Khi Giáo viên đang khóa xem lại:* Hiển thị icon ổ khóa 🔒 kèm thông báo *"Kết quả bài thi đã được ghi nhận. Chi tiết câu hỏi và đáp án sẽ hiển thị sau khi giáo viên / quản trị viên mở quyền xem lại."*
  - *Khi Giáo viên mở quyền xem lại:* Bạn sẽ xem được toàn bộ danh sách câu hỏi trong đề, với: Phương án bạn đã chọn (Badge xanh nếu đúng, Badge đỏ nếu sai), Đáp án đúng của đề và Lời giải thích của giáo viên.
  - *Quyền xem lại có thể khác nhau theo lớp hoặc từng học viên.* Có đề chỉ mở lời giải khi mọi lớp đã hết giờ và không còn ai đang làm.

---

### 2.5. Kho Video Bài Giảng Đa Nguồn (`/student/videos`)
Hệ thống trang bị kho video bài giảng hiện đại, hỗ trợ nhiều nguồn học liệu phong phú:
- **YouTube tiêu chuẩn & YouTube Shorts:** Hỗ trợ cả video bài giảng thông thường và các video ngắn (Shorts) với định dạng `youtube.com/shorts/...` chạy cực kỳ mượt mà.
- **YouTube Live stream:** Xem các buổi livestream giảng bài trực tiếp.
- **Google Drive preview:** Xem video lưu trữ trên Google Drive trường học mà không cần cấp quyền tải về máy.
- **Video trực tiếp (MP4 / WebM):** phát bằng trình phát của trình duyệt.
- **Lọc:** theo chuyên đề, lớp học và tháng.

Bấm vào một video để mở trang xem bài giảng. Tùy video, trang này có thêm:
- **Tài liệu:** xem tài liệu PDF của bài, cạnh hoặc thay cho video.
- **Luyện đề:** làm đề luyện ngay cạnh video; có nhiều đề thì chọn một đề.
- **Bài tập về nhà:** mở file PDF bài tập để xem. Đây chỉ là tài liệu: không làm bài, không nộp và không chấm điểm trên hệ thống. Điểm BTVN ở trang Thông tin là điểm bài giao trên lớp do giáo viên nhập, không lấy từ file này.

---

### 2.6. Trang Thông Tin & Lịch Sử Thi
- **Thông tin (`/student/attendance`):** chọn tháng và lớp để xem Điểm tháng, điểm danh, điểm BTVN và nhận xét từng buổi. Nút **Xem nhận xét** mở báo cáo của tháng: tổng kết và nhận xét từng buổi.
- **Lịch sử thi (`/student/history`):** hai khung **Đề chấm điểm** và **Đề luyện**. Từ đây xem lại kết quả, hoặc tạo đề luyện từ các câu làm sai.

---

## PHẦN 3: CẨM NANG NGHIỆP VỤ DÀNH CHO GIÁO VIÊN & QUẢN TRỊ VIÊN (ADMIN & TEACHER GUIDE)

Mỗi người chỉ thấy các mục menu mà tài khoản có quyền (xem bảng ở mục 5.1). Trên màn hình hẹp, menu mở bằng nút ở góc trên.

### 3.1. Tổng Quan (`/admin/dashboard`)
Chọn tháng ở đầu trang để xem:
- **Bốn số liệu:** học viên, lớp, đề thi, câu hỏi.
- **Học sinh cần chú ý**, học viên đứng đầu theo lớp và học viên mới.
- **Đề đang mở và sắp diễn ra.**

Số bài tự luận đang chờ chấm là số đỏ ở menu **Chấm tự luận** (mục 3.6).

---

### 3.2. Quản Lý Người Dùng & Điều Khiển Tự Đăng Ký (`/admin/users`)

#### 1. Bật / Tắt tính năng tự đăng ký học viên chỉ với 1 click
Ngay đầu trang Quản lý Người dùng có thẻ **"Cấu hình Đăng ký tài khoản học sinh"**:
- **Nếu đang MỞ:** Nút bấm hiển thị **"Khóa tự đăng ký"** (Màu đỏ). Học sinh bên ngoài có thể tự vào đăng ký tài khoản.
- **Nếu đang KHÓA:** Nút bấm hiển thị **"Mở tự đăng ký"** (Màu xanh lá). Học sinh bên ngoài không thể tự đăng ký, bảo đảm an toàn dữ liệu.
- **Thao tác:** Quản trị viên chỉ cần click 1 lần vào nút này. Cấu hình sẽ được lưu vào cơ sở dữ liệu và có hiệu lực tức thì mà không cần khởi động lại máy chủ.

#### 2. Quản lý tài khoản học sinh và giáo viên
- **Thêm người dùng mới:** Nhấn **Tạo mới**, nhập họ tên, tên đăng nhập, email, chọn vai trò; với học viên có thể xếp lớp luôn. Bỏ trống mật khẩu thì hệ thống tạo mật khẩu tạm và chỉ hiện một lần. Không chọn vai trò thì là học viên.
- **Tạo nhiều tài khoản:** **Import Excel** (tối đa 500 tài khoản mỗi file).
- **Khóa / Kích hoạt tài khoản:** đổi trạng thái của tài khoản. Người bị khóa bị đăng xuất khỏi mọi thiết bị.
- **Đặt lại mật khẩu:** mở trang chi tiết người dùng → **Đặt lại mật khẩu**, rồi gửi mật khẩu tạm cho người đó.

> ⚠️ Tài khoản khóa quá **90 ngày** (số ngày do kỹ thuật cấu hình) bị **xóa vĩnh viễn** cùng bài thi, điểm và điểm danh. Muốn giữ lịch sử của học sinh đã nghỉ thì đừng khóa tài khoản, hoặc nhờ kỹ thuật tắt tính năng này (`09-van-hanh.md` mục 1).

---

### 3.3. Quản Lý Lớp Học & Phân Phối Học Viên (`/admin/classes`)
Người có quyền điểm danh mở trang này sẽ thấy bảng điểm theo tháng của lớp đang chọn; bấm **Chỉnh sửa** để đổi tên, tạo, xóa lớp hoặc sang danh sách lớp đầy đủ.

1. **Tạo lớp học mới:** Nhập Tên lớp (Ví dụ: `Lớp 12A1`), Mã lớp (`12A1-2026`, không đổi được sau khi tạo), Niên khóa, Ngày bắt đầu, Ngày kết thúc và **Giáo viên chủ nhiệm**. Giáo viên chủ nhiệm là người điểm danh lớp, **chấm tự luận** của học sinh trong lớp và nhận email bài nộp. Lớp chưa có giáo viên chủ nhiệm thì chỉ quản trị viên chấm được.
2. **Thêm học viên vào lớp:** Tìm kiếm học sinh theo tên hoặc mã và thêm vào lớp học.
3. **Tác dụng của Lớp học:** Dùng để phân quyền giao bài thi chỉ định (chỉ học sinh trong lớp mới được thi) và chia sẻ video bài giảng cho riêng lớp đó.

---

### 3.4. Quản Lý Ngân Hàng Câu Hỏi (Question Bank)

#### 1. Phân loại Chuyên đề môn học (`/admin/categories`)
Tạo các chuyên đề để nhóm câu hỏi theo chủ đề (Ví dụ: `Toán - Giải tích`, `Lập trình C#`, `Tiếng Anh - Ngữ pháp`...).

#### 2. Tạo câu hỏi mới (`/admin/questions/create`)
Trình soạn thảo câu hỏi hỗ trợ các tính năng cao cấp:
- **Soạn thảo Markdown & Code block:** Hỗ trợ in đậm, in nghiêng, danh sách, công thức và khối mã nguồn có syntax highlighting.
- **Nút "Chèn ảnh" trực quan:** Bạn có thể chọn file ảnh từ máy tính (hỗ trợ JPG, PNG, GIF, WebP). Hệ thống sẽ tự động tối ưu hóa, lưu trữ an toàn theo mã băm SHA-256 và chèn thẻ ảnh Markdown vào đúng vị trí con trỏ.
- **Cấu hình Chấm từng phần (Partial Scoring):** Đối với câu trắc nghiệm nhiều đáp án, bật tính năng này để học sinh chọn đúng 2/3 đáp án vẫn được 66.7% số điểm của câu.
- **Giải thích chi tiết:** Soạn lời giải thích để học sinh đọc hiểu sau khi được mở quyền xem lại bài thi.

#### 3. Nhập câu hỏi hàng loạt từ Excel (Import Excel)
Để tiết kiệm thời gian khi đưa hàng trăm câu hỏi vào hệ thống:
1. Tại trang Ngân hàng câu hỏi, nhấn **Import Excel** rồi tải file mẫu (`mau-import-cau-hoi.xlsx`) trong hộp thoại.
2. Điền dữ liệu theo các cột của file mẫu, không đổi tên cột. File không có cột điểm vì điểm đặt ở từng đề; file cũ còn cột điểm vẫn nhập được, giá trị đó bị bỏ qua.
3. Chọn file vừa điền (tối đa 5 MB, 1.000 câu) và bấm **Kiểm tra**. Dòng nào lỗi thì hệ thống ghi rõ để bạn sửa.
4. Hết lỗi thì bấm **Import**.

#### 4. Nhập đề thi từ file Word / PDF nhờ AI (Nhập đề từ file)
Dùng khi đã có sẵn đề Word, PDF hoặc ảnh chụp, có công thức và hình vẽ. Vào Ngân hàng câu hỏi → **Nhập đề từ file**.

1. **Tải prompt:** bấm **Tải prompt & hướng dẫn chi tiết** (phần A cho giáo viên, phần B cho AI).
2. **Chuẩn bị đề cho AI:** đề Word thì bấm **Chuyển đề Word cho AI** để được file `…-cho-AI.md`; **không gửi thẳng file `.docx`** cho AI. Đề PDF / ảnh thì gửi thẳng.
3. **Gửi AI** (Claude, ChatGPT, Gemini…) file prompt và file đề, nhắn *"Làm đúng theo PHẦN B"*. Lưu kết quả thành file `.md`.
4. **Chọn kiểu nhập:** *Import chuyên đề* (cả file một chuyên đề) hoặc *Import đề thi* (mỗi câu một chuyên đề, câu không chọn vào *Chưa phân loại*).
5. **Chọn file `.md`**, rồi chọn **file Word gốc** để tự lấy hình, hoặc **file PDF** để khoanh cắt hình.
6. **Đối chiếu bản xem trước với đề gốc** (công thức, phương án, đáp án, bảng), sửa câu sai bằng nút ✏️.
7. Chọn việc cần làm rồi bấm **Import**:
   - **Chỉ nhập vào kho**: câu hỏi vào ngân hàng, chưa có đề.
   - **Tạo đề gồm tất cả câu**: đề nháp có mọi câu trong file, lấy điểm ghi trong file nếu có.
   - **Tạo đề bốc ngẫu nhiên từ file này**: mỗi học viên nhận một số câu ngẫu nhiên của file. Bốc chung cả file, theo loại câu hoặc theo mức độ, và đặt điểm cho mỗi câu bốc.

   Hai cách sau cần quyền tạo đề, và đề tạo ra là bản nháp: hãy kiểm tra rồi mới xuất bản.

Mỗi lần nhập được lưu thành một **ngân hàng nhỏ** mang tên file, dùng lại được để bốc câu cho đề khác.

> **Đề có bảng** (biến thiên, xét dấu, số liệu, tần số…): bảng được nhập dưới dạng ảnh. Nếu bảng trong file Word được gõ bằng Table, hãy lưu thêm đề thành PDF và khoanh cắt bảng ở bước 5.

Chi tiết từng bước và bảng lỗi thường gặp nằm trong phần A của file prompt.

---

### 3.5. Xây Dựng, Xuất Bản & Quản Trị Đề Thi (`/admin/exams`)

#### 1. Tạo đề thi mới
Bấm tạo đề mới và thiết lập các thông số. Giá trị điền sẵn: mọi học viên, 1 lượt, 50 phút, đạt 70%, xem điểm và đáp án ngay sau khi nộp. **Muốn giữ kín đáp án thì đổi quyền xem lại trước khi xuất bản.**
- **Loại đề:** tính điểm hoặc luyện tập.
- **Tên đề thi & Mã đề:** Ví dụ `Kiểm tra Giữa kỳ 1 - Lập trình C#` (Mã: `CS-MID-01`).
- **Thời lượng:** Số phút làm bài (Ví dụ: 45 phút, 60 phút, 90 phút).
- **Điểm đạt yêu cầu:** Tỉ lệ phần trăm để xếp loại Đạt (Ví dụ: 50% hoặc 60%).
- **Khung giờ thi:** Đặt ngày giờ Bắt đầu và Kết thúc mở đề.
- **Số lượt thi tối đa:** Đặt 1 lượt (cho kỳ thi chính thức) hoặc nhiều lượt (cho đề ôn tập).
- **Ai được làm:**
  - **Mọi học viên** (`PUBLIC`).
  - **Lớp & người được gán** (`ASSIGNED`): chỉ lớp hoặc học viên được gán mới thấy đề.
- **Giáo viên chấm tự luận:** bật (mặc định) thì câu tự luận tính vào tổng điểm và bài có làm tự luận chờ giáo viên chấm; tắt thì câu tự luận không tính điểm. Có ở cả đề tính điểm và đề luyện. Không đổi được sau khi phát hành.
- **Bảo mật đề:** Tick chọn *Xáo trộn thứ tự câu hỏi* và *Xáo trộn thứ tự phương án* để mỗi học sinh có một mã đề hiển thị khác nhau, hạn chế nhìn bài nhau. Câu hỏi chỉ được xáo trong từng phần (trắc nghiệm, đúng sai, trả lời ngắn), không trộn giữa các phần.

#### 2. Trình dựng đề thi (Version Builder)
Tại trang đề, bấm **Soạn câu hỏi & Xuất bản** để mở trang soạn (các tab Câu hỏi, Cấu hình, Xem trước, Publish).

1. Thêm câu hỏi từ ngân hàng: lọc theo chuyên đề, độ khó và chọn câu; hoặc thêm quy tắc bốc ngẫu nhiên, kể cả bốc từ một ngân hàng nhỏ.
2. **Phân bổ điểm số:** Câu trong ngân hàng không có điểm, điểm do bạn đặt cho từng đề (từ 0,01 đến 100, ví dụ 0,2 hoặc 0,25). Đặt từng câu, hoặc dùng thẻ **Cân đối điểm** để đặt theo loại câu hay chia đều theo tổng điểm. Còn câu chưa có điểm thì chưa xuất bản được.
3. Mở tab **Publish**, bấm **Kiểm tra**, sửa các lỗi được liệt kê rồi bấm **Publish**.

> 💡 **Cơ chế Đóng băng Snapshot Đề thi:**  
> Khi bạn bấm *Xuất bản*, hệ thống sẽ tạo một bản snapshot độc lập lưu trữ toàn bộ nội dung câu hỏi và đáp án của đề thi tại thời điểm đó. Dù sau này bạn có chỉnh sửa hoặc xóa câu hỏi trong Ngân hàng câu hỏi, đề thi đã xuất bản vẫn được bảo toàn nguyên vẹn 100%, không bao giờ bị sai lệch kết quả!

#### 3. Bật / Tắt Quyền xem kết quả chỉ với 1 Click
Tại trang chi tiết đề thi (`/admin/exams/:id`), quản trị viên có thẻ điều khiển **Quyền xem lại kết quả bài thi**:
- **Nút "Mở cho học sinh xem chi tiết":** Khi ca thi kết thúc, bấm nút này để toàn bộ thí sinh được xem chi tiết bài làm, đáp án đúng và lời giải thích.
- **Nút "Khóa xem lại chi tiết":** Khóa quyền xem lại tức thì nếu cần bảo mật đề cho các ca thi tiếp theo.

#### 4. Giờ đóng và quyền xem lại riêng cho từng lớp, từng học viên
Đề gán cho lớp hoặc học viên có hai bảng **Lớp được gán** và **Người được gán**. Mỗi dòng đặt được **Đóng đề lúc** (không muộn hơn giờ đóng chung của đề) và **Xem lại lời giải**; dòng học viên có thêm **Ghi chú**.

| | Đóng đề lúc | Xem lại lời giải |
| :--- | :--- | :--- |
| **Dòng học viên có đặt riêng** | Theo dòng học viên | Theo dòng học viên |
| **Dòng học viên để trống** | Theo lớp; không thuộc lớp nào được gán thì theo giờ chung | Theo lớp; không thuộc lớp nào được gán thì theo đề |
| **Dòng lớp để trống** | Theo giờ chung | Theo đề |
| **Học viên thuộc nhiều lớp được gán** | Theo lớp đóng **muộn nhất** | Chỉ cần **một lớp mở** là xem được |

> ⚠️ Khóa xem lại ở lớp A mà lớp B đang mở thì học viên học cả hai lớp vẫn xem được đáp án. Muốn khóa riêng em đó, hãy gán thêm em ở bảng **Người được gán** và đặt quyền xem lại ở dòng đó.

Đề đang mở cho mọi học viên chỉ dùng giờ đóng chung. Muốn học viên xem lại bài thì đề còn phải cho xem điểm.

#### 5. Gửi link đề cho học sinh
Bấm nút sao chép link ở danh sách đề, trang chi tiết đề hoặc trang Phòng luyện, rồi dán vào Zalo. Link ghi tên đề, ví dụ `…/student/exams/De-HK2-Toan-12-2025-2026`.

- Đề phải phát hành rồi mới có link. **Kiểm tra tên đề trước khi phát hành:** sửa tên sau đó thì link vẫn mang tên cũ.
- Hai đề cùng tên thì link của đề phát hành sau có thêm `-2`, `-3`.
- Link không mở quyền: học sinh phải đăng nhập và được làm đề đó. Học sinh ngoài danh sách gán thấy "Không tìm thấy đề thi".
- Link cũ dạng mã dài đã gửi vẫn dùng được.

---

### 3.6. Giám Sát Phòng Thi, Chấm Tự Luận & Xuất Báo Cáo

Trang **Kết quả & lượt thi** của đề (`/admin/exams/:id/results`) có các tab Kết quả, Lượt thi, Chấm tự luận, Thống kê câu hỏi và Sửa nội dung.

#### 1. Theo dõi lượt thi (tab Lượt thi)
- Danh sách lượt thi có hạn nộp và số sự kiện rời trang, tự làm mới mỗi 30 giây.
- **Xem bài làm:** mở câu trả lời của học viên.
- **Gia hạn:** cộng thêm phút cho riêng một học viên gặp sự cố. Gia hạn xong, nhắc học viên chờ báo đã lưu rồi tải lại trang làm bài để đồng hồ nhận giờ mới.
- **Buộc nộp:** kết thúc lượt đang làm và chấm điểm. **Hủy lượt:** lượt đó không được tính.

Tab **Thống kê câu hỏi** có bảng học sinh × câu: mỗi học viên đúng, sai câu nào.

#### 2. Chấm bài tự luận (Manual Grading)
1. Mở menu **Chấm tự luận** (`/admin/essay-grading`). Số đỏ trên menu là số bài đang chờ chấm; một học sinh ở một đề là một bài, dù nộp mấy lượt.
2. Chọn đề, rồi chọn học sinh. Danh sách mở sẵn ở các em chờ chấm; đổi bộ lọc để xem em đã chấm.
3. Màn hình chỉ hiện các câu tự luận em đó đã làm: nội dung câu hỏi, đáp án gợi ý và ảnh bài làm (bấm vào ảnh để phóng to).
4. Nhập số điểm chấm (từ 0 đến điểm tối đa của câu, tối đa 2 chữ số thập phân) và nhập **Nhận xét của giáo viên**.
5. Điểm và nhận xét tự lưu khi ngừng gõ hoặc rời ô; dòng chữ dưới câu hiện **Đã lưu lúc …** là xong. Hệ thống sẽ tự động cập nhật lại tổng điểm và xếp loại cho học sinh. Câu đã chấm vẫn sửa được điểm.

- **Ai có quyền chấm tự luận đều thấy và chấm được bài của học sinh mọi lớp**, không chỉ lớp mình chủ nhiệm. Giáo viên có sẵn quyền; trợ giảng cần được quản trị viên cấp.
- Số đỏ tự cập nhật khi mở trang, chấm xong hoặc quay lại tab trình duyệt; để yên thì tối đa 1 phút.
- Đề luyện có tự luận: học sinh có làm phần này chỉ có tổng điểm và xem lại được bài sau khi chấm xong.
- Chỉ có bài của đề bật "Giáo viên chấm tự luận" và học sinh có làm phần tự luận.
- Tab **Chấm tự luận** trong trang kết quả của từng đề vẫn dùng được; số trên tab là số câu đang chờ.

**Email cho giáo viên chủ nhiệm** (khi kỹ thuật đã bật): mỗi bài nộp gửi một email kèm bài làm và ảnh. Cột "Email giáo viên" ở tab **Lượt thi** cho biết đã gửi hay lỗi; bấm **Gửi lại** khi gửi lỗi, hoặc sau khi gán giáo viên chủ nhiệm cho lớp.

#### 3. Sửa đáp án, hủy câu, sửa chữ (tab Sửa nội dung)
**Sai đáp án:** có hiệu lực ngay trên phiên bản đang chọn.
1. Sửa đáp án đúng của câu, hoặc bấm **Hủy câu** (mọi học viên được trọn điểm câu này; câu tự luận không tính điểm thì vẫn không tính).
2. Bấm **Lưu & chấm lại**, nhập lý do và xác nhận. Hệ thống chấm lại mọi bài đã nộp của phiên bản đó và lưu lịch sử điểm.

Câu đã hủy không khôi phục được trên phiên bản đó.

**Sai chữ** (nội dung câu, phương án): hệ thống tạo một **bản nháp mới**, đề đang dùng giữ nguyên. Học viên chỉ thấy chữ mới sau khi bạn phát hành bản nháp, và người đã nộp sẽ có lượt làm mới trên phiên bản đó. Đề có xáo trộn hoặc bốc câu ngẫu nhiên thì không sửa chữ ở tab này được, hãy tạo phiên bản mới từ trang đề.

#### 4. Xuất Báo cáo Kết quả ra file Excel
Nhấn nút **Xuất Excel** tại trang kết quả đề thi. File gồm: tên đăng nhập, họ tên, email, lượt, trạng thái, giờ bắt đầu, giờ nộp, thời gian làm, điểm, điểm tối đa, phần trăm, số câu đúng, tổng số câu, kết quả và lượt nào là điểm chính thức. File không có cột lớp.

---

### 3.7. Quản Lý Kho Video Bài Giảng Đa Nguồn (`/admin/videos`)
Quản trị viên có thể thêm bài giảng từ nhiều nguồn khác nhau:
- **YouTube thông thường & YouTube Shorts:** Dán link YouTube (dạng `watch?v=...` hoặc `shorts/...`). Hệ thống sẽ tự động bóc tách Video ID và lấy ảnh bìa đại diện (Thumbnail HD).
- **Google Drive video:** Dán liên kết chia sẻ Google Drive (chú ý đặt quyền *"Bất kỳ ai có đường liên kết đều có thể xem"*).
- **File video trực tiếp (MP4 / WebM):** Dán URL trực tiếp tới file video.
- **Phân quyền:** Gán Chuyên đề và chọn một hoặc nhiều Lớp học được xem video.
- **Tài liệu PDF:** dán link Google Drive; học viên xem cạnh video.
- **Bài tập về nhà:** dán link Google Drive của file bài tập. Học viên chỉ mở để xem, không làm, nộp hay được chấm trên hệ thống. Để trống khi sửa là gỡ bài tập.
- **Đề luyện:** gắn tối đa 20 đề; học viên bấm **Luyện đề** để làm.
- **Nhập nhiều video:** dùng file Excel theo mẫu (tối đa 200 video).

Muốn học viên làm bài và có điểm trên hệ thống thì tạo đề rồi gắn vào **Đề luyện**, đừng dùng link bài tập về nhà.

---

### 3.8. Các Phân Hệ Khác
| Mục menu | Dùng để |
| :--- | :--- |
| **Điểm danh** | Điểm danh, nhập điểm BTVN và nhận xét từng buổi; tạo ảnh báo cáo gửi phụ huynh. Từ ngày mốc do kỹ thuật đặt, báo cáo in cả nhận xét riêng của học sinh lẫn nhận xét của nhóm |
| **Phòng luyện** | Tạo mục và xếp đề vào từng mục cho học viên; đề mới thêm nằm đầu mục |
| **Câu hỏi bị báo lỗi** | Xem và xử lý câu mà học viên báo lỗi |
| **Chấm tự luận** | Chấm câu tự luận của học sinh; số đỏ là số bài đang chờ (mục 3.6) |
| **Chấm công & lương** | Chấm công, tính lương giáo viên; mở bằng mật khẩu cấp 2 |
| **Thời khóa biểu** | Xếp lịch dạy theo tuần; tuần này, tuần sau còn trống thì tự lấy lịch tuần gần nhất |
| **Lịch dạy & lương của tôi** | Giáo viên, trợ giảng xem lịch và lương của mình. Trợ giảng còn tự chấm công và ghi chú cho chính mình |
| **Kế toán** | Học phí, thu chi theo tháng; xuất Excel cả tháng |

> Mở trang Kế toán phải nhập **mật khẩu cấp 2**, cùng mật khẩu với trang Chấm công & lương.

Quy tắc chi tiết ở `02-nghiep-vu.md` mục 5.

---

## PHẦN 4: CƠ CHẾ BẢO MẬT & ĐẢM BẢO TÍNH TOÀN VẸN

### 4.1. Nguyên Tắc "Máy Chủ Là Nguồn Dữ Liệu Chuẩn" (Server-side Validation)
- Toàn bộ việc tính giờ, kiểm soát thời hạn nộp bài và chấm điểm đều thực hiện 100% tại máy chủ backend .NET 10.
- **Bảo mật đề thi:** Khi học sinh nhận đề thi, dữ liệu gửi về trình duyệt chỉ bao gồm nội dung câu hỏi và các phương án lựa chọn. Đáp án đúng và lời giải thích TUYỆT ĐỐI KHÔNG tồn tại trên máy học sinh trong suốt quá trình làm bài, loại bỏ triệt để nguy cơ soi mã nguồn (Inspect Element) để gian lận.
- **Chống nộp trùng lặp (Idempotent):** Dù học sinh có bấm nộp bài nhiều lần liên tiếp do mạng lag, máy chủ chỉ ghi nhận và chấm điểm đúng một lần duy nhất.

### 4.2. Nhật Ký Giám Sát Hệ Thống (Audit Logs)
Mọi hành động quan trọng trên hệ thống đều được lưu vết vĩnh viễn trong Nhật ký giám sát (`/admin/audit-logs`):
- Ai đã tạo, chỉnh sửa hoặc xuất bản đề thi?
- Ai đã mở quyền hoặc khóa quyền xem lại kết quả bài thi?
- Ai đã gia hạn thời gian, sửa đáp án hoặc chấm lại bài thi?
- Ai đã bật/tắt tính năng đăng ký tài khoản học sinh?

---

## PHẦN 5: BẢNG TỔNG HỢP TÍNH NĂNG & PHÍM TẮT THAO TÁC

### 5.1. Ma Trận Phân Quyền Tính Năng Theo Vai Trò

Bảng ghi quyền **mặc định**. Quản trị viên cấp thêm quyền cho vai trò Giáo viên, Trợ giảng hoặc vai trò mới ở trang **Vai trò & quyền**. Trợ giảng không có quyền mặc định, chỉ dùng trang **Lịch dạy & lương của tôi**: xem lịch và lương, tự chấm công và ghi chú cho chính mình.

| Chức năng / Phân hệ | Học viên (Student) | Giáo viên (Teacher) | Quản trị viên (Admin) |
| :--- | :---: | :---: | :---: |
| **Làm bài, xem kết quả của mình** | Có (đề được phép) | Không | Không |
| **Xem lời giải đề thi** | Khi được mở quyền | Khi được cấp quyền | Có |
| **Xem video bài giảng** | Có (theo lớp) | Khi được cấp quyền | Có |
| **Điểm danh, nhập BTVN, nhận xét** | Không | Có (lớp mình chủ nhiệm) | Có |
| **Gửi tin Zalo cho phụ huynh** | Không | Có (lớp mình chủ nhiệm) | Có |
| **Xem lịch dạy và lương của mình** | Không | Có | Không |
| **Soạn câu hỏi, nhập từ file** | Không | Khi được cấp quyền | Có |
| **Tạo, xuất bản, gán đề** | Không | Khi được cấp quyền | Có |
| **Mở / khóa xem lại đáp án** | Không | Khi được cấp quyền | Có |
| **Theo dõi lượt thi, gia hạn, buộc nộp** | Không | Khi được cấp quyền | Có |
| **Chấm tự luận** | Không | Có (mọi lớp) | Có |
| **Sửa đáp án, chấm lại** | Không | Khi được cấp quyền | Có |
| **Xuất kết quả ra Excel** | Không | Khi được cấp quyền | Có |
| **Kế toán, chấm công & lương, thời khóa biểu** | Không | Khi được cấp quyền | Có |
| **Quản lý người dùng, bật/tắt tự đăng ký** | Không | Khi được cấp quyền | Có |

---

## PHẦN 6: CÂU HỎI THƯỜNG GẶP (FAQ) & XỬ LÝ SỰ CỐ

| Tình huống / Câu hỏi | Nguyên nhân & Hướng dẫn xử lý |
| :--- | :--- |
| **Học sinh bị mất mạng hoặc sập nguồn điện khi đang thi?** | Học sinh chỉ cần mở lại máy tính hoặc chuyển sang thiết bị khác, đăng nhập tài khoản và bấm vào đề thi để làm tiếp. Các câu đã lưu vẫn còn; đồng hồ vẫn chạy trong lúc gián đoạn, cần thì giáo viên **Gia hạn**. |
| **Học sinh thi xong nhưng không thấy câu nào đúng, câu nào sai?** | Đề, lớp hoặc riêng học viên đang bị khóa xem lại; hoặc đề chỉ mở lời giải khi mọi lớp đã hết giờ; hoặc còn câu tự luận chờ chấm. Bài làm đã được lưu, giáo viên mở quyền thì xem được. |
| **Bấm "Bài tập về nhà" ở video chỉ thấy file PDF, không làm được bài?** | Đúng như vậy: mục này chỉ để xem tài liệu. Bài làm có chấm điểm nằm ở nút **Luyện đề** hoặc mục **Phòng luyện**. |
| **Không xuất bản được đề vì "chưa có điểm"?** | Còn câu chưa đặt điểm. Vào trang soạn đề, dùng thẻ **Cân đối điểm** để đặt điểm cho các câu đó. |
| **Trang đăng ký báo chức năng tự đăng ký đang tạm khóa?** | Do Quản trị viên đang khóa tính năng tự do đăng ký để quản lý danh sách học sinh chặt chẽ. Hãy liên hệ với Quản trị viên hoặc Giáo viên để được cấp tài khoản chính thức. |
| **Đề thi bị hết số lượt làm nhưng giáo viên đã cập nhật đề mới?** | Hệ thống hỗ trợ Đề thi nhiều phiên bản (Multi-version). Khi giáo viên xuất bản phiên bản mới (v2), số lượt làm của học sinh sẽ được làm mới cho phiên bản đó, học sinh chỉ cần bấm "Bắt đầu làm bài" phiên bản mới. |
| **Nhập file Excel câu hỏi bị báo lỗi dòng?** | Bấm xem chi tiết thông báo lỗi: Kiểm tra lại tên sheet là `CauHoi`, các cột không được đổi tên. Hãy đảm bảo Mã chuyên đề trùng khớp với chuyên đề đã tạo trong hệ thống và các phương án lựa chọn được điền liên tục từ A, B, C. |
| **Video YouTube hoặc Google Drive báo lỗi không phát được?** | • **YouTube:** Video phải để ở chế độ "Công khai" (Public) hoặc "Không công khai" (Unlisted). Không để chế độ "Riêng tư" (Private).<br>• **Google Drive:** Đường link chia sẻ phải được bật quyền "Bất kỳ ai có đường liên kết đều có thể xem". |

---

## PHẦN 7: PHỤ LỤC HƯỚNG DẪN KHỞI CHẠY (DÀNH CHO KỸ THUẬT)

### 7.1. Yêu Cầu Môi Trường Kỹ Thuật
- **Hệ điều hành:** Windows 10/11, Windows Server hoặc Linux (Ubuntu 22.04+).
- **Cơ sở dữ liệu:** PostgreSQL 17.
- **Môi trường thực thi:** .NET SDK 10 và Node.js phiên bản 20+.

### 7.2. Các Lệnh Khởi Động Nhanh

#### 1. Chạy Backend API (.NET 10)
Mở cửa sổ Terminal tại thư mục dự án:
```bash
cd backend
dotnet ef database update -p src/ELearning.Infrastructure -s src/ELearning.Api
dotnet run --project src/ELearning.Api --launch-profile http
```
-> Backend API chạy tại: `http://localhost:5136` (Swagger UI: `http://localhost:5136/swagger`)

#### 2. Chạy Giao Diện Web Frontend (React Vite)
Mở cửa sổ Terminal thứ hai:
```bash
cd frontend/elearning-web
npm install
npm run dev
```
-> Giao diện Web chạy tại: `http://localhost:5173`

#### 3. Hoặc chạy toàn bộ bằng Docker Compose
```bash
docker compose up -d --build
```
-> Toàn bộ ứng dụng sẵn sàng tại địa chỉ: `http://localhost:8080`

---
*Bản Markdown (.md) là bản chuẩn; bản Word (.docx) được xuất tay và có thể cũ hơn.*
