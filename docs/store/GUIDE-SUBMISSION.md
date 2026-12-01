# Hướng Dẫn Nộp App Microsoft Store Từ A–Z — HabitGrid 6.0 (`v6.0.1.0`)

Tài liệu từng bước hoàn chỉnh để **nộp mới hoặc cập nhật bản 6.0.1.0 ("Graphite Teal Bento")** lên Microsoft Partner Center. Mọi thông số kỹ thuật, đường dẫn asset, IAP Add-on ID và nội dung khai báo dưới đây đã đối chiếu khớp 100% với mã nguồn & package hiện tại.

---

## Phần 0 — Chuẩn Bị Tài Khoản & Liên Kết Bắt Buộc (Làm 1 lần)

Trước khi nhấn Submit trên Partner Center, đảm bảo 2 thứ sau đã sẵn sàng:

1. **Tài khoản Microsoft Partner Center đã xác minh:**
   - Có app **HabitGrid** (`MTDStudio.HabitGrid`, Publisher: `CN=F6CFEAEE-C755-4C7E-BDC5-FD89DA169656`).
2. **URL Privacy Policy & Terms of Use công khai (đã có sẵn trên GitHub Pages):**
   - **Privacy Policy URL (điền vào Partner Center):**
     `https://mtruongforwork.github.io/Daily-Habit-Tracker-Widget/store/privacy-policy`
   - **Terms of Use / Support Website:**
     `https://mtruongforwork.github.io/Daily-Habit-Tracker-Widget/store/terms-of-use`
   - **Support Contact Email:** `developerhoangtruong@gmail.com`
   - **Lưu ý đồng bộ web:** Trước khi bấm Submit, đảm bảo đã commit & push cập nhật mới nhất (`30/11/2026`, bản `6.0`) trong `docs/store/privacy-policy.md` và `docs/store/terms-of-use.md` lên nhánh GitHub Pages (`docs/pages` / `main`) để link trên hiển thị đúng ngày `30/11/2026`.
   - **Không dùng link `localhost` hay link private.**

---

## Phần 1 — Kiểm Tra Nhanh Bộ File Nộp Store (Pre-Flight Checklist)

| Thành phần | Đường dẫn chuẩn để dùng | Lưu ý quan trọng |
|---|---|---|
| **Gói MSIX nộp Store** | `artifacts/store/HabitGrid_6.0.1.0_x64.msix` | **Bản Clean Unsigned** (không bật `PRO_TEST_BUILD`, 0 `.pdb`). **TUYỆT ĐỐI KHÔNG** upload file `*_pro_test_signed.msix` trong `artifacts/test/`. |
| **Logo vuông Store (1:1)** | `src/HabitGrid.Package/Images/StoreListing-1080x1080.png` (và `StoreListing-300x300.png`) | Logo Graphite Teal 6.0 đồng bộ hoàn toàn với icon bên trong app. |
| **Poster dọc / Box Art (2:3)** | `src/HabitGrid.Package/Images/StoreListing-poster-720x1080.png` | Dùng cho ô *Product tile / Promotional poster (720×1080)* trên Store mới. |
| **6 Ảnh màn hình EN (`1920×1080`)** | `docs/store/screenshots/v6.0/en/01..06-*.png` | Đủ 6 trụ cột: Today Bento, Planner, Focus + Island/Toast, Goals, Insights, Matrix. |
| **6 Ảnh màn hình VI (`1920×1080`)** | `docs/store/screenshots/v6.0/vi/01..06-*.png` | Tiếng Việt chuẩn UTF-8 + minh họa Dynamic Island & Corner Toast. |
| **6 Ảnh màn hình JA (`1920×1080`)** | `docs/store/screenshots/v6.0/ja/01..06-*.png` | Tiếng Nhật chuẩn `Yu Gothic UI` + giao diện app & callout bản địa hóa. |
| **6 Ảnh màn hình KO (`1920×1080`)** | `docs/store/screenshots/v6.0/ko/01..06-*.png` | Tiếng Hàn chuẩn `Malgun Gothic` + giao diện app & callout bản địa hóa. |
| **Văn bản mô tả EN / VI** | `docs/store/store-listing.md` | Đã tách rõ tính năng mặc định (local-first) & opt-in (BYOK AI / GitHub / Linear / Webcam). |
| **Privacy Policy** | `docs/PRIVACY-POLICY.md` / `docs/store/privacy-policy-paste.txt` | Ngày hiệu lực `30/11/2026`. |

### Chạy WACK (Windows App Certification Kit) trên máy (Khuyến nghị, không bắt buộc)
Partner Center sẽ tự chạy kiểm tra khi upload, nhưng nếu muốn test WACK cục bộ trước khi gửi, mở **PowerShell Run as Administrator** và chạy:

