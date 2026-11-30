# Store Listings Master Guide — HabitGrid 6.0 (`v6.0.1.0` · "Graphite Teal Bento")

Tài liệu copy-paste đầy đủ **tất cả các ô trên trang Store listings của Microsoft Partner Center** cho bản **`6.0.1.0`** (`artifacts/store/HabitGrid_6.0.1.0_x64.msix`), hỗ trợ **đủ 4 ngôn ngữ khai báo trong `AppxManifest.WinUI.xml`**:

1. **`en-us`** — English (United States) *(bắt buộc — mặc định quốc tế)*
2. **`vi-vn`** — Tiếng Việt (Vietnam)
3. **`ja-jp`** — 日本語 (Japan)
4. **`ko-kr`** — 한국어 (Korea)

---

## Phần 0 — Bảng Chung Dùng Cho Mọi Ngôn Ngữ (Partner Center > Store listings)

### 0A. Cách thêm đủ 4 ngôn ngữ trong Partner Center
1. Vào **Submission → Store listings → Manage languages**.
2. Đánh dấu đủ **English (United States)**, **Vietnamese**, **Japanese**, **Korean** → bấm **Save**.
3. Điền lần lượt từng ngôn ngữ theo đúng mục 1 → 4 bên dưới.

### 0B. Thông tin pháp lý & ảnh Logo dùng chung cho cả 4 ngôn ngữ
| Ô trong Partner Center | Giá trị điền / Đường dẫn file upload |
|---|---|
| **Product name** *(tên đã giữ chỗ)* | `HabitGrid` *(nếu dùng tên khác, giữ tên đã reserve trên Store)* |
| **Short title** *(nếu có)* | `HabitGrid` |
| **Copyright and trademark info** | `© 2026 MTD Studio. All rights reserved.` |
| **Website / Support URL** | `https://mtruongforwork.github.io/Daily-Habit-Tracker-Widget/` |
| **Privacy policy URL** *(ở tab Properties)* | `https://mtruongforwork.github.io/Daily-Habit-Tracker-Widget/store/privacy-policy` |
| **Additional license terms** *(tùy chọn)* | `https://mtruongforwork.github.io/Daily-Habit-Tracker-Widget/store/terms-of-use` |
| **Support email** | `developerhoangtruong@gmail.com` |
| **Store Logo (`1080×1080` hoặc `300×300`)** | [`src/HabitGrid.Package/Images/StoreListing-1080x1080.png`](../../src/HabitGrid.Package/Images/StoreListing-1080x1080.png) *(hoặc `StoreListing-300x300.png` nếu ô yêu cầu đúng 300×300)* |
| **Product Tile / Poster Art (`720×1080`, 2:3)** | [`src/HabitGrid.Package/Images/StoreListing-poster-720x1080.png`](../../src/HabitGrid.Package/Images/StoreListing-poster-720x1080.png) |
| **Trailers / Video** | Không bắt buộc (có thể bỏ trống) |
| **Hardware preferences** | Keyboard, Mouse *(đánh dấu nếu form hỏi)* |

### 0C. Screenshots Desktop (`1920×1080` PNG) theo ngôn ngữ
- **Listing `en-us`:** Upload 6 ảnh trong [`docs/store/screenshots/v6.0/en/`](./screenshots/v6.0/en/) theo thứ tự `01` → `06`.
- **Listing `vi-vn`:** Upload 6 ảnh trong [`docs/store/screenshots/v6.0/vi/`](./screenshots/v6.0/vi/) theo thứ tự `01` → `06`.
- **Listing `ja-jp`:** Upload 6 ảnh trong [`docs/store/screenshots/v6.0/ja/`](./screenshots/v6.0/ja/) theo thứ tự `01` → `06`.
- **Listing `ko-kr`:** Upload 6 ảnh trong [`docs/store/screenshots/v6.0/ko/`](./screenshots/v6.0/ko/) theo thứ tự `01` → `06`.

---

## 1. English (`en-us`) — Default International Listing

### Short description *(≤ 100 chars — 96 chars)*
```text
Graphite Teal habit tracker: Today Bento, Focus, Planner, Dynamic Island & Widgets. Local-first.
```

