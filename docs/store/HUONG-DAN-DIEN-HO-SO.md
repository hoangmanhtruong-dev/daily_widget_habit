# Hướng Dẫn Điền Nhanh Partner Center — HabitGrid 6.0 (`v6.0.1.0`)

> Đây là bảng điền nhanh tóm tắt từng ô trên **Microsoft Partner Center** cho bản **6.0.1.0**.
> Nếu cần quy trình chi tiết từng bước từ A đến Z (bao gồm tạo Add-on IAP, WACK, kiểm tra trước khi bấm Submit và xử lý khi bị reject), xem tài liệu đầy đủ tại [`docs/store/GUIDE-SUBMISSION.md`](./GUIDE-SUBMISSION.md).

---

## 1. Pricing and availability
- **Markets:** All available markets
- **Base price:** **Free**
- **In-app purchases:** **Yes** (3 Add-on bắt buộc: `plus_monthly`, `plus_yearly`, `plus_lifetime`)
- **Release schedule:** Publish immediately after certification

## 2. Properties
- **Category:** Productivity → Personal organization
- **Privacy policy URL:** `https://mtruongforwork.github.io/Daily-Habit-Tracker-Widget/store/privacy-policy`
- **Support Website / Terms:** `https://mtruongforwork.github.io/Daily-Habit-Tracker-Widget/store/terms-of-use`
- **Support Email:** `developerhoangtruong@gmail.com`
- **System requirements:** Windows 10 (19041.0+) / Windows 11, kiến trúc `x64`, 4 GB RAM min
- **Declarations:**
  - *Includes in-app purchases:* **Yes**
  - *Webcam:* **Yes (optional — Buddy Check-in photo)**
  - *Internet:* **Optional only** (local-first mặc định; mạng chỉ dùng cho IAP hoặc khi user tự nhập BYOK AI / GitHub / Linear)

## 3. Age ratings (IARC)
- Loại app: **Utility / Productivity**
- Tất cả câu hỏi bạo lực, nhạy cảm, cờ bạc, chia sẻ vị trí/chat công cộng: **No**
- *Digital purchases:* **Yes**
- Kết quả chuẩn: **3+ / Everyone (ESRB E)**

## 4. Packages
- Upload duy nhất file Store sạch chưa ký:
  `artifacts/store/HabitGrid_6.0.1.0_x64.msix`
- **Không upload** file QA test có chữ ký trong `artifacts/test/`.

## 5. Add-ons (HabitGrid Plus)
Tạo & Publish trước trong mục **Add-ons**:
- `plus_monthly` — Subscription Monthly (`$2.99` / `49.000 ₫`)
- `plus_yearly` — Subscription Yearly, 7-day trial (`$19.99` / `199.000 ₫`)
- `plus_lifetime` — Durable One-time (`$29.99` / `299.000 ₫`)

## 6. Store listings (`en-us` & `vi-vn`)
- **Logo (1:1):** `src/HabitGrid.Package/Images/StoreListing-1080x1080.png` (và `StoreListing-300x300.png`)
- **Poster (2:3, 720×1080):** `src/HabitGrid.Package/Images/StoreListing-poster-720x1080.png`
- **Screenshots (`1920×1080` PNG, đủ 6 slide cho cả 4 ngôn ngữ):**
  - English (`en-us`): `docs/store/screenshots/v6.0/en/01-today-bento.png` → `06-matrix-board.png`
  - Tiếng Việt (`vi-vn`): `docs/store/screenshots/v6.0/vi/01-today-bento.png` → `06-matrix-board.png`
  - 日本語 (`ja-jp`): `docs/store/screenshots/v6.0/ja/01-today-bento.png` → `06-matrix-board.png`
  - 한국어 (`ko-kr`): `docs/store/screenshots/v6.0/ko/01-today-bento.png` → `06-matrix-board.png`
- **Text copy:** Dùng nguyên văn từ [`docs/store/store-listing.md`](./store-listing.md).

## 7. Notes for certification
Dán nguyên khối **Notes for certification** tiếng Anh trong [`docs/store/GUIDE-SUBMISSION.md`](./GUIDE-SUBMISSION.md#bước-6-submission-options--notes-for-certification-ghi-chú-gửi-kiểm-duyệt) để giải thích `runFullTrust`, `HabitGrid.WidgetHost.exe` (Dynamic Island / Corner Toast companion) và quyền `webcam` tùy chọn.