```powershell
& "C:\Program Files (x86)\Windows Kits\10\App Certification Kit\appcert.exe" test `
  -apptype desktop `
  -msixpath "d:\Go-Live\MS\Daily Habit Tracker Widget\artifacts\store\HabitGrid_6.0.1.0_x64.msix" `
  -reportoutputpath "d:\Go-Live\MS\Daily Habit Tracker Widget\artifacts\store\wack-report-6.0.1.0.xml"
```

---

## Phần 2 — Tạo & Publish Add-ons (HabitGrid Plus IAPs) TRƯỚC Khi Nộp App

> **Rất quan trọng:** Trong mã nguồn (`src/HabitGrid.Core/Domain/Monetization/Plus.cs`), app gọi Windows Store qua 3 **Product ID** chính xác bên dưới. Phải tạo và **Publish** 3 Add-on này trong Partner Center trước (hoặc đồng thời) để Store Review và người dùng mua được ngay.

Vào Partner Center → chọn app **HabitGrid** → menu trái **Add-ons** → **Create a new add-on**:

| # | Add-on type | Product ID (nhập chính xác 100%) | Tên hiển thị gợi ý | Giá USD (Mặc định) | Giá Việt Nam (VND) | Cấu hình chu kỳ |
|---|---|---|---|---|---|---|
| 1 | **Subscription** | `plus_monthly` | HabitGrid Plus — Monthly | **$2.99** | **49.000 ₫** | 1 month (`Monthly`), Auto-renew |
| 2 | **Subscription** | `plus_yearly` | HabitGrid Plus — Yearly | **$19.99** | **199.000 ₫** | 1 year (`Yearly`), **7-day free trial** |
| 3 | **Durable** | `plus_lifetime` | HabitGrid Plus — Lifetime | **$29.99** | **299.000 ₫** | Lifetime (`One-time purchase`, Forever) |

> **Lưu ý nếu đã từng tạo `pro_unlock` ở bản cũ:** Giữ nguyên `pro_unlock` ở trạng thái published/hidden cho người dùng cũ khôi phục bản quyền (code vẫn hỗ trợ kiểm tra fallback `pro_unlock`), không cần quảng bá công khai.

Sau khi nhập tên, giá theo từng thị trường (có thể chọn Base USD `$2.99 / $19.99 / $29.99` để Microsoft tự quy đổi All Markets, rồi tinh chỉnh tay Việt Nam về `49.000 ₫ / 199.000 ₫ / 299.000 ₫`), nhấn **Submit add-on to the Store** cho cả 3 Add-on.

---

## Phần 3 — Tạo Bản Nộp Mới (Submission) Trên Partner Center

Vào **Dashboard → HabitGrid → Start your submission** (hoặc **Update** nếu đã có bản trước đó). Bạn sẽ đi qua lần lượt 6 mục chính:

### Bước 1: Pricing and availability (Giá & Phạm vi phát hành)
- **Markets (Thị trường):** **All available markets** (App đã hỗ trợ đầy đủ đa ngôn ngữ EN/VI/JA/KO và giá USD mặc định cho thị trường quốc tế).
- **Visibility:** Public — *Make this product available and discoverable in the Microsoft Store*.
- **Release schedule:** *Publish as soon as it passes certification* (hoặc chọn ngày giờ bạn muốn).
- **Base price:** **Free** (vì app cho dùng miễn phí rất rộng rãi — 8 habits, 4 goals, 5 time blocks/ngày, Focus Timer, 30-day Insights — và nâng cấp qua Add-on `HabitGrid Plus`).
- **In-app purchases:** Đánh dấu **Yes** (ứng dụng có bán `HabitGrid Plus`).

---

### Bước 2: Properties (Thuộc tính ứng dụng)
- **Category & Subcategory:**
  - Category: **Productivity** (Năng suất)
  - Subcategory: **Personal organization** (hoặc Task/Habit management)
- **Privacy policy URL:** `https://mtruongforwork.github.io/Daily-Habit-Tracker-Widget/store/privacy-policy`
- **Support info:**
  - Website: `https://mtruongforwork.github.io/Daily-Habit-Tracker-Widget/` (hoặc `https://github.com/hoangmanhtruong-uet-dev/Daily-Habit-Tracker-Widget`)
  - Support contact: `developerhoangtruong@gmail.com`
- **Display mode:** Desktop.
- **System requirements (Khuyến nghị):**
  - OS: Windows 10 version 19041.0 (20H1) or higher / Windows 11 (x64)
  - Architecture: **x64**
  - Minimum Memory: 4 GB RAM · Recommended: 8 GB RAM