### Description
```text
HabitGrid 6.0 ("Graphite Teal Bento") helps you build lasting habits, time-block your day, and protect deep focus in a native Windows 11 workspace built for calm clarity.

Local-First Architecture: your habits, check-ins, journal, and goals stay locally on your Windows PC. No account required, no ads, no tracking.

TODAY BENTO & 3 VIEW MODES
• Switch instantly between Grid Tiles, Compact Rows, and a sticky-name Matrix Board with density zoom controls.
• Supports boolean, count, duration, and dual (+/−) habits, weekend rest rules, Goal of the Day (×2 XP & coins), and a Quick To-Do Inbox.
• Guilt-free Momentum Score (0–100), Gentle Streak Repair, and one-tap Habit Templates.

TIME-BLOCKING PLANNER, GOALS & FOCUS
• Time-Blocking Planner: schedule daily blocks, morning intention & evening shutdown rituals, plus Auto-Schedule and GitHub/Linear issue sync + Daily Standup (Pro).
• Goals & Protocols: organize Month / Quarter / Year / 5-Year goals with milestones and 12+ curated Protocol packs (Pro).
• Focus Timer (Pomodoro & Flowmodoro): integrated top-bar Focus Capsule synced with Dynamic Island, plus ambient soundscapes and α/β/θ/γ Binaural Beats (Pro).

DYNAMIC ISLAND, CORNER NOTIFICATIONS & PRIVACY
• Top-Center Dynamic Island widget with right-click toggle to float freely; expand with Today List, Multi Grid, Buddy, Goals, and Moments desktop widgets (Pro).
• Custom Graphite Teal bottom-right notification cards for reminders and 21:00 streak rescue with instant Done / +1 / 30m / Skip actions (non-focus-stealing, with automatic Windows toast fallback).
• Lock your private Journal with a local PIN (Free) or Windows Hello (Pro), toggle Discreet Mode during screen-sharing, and export CSV/JSON or AES-256-GCM encrypted backups (Pro).
• Built for power users (Pro): BYOK AI Coach, two-way Obsidian Vault & Local MCP server, and localhost Webhook triggers for Stream Deck / Raycast / AutoHotkey.

FREE TIER AND HABITGRID PRO
• Generous Free tier for everyday tracking: up to 8 active habits, 4 active goals, 5 daily time blocks, 5 Areas, 3 sub-steps per habit, 3 streak freezes, Pomodoro/Flowmodoro, 3 free Protocols, 1 desktop widget, local PIN lock, and JSON/CSV export.
• HabitGrid Pro unlocks unlimited habits, goals, time blocks & Areas; up to 3 grid widgets + Buddy/Goals/Moments; BYOK AI Coach, Auto-Schedule, GitHub/Linear Sync & Standup, Obsidian MCP, Binaural Beats, 12+ Pro Protocols, AES-256-GCM & cloud-folder backup mirror, Windows Hello, and full 6-slide Wrapped export.
• Pricing (Microsoft Store shows exact local currency): $2.99/mo · $19.99/yr · $29.99 Lifetime one-time (Vietnam reference: 49.000 ₫/mo · 199.000 ₫/yr · 299.000 ₫ Lifetime). Monthly and yearly subscriptions renew automatically until cancelled in your Microsoft account. Any 7-day free trial (yearly plan) applies as shown at checkout.
```

### What's new in this version (`6.0.1.0`)
```text
HabitGrid 6.0 ("Graphite Teal Bento"):
• Redesigned Graphite Teal Bento workspace across Today (12/8/4), Focus (7:5), Planner (4:8), Goals (6:6), Calendar Inspector, and sticky-name Matrix Board.
• Top-Center Dynamic Island pill anchored cleanly to the top edge with right-click float toggle and synced Pomodoro/Flowmodoro timer.
• Custom Graphite Teal bottom-right reminder & 21:00 streak rescue cards with Done / +1 / 30m / Skip quick actions (non-focus-stealing).
• Unified Liquid Glass dialogs and toasts across every screen.
• Expanded Free tier: up to 8 active habits, 4 goals, 5 daily time blocks, and 5 areas, plus localized pricing display.
```

### Product features *(tối đa 20 dòng — copy từng dòng vào ô Product features)*
1. `Local-first SQLite habit tracker with zero ads, zero tracking, and no account required`
2. `Three views: Bento Grid, Compact List, and Sticky-Name Matrix Board with density zoom`
3. `Top-Center Dynamic Island widget with right-click free-float toggle`
4. `Non-focus-stealing Graphite Teal reminder cards with Done, +1, 30m, and Skip buttons`
5. `Time-Blocking Planner with Morning & Evening Rituals plus Auto-Schedule`
6. `Built-in Pomodoro & Flowmodoro timer with ambient soundscapes and Binaural Beats`
7. `Month, Quarter, Year & 5-Year Goals with Milestones and 12+ Protocol packs`
8. `Guilt-free Momentum Score (0–100) and Gentle Streak Repair`
9. `Local PIN & Windows Hello Journal Lock, Discreet Mode, and AES-256-GCM backups`
10. `Optional BYOK AI Coach, GitHub/Linear issue sync, Obsidian MCP & localhost Webhook`

