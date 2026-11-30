# Chính sách quyền riêng tư — HabitGrid

*Nhà phát triển: MTD Studio. Cập nhật lần cuối: 30/11/2026. Áp dụng cho HabitGrid 6.0 trở lên.*

HabitGrid là ứng dụng theo dõi thói quen chạy trên máy tính Windows. Ứng dụng được thiết kế theo nguyên tắc **local-first**: dữ liệu thói quen, nhật ký và mục tiêu của bạn ở lại trên máy của bạn.

## 1. Dữ liệu ứng dụng lưu
Những gì bạn nhập hoặc tạo trong ứng dụng được lưu **cục bộ trên máy của bạn**:
- Tên thói quen, lịch, nhật ký check-in, ghi chú, nhật ký ngày, cảm xúc trong ngày, mục tiêu (Goals), khung giờ (Time Blocks), thử thách, routine.
- Cấp độ, XP, huy hiệu và các tùy chọn giao diện/ngôn ngữ.
- Ảnh khoảnh khắc bạn chụp hoặc chọn (đã được thu nhỏ, nén lại và bỏ siêu dữ liệu như vị trí GPS).
- Vị trí và cấu hình của các widget trên màn hình nền (Dynamic Island, Today List, Pinned Grids, thông báo góc màn hình chạy cục bộ qua Named Pipe IPC nội máy).
- Các token tùy chọn (nếu bạn tự nhập để dùng AI Coach BYOK, GitHub PAT, Linear API key hoặc Local Webhook token) được mã hóa bảo vệ cục bộ qua **Windows DPAPI** theo tài khoản người dùng Windows hiện tại.
- Các bản sao lưu và file báo lỗi do ứng dụng tạo ra.

## 2. Dữ liệu ứng dụng gửi đi & Kết nối mạng tùy chọn
**HabitGrid không vận hành máy chủ riêng, không thu thập và không bán hay gửi dữ liệu cá nhân của bạn tới nhà phát triển.** Ứng dụng không yêu cầu tài khoản, không có quảng cáo, không có phân tích hành vi (analytics) và không chứa SDK theo dõi của bên thứ ba.

Kết nối mạng phát sinh trong 2 trường hợp:
1. **Microsoft Store:** kiểm tra giấy phép và xử lý mua hàng HabitGrid Pro (mục 7).
2. **Kết nối tự chọn do người dùng chủ động cấu hình (tắt mặc định):**
   - Nếu bạn tự bật **AI Coach (BYOK)** và nhập API key / endpoint của nhà cung cấp AI (ví dụ OpenAI / Anthropic / endpoint tương thích hoặc Ollama nội bộ), nội dung prompt bạn gửi sẽ đi trực tiếp từ máy bạn tới endpoint bạn đã chọn theo chính sách quyền riêng tư của nhà cung cấp đó.
   - Nếu bạn tự bật đồng bộ **GitHub / Linear**, ứng dụng chỉ gọi trực tiếp API GitHub / Linear bằng token bạn tự cung cấp để kéo đầu việc vào Planner.
   - **Localhost Webhook (`127.0.0.1`) & Local AI MCP (`stdio`)** chỉ chạy nội bộ trên máy bạn, không mở ra Internet.

## 3. Camera
Camera chỉ được dùng khi bạn bấm chụp ảnh khoảnh khắc. Ứng dụng không truy cập camera ở chế độ nền. Bạn có thể bỏ qua tính năng này hoặc chọn ảnh có sẵn.

## 4. Sao lưu
Ứng dụng tự sao lưu mỗi ngày vào thư mục trên máy. Nếu bạn bật tùy chọn "sao lưu vào thư mục cloud", ứng dụng chỉ **chép file sao lưu vào thư mục bạn chọn** (ví dụ thư mục OneDrive, Google Drive hoặc Dropbox trên máy). Việc đồng bộ thư mục đó lên mạng do dịch vụ tương ứng thực hiện theo chính sách của dịch vụ đó; HabitGrid không đăng nhập vào các dịch vụ này.

## 5. Chia sẻ
Thẻ chia sẻ và ảnh Wrapped là file ảnh lưu trên máy bạn (hoặc sao chép vào bộ nhớ tạm). Bạn tự quyết định có đăng ảnh đó ở đâu hay không; HabitGrid không đăng thay bạn.

## 6. Báo lỗi
Khi ứng dụng gặp lỗi nghiêm trọng, nó ghi một file báo lỗi (phiên bản ứng dụng, hệ điều hành, thông tin lỗi và vài dòng nhật ký gần nhất) **trên máy bạn**. File này không được gửi đi tự động. Chỉ khi bạn chủ động gửi file cho nhà phát triển để được hỗ trợ thì chúng tôi mới nhận được nó.