- **Product declarations (Khai báo năng lực — trả lời trung thực 100%):**
  - *Does this product include in-app purchases?* → **Yes**
  - *Does this product use the webcam?* → **Yes, optional** (chỉ dùng nếu user bấm chụp ảnh check-in trong Buddy Check-in; app hoạt động đầy đủ nếu từ chối quyền Camera).
  - *Does this product connect to the internet?* → **Optional only** (local-first offline 100% mặc định; chỉ gọi mạng khi user tự bật/điền API key cho BYOK AI Coach, GitHub, Linear hoặc Microsoft Store IAP).
  - *Restricted capabilities:* Manifest sử dụng `runFullTrust` (WinUI 3 + `HabitGrid.WidgetHost.exe` desktop companion). Ghi rõ lý do ở Bước 6 (*Notes for certification*).

---

### Bước 3: Age ratings (Phân loại độ tuổi — IARC)
Bấm hoàn thành bảng câu hỏi **IARC**:
- App type: **Reference, News, or Educational / Utility (Productivity)**
- Violence / Fear / Sexuality / Gambling / Profanity / Drugs / Weapons: Chọn **No** tất cả.
- User interaction / Share info online / Location sharing: Chọn **No** (mọi dữ liệu thói quen lưu nội bộ SQLite; chỉ có nút Export PNG/CSV/Markdown do user tự bấm lưu file).
- Digital purchases: **Yes** (vì có In-App Purchase `HabitGrid Plus`).
- **Kết quả chuẩn:** **IARC 3+ / Everyone (ESRB E)** — đủ điều kiện lên tất cả các thị trường.

---

### Bước 4: Packages (Tải gói MSIX lên)
- Kéo thả **duy nhất 1 file**:
  - `artifacts/store/HabitGrid_6.0.1.0_x64.msix`
- Chờ Partner Center upload và xác thực manifest xong:
  - Package Identity: `MTDStudio.HabitGrid`
  - Version hiển thị: **`6.0.1.0`** (`x64`)
  - Device families: **Windows 10 / 11 Desktop**
- **Kiểm tra nhanh:** Nếu thấy bất kỳ lỗi nào về logo hay certificate → đừng ký tay lên file Store MSIX; file Clean Store phải **không ký** (`unsigned`) để Microsoft ký bằng chữ ký Store chính thức.

---

### Bước 5: Store listings (Nội dung hiển thị & Hình ảnh theo ngôn ngữ)

> Manifest khai báo 4 ngôn ngữ (`en-us`, `vi-vn`, `ja-jp`, `ko-kr`). Bắt buộc điền đầy đủ nhất **English (`en-us`)** làm ngôn ngữ mặc định quốc tế và **Vietnamese (`vi-vn`)**. Nếu muốn bật thêm `ja-jp` / `ko-kr` trên Store, có thể thêm Listing hoặc tạm giữ `en-us` + `vi-vn` (Store sẽ fallback sang `en-us` cho mọi quốc gia khác).

#### 5A. Bảng ghép Ảnh Logo & Screenshot chuẩn

**Dùng chung Logo & Poster cho mọi ngôn ngữ:**
- **Store Logo (300×300 / 1080×1080):**
  - Chọn `src/HabitGrid.Package/Images/StoreListing-1080x1080.png` (hoặc `StoreListing-300x300.png` nếu ô yêu cầu đúng 300×300).
- **Product Tile / Poster (720×1080 — tỷ lệ 2:3):**
  - Chọn `src/HabitGrid.Package/Images/StoreListing-poster-720x1080.png`.

**Screenshots Desktop (`1920×1080` PNG) — Tải lên đúng thứ tự 1 → 6 để tối ưu tỷ lệ chuyển đổi:**

| Thứ tự | Chủ đề màn hình | Thư mục `en-us` (`docs/store/screenshots/v6.0/en/`) | Thư mục `vi-vn` (`docs/store/screenshots/v6.0/vi/`) |
|---|---|---|---|
| **1** | **Today Bento Workspace** *(Hero)* | `01-today-bento.png` | `01-today-bento.png` |
| **2** | **Time-Block Planner & Rituals** | `02-planner-rituals.png` | `02-planner-rituals.png` |
| **3** | **Focus Studio + Dynamic Island + Corner Toast** | `03-focus-island-toast.png` | `03-focus-island-toast.png` |
| **4** | **Goals, Roadmaps & Habit Packs** | `04-goals-protocols.png` | `04-goals-protocols.png` |
| **5** | **Insights, 52-Week Heatmap & Analytics** | `05-insights-analytics.png` | `05-insights-analytics.png` |
| **6** | **Multi-View Habit Matrix & Filters** | `06-matrix-board.png` | `06-matrix-board.png` |