### Desktop Screenshots (`docs/store/screenshots/v6.0/en/`) & Captions
| # | File | Caption (`en-us`) |
|---|---|---|
| 1 | `01-today-bento.png` | `Today Bento workspace with Momentum Score, Top 3 Priorities, and quick check-ins` |
| 2 | `02-planner-rituals.png` | `Daily Time-Blocking Planner with Morning Intention and Evening Shutdown rituals` |
| 3 | `03-focus-island-toast.png` | `Pomodoro & Flowmodoro Focus Studio synced with Top-Center Dynamic Island & Corner Toasts` |
| 4 | `04-goals-protocols.png` | `Long-horizon Goals, Milestones, and one-tap scientific Protocol packs` |
| 5 | `05-insights-analytics.png` | `52-Week Consistency Heatmap, Weekday Radar, and Mood correlation insights` |
| 6 | `06-matrix-board.png` | `Sticky-Name Multi-Day Habit Matrix Board with instant filters and zoom density` |

### Search terms *(tối đa 7 cụm, mỗi cụm ≤ 30 ký tự)*
`habit tracker`, `daily planner`, `time blocking`, `focus timer`, `desktop widget`, `streak tracker`, `productivity`

---

## 2. Tiếng Việt (`vi-vn`)

### Short description *(≤ 100 ký tự — 99 ký tự)*
```text
Habit tracker Graphite Teal Bento: Today, Focus, Planner, Dynamic Island & Widget. Dữ liệu tại máy.
```

### Description
```text
HabitGrid 6.0 ("Graphite Teal Bento") giúp bạn xây dựng thói quen, lập kế hoạch theo khung giờ và tập trung sâu mỗi ngày trong giao diện Windows 11 mượt mà, không áp lực.

Kiến trúc Local-First: dữ liệu thói quen, nhật ký và mục tiêu lưu cục bộ trên máy tính Windows của bạn. Không cần tài khoản, không quảng cáo, không theo dõi hành vi.

TODAY BENTO & 3 CHẾ ĐỘ XEM LINH HOẠT
• Chuyển đổi tức thì giữa Thẻ lưới (Grid), Dòng gọn (List) và Bảng Ma trận (Matrix Board) có cột tên cố định và thanh phóng to/thu nhỏ mật độ ô.
• Hỗ trợ thói quen có/không, đếm số lần, đo thời lượng, thói quen hai chiều (+/−), nghỉ cuối tuần, Goal of the Day (×2 XP & xu) và Quick To-Do Inbox.
• Sửa chuỗi nhẹ nhàng (Gentle Streak Repair), điểm Momentum (0–100) và kho Habit Packs 1-chạm.

PLANNER, MỤC TIÊU & FOCUS TIMER
• Planner Time-Blocking: sắp xếp khung giờ làm việc trong ngày, tổng kết Sáng/Tối (Daily Rituals), cùng tự động xếp lịch Auto-Schedule và đồng bộ đầu việc GitHub/Linear + Daily Standup (Pro).
• Goals & Protocols: quản lý mục tiêu theo tháng/quý/năm/5 năm với cột mốc (Milestones) và hơn 12 bộ Protocols khoa học (Pro).
• Focus Timer (Pomodoro & Flowmodoro): chạy thẳng trên thanh Focus Bar đầu ứng dụng hoặc đồng bộ ra Dynamic Island, hỗ trợ âm thanh nền & sóng não Binaural Beats α/β/θ/γ (Pro).

DYNAMIC ISLAND, THÔNG BÁO GÓC & QUYỀN RIÊNG TƯ
• Dynamic Island ghim giữa mép trên màn hình cùng nút chuột phải đổi nhanh sang thẻ nổi tự do; thêm Today List, Multi Grid, Buddy, Goals và Moments Widget (Pro).
• Thẻ thông báo góc dưới-phải đồng bộ Graphite Teal cho nhắc giờ thói quen và cứu chuỗi lúc 21:00, có nút Xong / +1 / 30 phút / Bỏ qua ngay mà không cướp con trỏ gõ.
• Khóa Nhật ký bằng mã PIN (Free) hoặc Windows Hello (Pro), Chế độ Kín đáo (Discreet Mode) che tên thói quen nhạy cảm, cùng sao lưu tự động, xuất CSV/JSON và sao lưu mã hóa AES-256-GCM (Pro).
• Dành cho người dùng chuyên sâu (Pro): tích hợp AI Coach (BYOK), Obsidian Vault & Local MCP Server, và Localhost Webhook cho Stream Deck / Raycast / AutoHotkey.

GÓI MIỄN PHÍ VÀ HABITGRID PRO
• Gói Miễn phí (Free) hào phóng cho nhu cầu hằng ngày: tối đa 8 thói quen đang chạy, 4 Mục tiêu, 5 khung giờ/ngày, 5 Lĩnh vực (Areas), 3 Bước con/thói quen, 3 Freeze, Focus Pomodoro/Flowmodoro, 3 Gói Protocols miễn phí, 1 Widget desktop, khóa PIN và xuất CSV/JSON.
• HabitGrid Pro mở khóa không giới hạn thói quen, mục tiêu, khung giờ & Areas; tối đa 3 Widget lưới + Buddy/Goals/Khoảnh khắc; AI Coach (BYOK), Auto-Schedule, GitHub/Linear Sync & Standup, Obsidian MCP, Binaural Beats, toàn bộ 12+ Protocols Pro, sao lưu AES-256-GCM & cloud mirror, Windows Hello và Wrapped 6 slide 1080×1920.
• Giá tham khảo (Microsoft Store hiển thị đúng tiền tệ theo vùng): 49.000 ₫/tháng · 199.000 ₫/năm · 299.000 ₫ trọn đời (Quốc tế: $2.99/tháng · $19.99/năm · $29.99 trọn đời). Gói tháng và năm tự gia hạn qua Microsoft Store cho tới khi bạn hủy trong tài khoản Microsoft; dùng thử 7 ngày (nếu bật trên gói năm) áp dụng đúng theo màn hình thanh toán.
```