## 7. Mua hàng
Việc kiểm tra và mua gói trả phí (HabitGrid Plus) được thực hiện qua Microsoft Store; HabitGrid không nhận thông tin thanh toán của bạn. Hoàn tiền do Microsoft xử lý theo chính sách hoàn tiền của Microsoft Store (xem Điều khoản sử dụng).

## 8. Xóa dữ liệu
Bạn có toàn quyền với dữ liệu của mình. Trong **Cài đặt → Quyền riêng tư và dữ liệu**, nút **"Xóa toàn bộ dữ liệu của tôi"** xóa vĩnh viễn thói quen, lịch sử, ghi chú, cấp độ, cài đặt, ảnh khoảnh khắc, bản sao lưu và nhật ký trên máy. Gỡ cài đặt HabitGrid cũng xóa dữ liệu ứng dụng khỏi máy. Không thể xóa hộ bạn: các bản sao bạn đã chép vào thư mục cloud của chính bạn và ảnh chia sẻ đã lưu vào thư mục Pictures. Vì chúng tôi không lưu dữ liệu của bạn ở đâu khác nên không có gì cần yêu cầu chúng tôi xóa.

## 9. Trẻ em
HabitGrid không thu thập thông tin cá nhân của bất kỳ ai, kể cả trẻ em.

## 10. Thay đổi chính sách
Nếu một phiên bản sau thay đổi cách xử lý dữ liệu (ví dụ thêm đồng bộ qua máy chủ), chính sách này sẽ được cập nhật trước khi phiên bản đó phát hành.

## 11. Liên hệ
MTD Studio — developerhoangtruong@gmail.com

---

# Privacy Policy — HabitGrid (English)

*Developer: MTD Studio. Last updated: 30 Nov 2026. Applies to HabitGrid 6.0 and later.*

HabitGrid is a local-first habit-tracking app for Windows PCs, built so your personal data stays on your PC.

**Data stored.** Everything you enter or create (habits, schedules, check-ins, notes, journal entries, moods, goals, time blocks, challenges, routines, level/XP/badges, appearance and language settings, moment photos stripped of GPS/EXIF metadata, desktop widget and Dynamic Island settings, backups and crash-report files) is stored **locally on your PC**. Any optional user-supplied integration secrets (BYOK AI API key, GitHub PAT, Linear API key, or local webhook token) are encrypted at rest with **Windows DPAPI** scoped to your current Windows user.

**Data sent & optional network connections.** HabitGrid does **not** operate a backend server and does **not** collect, sell, or transmit your personal data to the developer. There is no account, no advertising, no analytics, no trackers and no third-party telemetry SDKs. Network connections happen only for:
1. **Microsoft Store:** license verification and in-app purchases (HabitGrid Pro).
2. **Optional user-configured integrations (disabled by default):** if you explicitly configure **BYOK AI Coach**, requests go directly from your PC to the AI endpoint you specify under that provider's privacy terms; if you configure **GitHub or Linear** tokens, HabitGrid queries those APIs directly using your token to pull issues into Planner. **Localhost Webhook (`127.0.0.1`)** and **Local MCP (`stdio`)** remain strictly on-device.

**Camera.** The camera is used only when you tap to take a moment photo, never in the background. You can skip it or pick an existing image instead.

**Backups.** The app makes a daily backup on your PC. If you enable the cloud-folder option, it only **copies the backup file into the folder you choose** (for example a OneDrive, Google Drive or Dropbox folder). Syncing that folder is done by that service under its own policy; HabitGrid does not sign in to those services.

**Sharing.** Share cards and Wrapped images are image files on your PC (or copied to the clipboard). You decide where to post them; HabitGrid never posts for you.

**Crash reports.** On a serious error the app writes a report file **on your PC**. It is not sent automatically; we only receive it if you choose to send it to us for support.

**Purchases.** The optional HabitGrid Plus plan is handled by the Microsoft Store; HabitGrid does not receive your payment details. Refunds are handled by Microsoft under the Microsoft Store refund policy (see the Terms of Use).

**Deleting data.** You are in control of your data. In **Settings → Privacy and data**, **"Delete all my data"** permanently deletes your habits, history, notes, level, settings, moment photos, backups and logs on this PC. Uninstalling HabitGrid also removes the app's data. We cannot delete, on your behalf, copies you placed in your own cloud folder or share images you saved to Pictures. Because we hold no copy of your data anywhere else, there is nothing to ask us to erase.

**Children.** HabitGrid collects no personal information from anyone, including children.

**Changes.** If a later version changes how data is handled (for example server-based sync), this policy will be updated before that version is released.

**Contact.** MTD Studio — developerhoangtruong@gmail.com