#### 5B. Nội dung chữ Copy-Paste
Mở [`docs/store/store-listing.md`](./store-listing.md) và copy nguyên văn:
- **English (`en-us`)**:
  - Title: `HabitGrid — Bento Habit, Planner & Focus Studio` (hoặc giữ tên hiện tại `HabitGrid` nếu muốn ngắn gọn trên tiêu đề Store).
  - Short description, Description, Product features (tối đa 20 dòng), Search terms (tối đa 7 từ khóa), What's new in this version (`6.0.1.0`), Copyright (`© 2026 MTD Studio`).
- **Tiếng Việt (`vi-vn`)**:
  - Title: `HabitGrid — Bento Theo Dõi Thói Quen, Lịch Ngày & Focus` (hoặc `HabitGrid`).
  - Copy đầy đủ phần Tiếng Việt trong `docs/store/store-listing.md`.

---

### Bước 6: Submission options & Notes for certification (Ghi chú gửi kiểm duyệt)

Đây là phần cực kỳ quan trọng giúp app có `runFullTrust` + `WidgetHost` + `webcam` qua kiểm duyệt **ngay lần đầu** mà không bị Tester đánh trượt nhầm.

Dán nguyên đoạn tiếng Anh sau vào ô **Notes for certification**:

```text
Thank you for reviewing HabitGrid 6.0 (v6.0.1.0).

1. Architecture & Local-First Behavior:
- HabitGrid is a local-first WinUI 3 productivity workspace for Windows 10/11 (x64). No sign-in, account creation, or cloud registration is required to use any core feature; all habits, time blocks, goals, and focus logs stay locally in SQLite (%LocalAppData%).

2. Desktop Companion Process (runFullTrust & HabitGrid.WidgetHost.exe):
- In addition to the main WinUI 3 window (HabitGrid.WinUI.exe), the package includes a lightweight desktop companion (HabitGrid.WidgetHost.exe) launched optionally from Settings or via the opt-in StartupTask (disabled by default: Enabled="false").
- It renders the optional Top-Center Dynamic Island Focus HUD, Corner Smart Toast habit reminders, and desktop mini widgets over the desktop, communicating cleanly with the main app over local user state.

3. Optional Capabilities & External Integrations:
- Webcam capability: strictly optional and used only when the user explicitly clicks the camera button inside Buddy Check-in to snap a daily check-in photo. All core features work normally if webcam permission is denied or no camera is attached.
- AI Coach, GitHub, Linear, and Localhost Webhook/MCP integrations in Settings are opt-in and disabled by default; no outbound API requests occur unless the user explicitly enters their own credentials/endpoints.

4. Monetization (In-App Purchases):
- Generous Free tier includes up to 8 active habits, 4 goals, 5 daily time blocks, Focus Timer, Dynamic Island/Corner Toasts, and 30-day Insights.
- Optional "HabitGrid Plus" upgrades map to Store add-ons: plus_monthly, plus_yearly (7-day trial), and plus_lifetime.
- No promo/test unlock flags are enabled in this Store build.
```

---

## Phần 4 — Gửi Duyệt & Theo Dõi Sau Khi Nộp

1. Rà soát lại toàn bộ các mục ở trang Overview đều hiện dấu tick xanh **Complete**.
2. Nhấn **Submit to the Store**.
3. Thời gian Microsoft Store duyệt thông thường cho Desktop Bridge / WinUI 3 (`runFullTrust`) là **24–72 giờ**.
4. **Nếu bị từ chối ở bước Certification (Troubleshooting nhanh):**
   - *Lỗi thiếu Privacy Policy hoặc link 404:* Kiểm tra lại link raw/web public của `PRIVACY-POLICY.md`.
   - *Lỗi Tester không hiểu `HabitGrid.WidgetHost.exe` chạy nền:* Chụp ảnh thêm màn hình bật/tắt Companion trong `Settings` và phản hồi lại vào *Certification notes* (giải thích đúng mục 2 ở trên).
   - *Lỗi WACK về file/chữ ký:* Tuyệt đối chỉ upload `artifacts/store/HabitGrid_6.0.1.0_x64.msix`, KHÔNG upload bản test có chữ ký tự tạo.
5. Sau khi **In the Store**, vào trang Microsoft Store trên web/Windows kiểm tra nút **Get** và thử mở hộp thoại nâng cấp **HabitGrid Plus** để xác nhận 3 gói IAP (`$2.99 / $19.99 / $29.99` hoặc `49.000 ₫ / 199.000 ₫ / 299.000 ₫`) hiển thị chuẩn.