### What's new in this version (`6.0.1.0`)
```text
HabitGrid 6.0 ("Graphite Teal Bento"):
• Thiết kế lại toàn bộ giao diện Graphite Teal Bento: Today Bento (12/8/4), Focus (7:5), Planner (4:8), Goals (6:6), Calendar Inspector và Matrix Board cố định cột tên.
• Dynamic Island ghim sát giữa mép trên màn hình, chuột phải để chuyển nhanh giữa ghim đầu màn hình và thả nổi tự do.
• Thẻ thông báo góc dưới-phải đồng bộ Graphite Teal cho nhắc giờ & cứu chuỗi 21:00 với nút Xong / +1 / 30 phút / Bỏ qua mà không làm mất focus khi đang gõ.
• Đồng bộ hộp thoại & toast phong cách Liquid Glass toàn ứng dụng.
• Mở rộng gói Miễn phí: 8 thói quen, 4 mục tiêu, 5 khung giờ/ngày và 5 lĩnh vực (Areas).
```

### Product features *(tối đa 20 dòng)*
1. `Theo dõi thói quen Local-First: dữ liệu lưu tại máy, không tài khoản, không quảng cáo`
2. `3 chế độ xem: Thẻ lưới Bento, Danh sách gọn và Bảng Ma trận cố định cột tên`
3. `Dynamic Island ghim mép trên màn hình, chuột phải chuyển sang chế độ nổi tự do`
4. `Thẻ thông báo góc phải nhắc giờ & cứu chuỗi với nút Xong, +1, 30 phút, Bỏ qua`
5. `Lịch khung giờ Time-Blocking Planner kèm tổng kết Sáng/Tối và Auto-Schedule`
6. `Focus Timer Pomodoro & Flowmodoro cùng âm thanh nền và sóng não Binaural Beats`
7. `Quản lý Mục tiêu tháng/quý/năm/5 năm với Cột mốc và hơn 12 bộ Protocols khoa học`
8. `Điểm Momentum (0–100) và cơ chế Sửa chuỗi nhẹ nhàng không gây áp lực`
9. `Khóa Nhật ký bằng PIN / Windows Hello, Chế độ Kín đáo và sao lưu AES-256-GCM`
10. `Tùy chọn AI Coach (BYOK), đồng bộ GitHub/Linear, Obsidian MCP & Webhook nội máy`

