# HabitGrid

HabitGrid là ứng dụng Windows để theo dõi thói quen, lên kế hoạch trong ngày và tập trung. Ứng dụng lưu thói quen, lượt check-in và nhật ký trong SQLite trên máy. Các tích hợp tùy chọn có thể kết nối với dịch vụ bên ngoài khi được cấu hình.

## Tính năng

- Check-in theo trạng thái, số lần hoặc thời lượng. Xem tiến độ qua bảng Today, lịch và heatmap.
- Lên lịch bằng Planner, chia mục tiêu thành các mốc và theo dõi việc cần làm trong ngày.
- Dùng bộ đếm Pomodoro hoặc Flowmodoro và theo dõi phiên tập trung từ Dynamic Island.
- Dùng widget trên desktop để xem thói quen và check-in nhanh.
- Ghi nhật ký, theo dõi tâm trạng, xuất dữ liệu và sao lưu.
- Giao diện hỗ trợ tiếng Việt, tiếng Anh, tiếng Nhật và tiếng Hàn.

## Build và chạy trên Windows

Cần Windows x64 (Windows 10 phiên bản 2004, build 19041 trở lên, hoặc Windows 11) và .NET 10 SDK. Chạy các lệnh từ thư mục gốc của repo.

```powershell
dotnet restore HabitGrid.sln
dotnet build HabitGrid.sln -c Release --no-restore
dotnet run --project src/HabitGrid.WinUI/HabitGrid.WinUI.csproj -c Release -p:Platform=x64
```

Để kiểm tra riêng WidgetHost sau khi build, chạy `pwsh -File tools/run-widgets.ps1`. Script sẽ khởi động lại WidgetHost nếu tiến trình đang chạy.

### Kiểm thử

```powershell
dotnet test HabitGrid.sln -c Release --no-build
```

### Đóng gói Microsoft Store

Script `build/package-store.ps1` cần Windows SDK có `makeappx.exe` và tạo gói MSIX chưa ký trong `artifacts/store/`. Xem [quy tắc phiên bản](.agents/rules/release-versioning.md) và [hướng dẫn nộp hồ sơ](docs/store/HUONG-DAN-DIEN-HO-SO.md) trước khi đóng gói bản phát hành.

## Cấu trúc repo

| Thành phần | Vai trò |
| --- | --- |
| `HabitGrid.WinUI` | Ứng dụng WinUI 3 |
| `HabitGrid.WidgetHost`, `HabitGrid.UI` | Tiến trình widget WPF và các điều khiển dùng chung |
| `HabitGrid.Core`, `HabitGrid.Data` | Domain, SQLite, migration và sao lưu |
| `HabitGrid.Presentation`, `HabitGrid.Platform` | View model, logic trình bày và tích hợp Windows |
| `HabitGrid.Package`, `build/` | Manifest, tài nguyên và script đóng gói |
| `tests/` | Các dự án kiểm thử |

## Quyền riêng tư và hỗ trợ

- [Chính sách quyền riêng tư](docs/store/privacy-policy.md)
- [Điều khoản sử dụng](docs/store/terms-of-use.md)
- Hỗ trợ qua email `developerhoangtruong@gmail.com`
