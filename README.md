# ClaudeUsageMeter

[English](README.en.md) · Tiếng Việt

Widget Windows nhỏ gọn, trong suốt, luôn nằm trên cùng, cho biết bạn đã dùng bao nhiêu % hạn mức Claude (gói thuê bao) trong khung **5 giờ** và **7 ngày**, và đang dùng **nhanh hay chậm hơn nhịp đều**.

![2 tài khoản](docs/screenshot-2-accounts.png)

Mỗi khung gồm 2 vòng tròn lồng nhau:

- **Vòng ngoài** = % đã dùng (xanh: đúng/chậm hơn nhịp · vàng: nhanh hơn nhịp · đỏ: nhanh nhiều hoặc ≥ 90%).
- **Vòng trong** (xanh dương) = % thời gian đã trôi của khung.
- **Vạch trắng** trên vòng ngoài = vị trí "nhịp đều".

Dưới vòng: thời gian còn lại và `▲ nhanh / ▼ chậm / ● đúng nhịp`. Rê chuột để xem giờ reset và dự kiến % lúc reset.

## Tính năng

- **Nhiều tài khoản**: mỗi tài khoản một khối 2 bộ vòng (xem [Nhiều tài khoản](#nhiều-tài-khoản)).
- **Cảnh báo**: thông báo Windows khi vượt mốc (mặc định 75% và 90%) và khi một khung được reset. Mỗi mốc chỉ báo 1 lần/chu kỳ.
- **Tự ẩn khi có app toàn màn hình** (game, video, trình chiếu) trên màn hình chứa widget; tự hiện lại sau đó.
- **Nhiều ngôn ngữ**: Tiếng Việt, English, 简体中文, 日本語, 한국어, Español (+ thêm bằng file JSON). Mặc định theo Windows.
- Dòng **ngày thanh toán** hằng tháng (tuỳ chọn, theo từng tài khoản).
- Nút ⟳ làm mới ngay; tự làm mới mỗi 10 phút; kéo thả đặt vị trí; chỉnh độ đặc của nền; icon khay; khởi động cùng Windows.

## Nguồn dữ liệu và quyền riêng tư

App chạy `claude -p "/usage" --no-session-persistence` rồi đọc dòng `Current session` / `Current week (all models)`.

- Lệnh này xử lý cục bộ trong CLI: **0 lượt gọi model, 0 token** (kiểm chứng bằng `--output-format json`), không tạo session rác.
- App **không đọc token/credentials của bạn**; chỉ gọi `claude` CLI và đọc kết quả in ra.
- Không có đường dẫn, email hay thông tin cá nhân nào trong mã nguồn. Mọi thứ riêng tư nằm trong cấu hình cục bộ (xem dưới), đã được `.gitignore`.
- Email của tài khoản (lấy từ `claude auth status`) chỉ lưu cục bộ trong `settings.json` để đặt tên hiển thị.

## Cấu hình

File: `%LOCALAPPDATA%\AI-Tools\ClaudeUsage\settings.json` (tạo tự động; mẫu có chú thích tại [settings.example.json](settings.example.json)).

| Khoá | Ý nghĩa | Mặc định |
|---|---|---|
| `RefreshMinutes` | Chu kỳ tự gọi lại CLI | `10` |
| `Language` | `auto`, `vi`, `en`, `zh`, `ja`, `ko`, `es`, hoặc mã của file ngôn ngữ riêng | `auto` |
| `AutoHideFullscreen` | Tự ẩn khi có app toàn màn hình | `true` |
| `AlertsEnabled` / `AlertOnReset` / `AlertThresholds` | Cảnh báo mức dùng, cảnh báo reset, các mốc % | `true` / `true` / `[75, 90]` |
| `Topmost`, `BackgroundOpacity` | Luôn trên cùng, độ đặc nền (0..1) | `true`, `0.55` |
| `ClaudePath` | Đường dẫn `claude.exe` nếu tự dò không ra | `null` |
| `Accounts[]` | `Name`, `ConfigDir`, `BillingDay` của từng tài khoản | 1 tài khoản mặc định |

**Đường dẫn claude CLI** (không bao giờ ghi trong mã nguồn). Thứ tự ưu tiên:

1. `ClaudePath` trong `settings.json`.
2. Biến môi trường `CLAUDE_USAGE_CLAUDE_PATH`, đặt trong Windows hoặc trong file `.env` (cạnh exe hoặc trong thư mục cấu hình ở trên; chỉ nhận biến `CLAUDE_USAGE_*`; xem [.env.example](.env.example)).
3. Tự dò: `PATH` → `~\.local\bin` → bản đi kèm app Claude desktop (`%LOCALAPPDATA%\Claude-Data\...`, lấy bản mới nhất) → npm.

## Nhiều tài khoản

Mỗi tài khoản là một thư mục cấu hình Claude riêng (`CLAUDE_CONFIG_DIR`) đã đăng nhập.

1. Tạo/đăng nhập một tài khoản khác: đặt biến `CLAUDE_CONFIG_DIR` trỏ tới một thư mục, chạy `claude` rồi `/login`.
2. Chuột phải widget → **Tài khoản → Thêm tài khoản…** → chọn thư mục đó. App kiểm tra bằng `claude auth status`.
3. Khi có ≥ 2 tài khoản, widget hiện tên (lấy từ email, hoặc đặt `Name` trong settings) phía trên mỗi khối. Xoá tài khoản ở cùng menu.

## Cảnh báo

Thông báo kiểu Windows (qua icon khay). Mốc đã báo được nhớ lại (kể cả khi khởi động lại app) và chỉ báo lại khi sang chu kỳ mới hoặc mức dùng tụt xuống dưới mốc. Có thể tắt/bật trong menu chuột phải.

## Thêm ngôn ngữ

Tạo `%LOCALAPPDATA%\AI-Tools\ClaudeUsage\lang\<mã>.json`, ví dụ `fr.json`, là một object `{ "khoá": "chuỗi" }`. Khoá thiếu sẽ lấy từ tiếng Anh. Xem toàn bộ khoá trong [Languages.cs](Languages.cs) (`"lang.name"` là tên hiển thị trong menu). Sau đó chọn ở **Ngôn ngữ** (file cùng mã với ngôn ngữ dựng sẵn sẽ ghi đè từng khoá).

## Dùng

- Kéo thả bất kỳ chỗ nào để đổi vị trí (nhớ vị trí). Chuột phải: toàn bộ tuỳ chọn. Icon khay: nhấp trái để hiện/ẩn; chấm màu trên icon = tình trạng xấu nhất trong mọi khung.
- Lần chạy đầu tự bật "khởi động cùng Windows" (`HKCU\...\Run`, không cần admin); tắt ở menu.

## Build

Cần .NET 9 SDK (chạy cần .NET 9 Desktop Runtime).

```powershell
.\build.ps1           # publish vào .\dist rồi chạy
.\build.ps1 -NoRun
```

Kiểm tra: `dist\ClaudeUsageMeter.exe --selftest out.txt` (parser, ngôn ngữ, cảnh báo, CLI thật; ghi kết quả ra file).
Ảnh minh hoạ với dữ liệu giả: `dist\ClaudeUsageMeter.exe --snapshot out.png [lang] [accounts] [bgOpacity]`.

## Tài nguyên

`Assets/logo.png` và `Assets/app.ico` là logo của tác giả (M-Software). Nếu fork, hãy thay bằng icon của bạn.

## Giấy phép

[MIT](LICENSE). Giấy phép này áp dụng cho mã nguồn; logo trong `Assets/` là thương hiệu của M-Software, không nằm trong phạm vi cấp phép.