### Desktop Screenshots (`docs/store/screenshots/v6.0/vi/`) & Captions
| # | File | Caption (`vi-vn`) |
|---|---|---|
| 1 | `01-today-bento.png` | `Không gian Today Bento với điểm Momentum, Top 3 ưu tiên và check-in nhanh` |
| 2 | `02-planner-rituals.png` | `Lịch Time-Blocking hằng ngày kèm nghi thức Khởi đầu sáng & Khép ngày tối` |
| 3 | `03-focus-island-toast.png` | `Focus Studio Pomodoro/Flowmodoro đồng bộ Dynamic Island & thẻ thông báo góc` |
| 4 | `04-goals-protocols.png` | `Mục tiêu dài hạn theo cột mốc cùng hơn 12 gói Protocols khoa học` |
| 5 | `05-insights-analytics.png` | `Bản đồ nhiệt 52 tuần, biểu đồ ngày trong tuần và phân tích tương quan tâm trạng` |
| 6 | `06-matrix-board.png` | `Bảng Ma trận thói quen cố định cột tên với bộ lọc và tùy chỉnh mật độ ô` |

### Search terms *(tối đa 7 cụm, mỗi cụm ≤ 30 ký tự)*
`theo dõi thói quen`, `habit tracker`, `quản lý thời gian`, `time blocking`, `pomodoro`, `desktop widget`, `mục tiêu`

---

## 3. 日本語 (`ja-jp`)

### Short description *(≤ 100 文字 — 84 文字)*
```text
Graphite Teal BentoデザインのWindows向けローカルファースト習慣管理。Today・Planner・Focus・Dynamic Island搭載。
```

### Description
```text
HabitGrid 6.0（"Graphite Teal Bento"）は、落ち着いたWindows 11ネイティブUIで習慣化・タイムブロッキング・深い集中をひとつにまとめるワークスペースです。

ローカルファースト設計：習慣、記録、ジャーナル、目標データはすべてお使いのWindows PC内に保存されます。アカウント登録不要、広告なし、トラッキングなし。

TODAY BENTO と3つの表示モード
• グリッドタイル、コンパクトリスト、名前列固定＆表示密度ズーム対応のマトリックスボードを瞬時に切り替え。
• 達成/未達成・回数・時間・プラスマイナス（+/−）のデュアル習慣、週末オフ設定、Goal of the Day（XP＆コイン2倍）、Quick To-Do Inboxに対応。
• 罪悪感のないモメンタムスコア（0〜100）、ジェントルストリーク修復、ワンタップテンプレートを搭載。

タイムブロッキング・目標管理・集中タイマー
• Planner：1日の時間割ブロック、朝/夜の振り返り（Daily Rituals）、自動スケジュール（Auto-Schedule）、GitHub/Linear連携＆Daily Standup（Pro）に対応。
• Goals & Protocols：月・四半期・年・5年単位の目標とマイルストーン管理、12種類以上の科学的プロトコルパック（Pro）を収録。
• Focus Timer（ポモドーロ＆フローモドーロ）：上部のFocusバーとDynamic Islandに同期し、環境音やα/β/θ/γバイノーラルビート（Pro）も利用可能。

DYNAMIC ISLAND・デスクトップ通知カード・プライバシー
• 画面上部中央にドッキングするDynamic Island（右クリックで自由配置フローティングに切替）。Today List、Multi Grid、Buddy、Goals、Momentsウィジェット（Pro）も展開可能。
• 入力中のフォーカスを奪わない右下のGraphite Teal通知カードから、完了 / +1 / 30分延期 / スキップを即座に操作（標準Windows通知への自動フォールバック付き）。
• ローカルPIN（無料）またはWindows Hello（Pro）によるジャーナルロック、画面共有時に名前を隠すDiscreet Mode、CSV/JSON書き出し、AES-256-GCM暗号化バックアップ（Pro）を搭載。
• パワーユーザー向け（Pro）：BYOK AIコーチ、Obsidian Vault＆ローカルMCPサーバー、Stream Deck / Raycast / AutoHotkey向けローカルWebhook対応。

無料プランと HABITGRID PRO
• 充実した無料プラン：アクティブ習慣8個、目標4個、1日の時間ブロック5件、エリア5個、サブステップ3個/習慣、ストリークフリーズ3回、ポモドーロ/フローモドーロ、無料プロトコル3種、デスクトップウィジェット1個、PINロック、CSV/JSON書き出し。
• HabitGrid Proでは習慣・目標・時間ブロック・エリアが無制限になるほか、最大3つのグリッドウィジェット＋Buddy/Goals/Moments、BYOK AIコーチ、自動スケジュール、GitHub/Linear連携、Obsidian MCP、バイノーラルビート、12種類以上のProプロトコル、AES-256-GCM暗号化＆クラウドフォルダ同期バックアップ、Windows Hello、6枚構成Wrapped書き出しを解放します。
• 価格（Microsoft Storeの決済画面にお住まいの地域の通貨で正確に表示されます · 米ドル参考：$2.99/月 · $19.99/年 · $29.99買い切り）。月額・年額プランはMicrosoftアカウントで解約するまで自動更新されます。年額プランの7日間無料トライアルはストア決済画面の条件に従って適用されます。
```

### What's new in this version (`6.0.1.0`)
```text
HabitGrid 6.0 ("Graphite Teal Bento"):
• 新デザイン「Graphite Teal Bento」へ刷新：Today (12/8/4)、Focus (7:5)、Planner (4:8)、Goals (6:6)、カレンダー詳細、名前列固定マトリックスボード。
• 画面上端中央のDynamic Islandピルを追加（右クリックでフローティング切替、ポモドーロ/フローモドーロ連携）。
• 作業の邪魔をしない右下のカスタム通知カード（完了 / +1 / 30分 / スキップ対応）と21:00ストリーク救済通知。
• アプリ全体のダイアログとトーストをLiquid Glassスタイルに統一。
• 無料プランを拡充：アクティブ習慣8個・目標4個・時間ブロック5件/日・エリア5個まで無料利用可能。
```

### Product features *(tối đa 20 dòng)*
1. `アカウント不要・広告なし・PC内完結のローカルファーストSQLite習慣管理`
2. `Bentoグリッド・コンパクトリスト・名前列固定マトリックスの3モード表示`
3. `画面上端中央Dynamic Island（右クリックで自由配置フローティングに切替）`
4. `フォーカスを奪わない通知カード（完了 / +1 / 30分 / スキップを即時実行）`
5. `朝夜のルーティン振り返り＆自動スケジュール対応のタイムブロックPlanner`
6. `ポモドーロ＆フローモドーロ集中タイマー（環境音＆バイノーラルビート対応）`
7. `月・四半期・年・5年目標のマイルストーン管理と12種類以上のプロトコル`
8. `モメンタムスコア（0〜100）と無理なく続けられるストリーク修復機能`
9. `PIN / Windows Helloロック、非表示Discreet Mode、AES-256-GCM暗号化バックアップ`
10. `BYOK AIコーチ、GitHub/Linear連携、Obsidian MCP、ローカルWebhook（任意設定）`

### Desktop Screenshots (`docs/store/screenshots/v6.0/ja/`) & Captions
| # | File | Caption (`ja-jp`) |
| 1 | `01-today-bento.png` | `モメンタムスコア・Top 3優先タスク・クイック記録を備えたToday Bento画面` |
| 2 | `02-planner-rituals.png` | `1日の時間ブロック計画と朝・夜のリチュアル振り返りPlanner` |
| 3 | `03-focus-island-toast.png` | `Dynamic Island＆デスクトップ通知カードと連動するFocus Studio` |
| 4 | `04-goals-protocols.png` | `長期目標のマイルストーン管理とワンタップのプロトコルパック` |
| 5 | `05-insights-analytics.png` | `52週間の継続ヒートマップ・曜日別レーダー・気分との相関分析` |
| 6 | `06-matrix-board.png` | `名前列固定のマトリックスボードで複数習慣の達成状況を一覧表示` |

### Search terms *(tối đa 7 cụm, mỗi cụm ≤ 30 文字)*
`習慣管理`, `habit tracker`, `タイムブロッキング`, `ポモドーロ`, `目標管理`, `デスクトップウィジェット`, `生産性`

---

## 4. 한국어 (`ko-kr`)

### Short description *(≤ 100 자 — 78 자)*
```text
Graphite Teal Bento 습관 트래커: Today, Focus, Planner, Dynamic Island & 위젯. 로컬 저장.
```

### Description
```text
HabitGrid 6.0("Graphite Teal Bento")은 차분하고 선명한 Windows 11 네이티브 환경에서 습관 형성, 타임 블로킹 일정 관리, 깊은 집중을 하나로 연결해 주는 생산성 워크스페이스입니다.

로컬 우선(Local-First) 아키텍처: 습관, 체크인, 저널, 목표 데이터는 모두 사용자의 Windows PC 내부에 저장됩니다. 계정이 필요 없으며 광고나 사용자 추적도 없습니다.

TODAY BENTO & 3가지 보기 모드
• 그리드 타일, 컴팩트 리스트, 이름 열이 고정되고 밀도 확대/축소가 가능한 매트릭스 보드를 즉시 전환할 수 있습니다.
• 완료형/횟수형/시간형/양방향(+/−) 습관, 주말 휴식 규칙, 오늘의 목표(XP & 코인 2배), Quick To-Do Inbox를 지원합니다.
• 죄책감 없는 모멘텀 점수(0~100), 유연한 연속 기록 복구(Gentle Streak Repair), 원탭 습관 템플릿을 제공합니다.

타임 블로킹 플래너 · 목표 · 포커스 타이머
• Planner: 하루 시간 블록 배치, 아침 목표 & 저녁 마감 회고(Daily Rituals), 자동 일정 배치(Auto-Schedule), GitHub/Linear 이슈 동기화 및 Daily Standup(Pro)을 지원합니다.
• Goals & Protocols: 월/분기/연/5년 단위 목표와 마일스톤 관리 및 12종 이상의 검증된 프로토콜 팩(Pro)을 제공합니다.
• Focus Timer(뽀모도로 & 플로우모도로): 상단 Focus 바와 Dynamic Island가 실시간 연동되며 배경 사운드 및 α/β/θ/γ 바이노럴 비트(Pro)를 지원합니다.

DYNAMIC ISLAND · 알림 카드 · 개인정보 보호
• 화면 상단 중앙에 고정되는 Dynamic Island(우클릭으로 자유 플로팅 전환)와 Today List, Multi Grid, Buddy, Goals, Moments 데스크톱 위젯(Pro)을 지원합니다.
• 타이핑 중 포커스를 빼앗지 않는 우측 하단 Graphite Teal 알림 카드에서 완료 / +1 / 30분 / 건너뛰기를 바로 처리할 수 있습니다(기본 Windows 알림 자동 폴백 포함).
• 로컬 PIN(무료) 또는 Windows Hello(Pro)로 저널 잠금, 화면 공유 시 민감한 이름을 가리는 Discreet Mode, CSV/JSON 내보내기 및 AES-256-GCM 암호화 백업(Pro)을 제공합니다.
• 파워 유저용(Pro): BYOK AI 코치, Obsidian Vault & 로컬 MCP 서버, Stream Deck / Raycast / AutoHotkey 연동용 로컬호스트 Webhook을 지원합니다.

무료 플랜 및 HABITGRID PRO
• 넉넉한 무료(Free) 플랜: 활성 습관 최대 8개, 목표 4개, 하루 시간 블록 5개, 영역(Areas) 5개, 습관당 하위 단계 3개, 스트릭 프리즈 3개, 뽀모도로/플로우모도로, 무료 프로토콜 3종, 데스크톱 위젯 1개, 로컬 PIN 잠금, CSV/JSON 내보내기.
• HabitGrid Pro 업그레이드 시 습관·목표·시간 블록·영역 무제한, 최대 3개 그리드 위젯 + Buddy/Goals/Moments, BYOK AI 코치, Auto-Schedule, GitHub/Linear 동기화, Obsidian MCP, 바이노럴 비트, 12종 이상 Pro 프로토콜, AES-256-GCM 암호화 및 클라우드 폴더 미러 백업, Windows Hello, 6슬라이드 Wrapped 내보내기가 열립니다.
• 가격(Microsoft Store 결제 화면에서 현지 통화로 정확히 표시됩니다 · USD 기준: 월 $2.99 · 연 $19.99 · 평생 $29.99). 월간 및 연간 구독은 Microsoft 계정에서 취소할 때까지 자동 갱신되며, 연간 플랜의 7일 무료 체험은 결제 화면의 안내 조건에 따라 적용됩니다.
```

### What's new in this version (`6.0.1.0`)
```text
HabitGrid 6.0 ("Graphite Teal Bento"):
• Graphite Teal Bento UI 전면 개편: Today(12/8/4), Focus(7:5), Planner(4:8), Goals(6:6), 캘린더 상세 보기, 이름 고정 매트릭스 보드.
• 화면 상단 중앙에 밀착되는 Dynamic Island 추가(우클릭 플로팅 전환 및 뽀모도로/플로우모도로 동기화).
• 입력 포커스를 방해하지 않는 우측 하단 커스텀 알림 카드(완료 / +1 / 30분 / 건너뛰기) 및 21:00 연속 기록 구조 알림.
• 앱 전체 대화상자 및 토스트를 Liquid Glass 스타일로 통일.
• 무료 플랜 확대: 활성 습관 8개, 목표 4개, 하루 시간 블록 5개, 영역 5개까지 무료 지원.
```

### Product features *(tối đa 20 dòng)*
1. `계정·광고·추적 없이 PC에 로컬 저장되는 Local-First SQLite 습관 트래커`
2. `Bento 그리드, 컴팩트 리스트, 이름 고정 매트릭스 보드 3가지 보기 전환`
3. `상단 중앙 Dynamic Island 위젯 (우클릭으로 자유 플로팅 모드 즉시 전환)`
4. `포커스를 빼앗지 않는 알림 카드 (완료 / +1 / 30분 / 건너뛰기 원클릭)`
5. `아침·저녁 회고 루틴과 Auto-Schedule을 지원하는 타임 블로킹 플래너`
6. `뽀모도로 & 플로우모도로 집중 타이머 (배경음 및 바이노럴 비트 지원)`
7. `월/분기/연/5년 목표 마일스톤 관리 및 12종 이상 과학적 프로토콜 팩`
8. `모멘텀 점수(0~100) 및 부담 없는 연속 기록 복구(Streak Repair)`
9. `PIN / Windows Hello 저널 잠금, Discreet Mode 및 AES-256-GCM 암호화 백업`
10. `선택형 BYOK AI 코치, GitHub/Linear 연동, Obsidian MCP 및 로컬 Webhook`

### Desktop Screenshots (`docs/store/screenshots/v6.0/ko/`) & Captions
| # | File | Caption (`ko-kr`) |
| 1 | `01-today-bento.png` | `모멘텀 점수, Top 3 우선순위, 빠른 체크인을 담은 Today Bento 홈 화면` |
| 2 | `02-planner-rituals.png` | `하루 타임 블로킹 플래너와 아침·저녁 데일리 회고 루틴` |
| 3 | `03-focus-island-toast.png` | `상단 Dynamic Island 및 하단 알림 카드와 실시간 연동되는 Focus Studio` |
| 4 | `04-goals-protocols.png` | `장기 목표 마일스톤 관리와 원탭 습관 프로토콜 팩` |
| 5 | `05-insights-analytics.png` | `52주 연속 히트맵, 요일별 레이더 및 기분 상관관계 분석 인사이트` |
| 6 | `06-matrix-board.png` | `이름 열 고정 매트릭스 보드로 여러 습관의 주간 기록을 한눈에 관리` |

### Search terms *(tối đa 7 cụm, mỗi cụm ≤ 30 자)*
`습관 트래커`, `habit tracker`, `타임 블로킹`, `포모도로`, `목표 관리`, `데스크톱 위젯`, `생산성`

---

## 5. Submission Options → Notes for certification *(Ghi chú gửi đội kiểm duyệt Microsoft)*

Dán nguyên khối sau ở bước **Submission Options → Notes for certification** để tránh bị đánh trượt nhầm do `runFullTrust`, `HabitGrid.WidgetHost.exe` hoặc `webcam`:

```text
Thank you for reviewing HabitGrid 6.0 (v6.0.1.0).

1. Architecture & Local-First Behavior:
- HabitGrid is a local-first WinUI 3 productivity workspace for Windows 10/11 (x64). No sign-in, account creation, or cloud registration is required to use any core feature; all habits, time blocks, goals, and focus logs stay locally in SQLite (%LocalAppData%).

2. Desktop Companion Process (runFullTrust & HabitGrid.WidgetHost.exe):
- In addition to the main WinUI 3 window (HabitGrid.WinUI.exe), the package includes a lightweight desktop companion (HabitGrid.WidgetHost.exe) packaged inside the same MSIX and launched optionally from Settings or via the opt-in StartupTask (disabled by default: Enabled="false").
- It renders the optional Top-Center Dynamic Island Focus HUD, Corner Smart Toast habit reminders, and desktop mini widgets over the desktop, communicating cleanly with the main app over local user-scoped Named Pipe IPC.

3. Optional Capabilities & External Integrations:
- Webcam capability: strictly optional and triggered only when the user explicitly clicks "Take photo" inside Moments/Check-in using CameraCaptureUI. All core features work normally if webcam permission is denied or no camera is attached.
- BYOK AI Coach, GitHub, Linear, and Localhost Webhook (127.0.0.1) / Local MCP (stdio) integrations in Settings are opt-in and disabled by default; secrets are encrypted locally via Windows DPAPI and no outbound API requests occur unless the user explicitly configures them.

4. Monetization (In-App Purchases):
- Generous Free tier includes up to 8 active habits, 4 goals, 5 daily time blocks, 5 areas, Focus Timer, Dynamic Island/Corner Toasts, and 30-day Insights.
- Optional "HabitGrid Pro" upgrades map to Store add-ons: plus_monthly, plus_yearly (7-day trial), and plus_lifetime.
- No promo/test unlock flags are enabled in this Store build.
```
