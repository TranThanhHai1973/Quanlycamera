# Camera Monitor — giám sát trạng thái camera nhà máy

ASP.NET Core MVC (C#, .NET 10) + SQL Server. Giao diện sáng, xanh điện, dùng được trên máy tính, máy tính bảng và điện thoại. Không dùng CDN nên chạy được trong mạng LAN không có internet.

## Chạy thử

Yêu cầu: .NET 10 SDK và SQL Server (bản đầy đủ, Express hoặc LocalDB).

```powershell
dotnet run
```

Mở http://localhost:5080. Lần chạy đầu ứng dụng **tự tạo CSDL `CameraMonitor`** và tài khoản admin đầu tiên (tên đăng nhập và mật khẩu ban đầu nằm ở mục `SeedAdmin` trong `appsettings.json`). Hệ thống bắt đổi mật khẩu ngay lần đăng nhập đầu.

## Cấu hình (`appsettings.json`)

| Mục | Ý nghĩa |
|---|---|
| `ConnectionStrings:Default` | Kết nối SQL Server. Mặc định `Server=localhost` + đăng nhập Windows. Dùng LocalDB: `Server=(localdb)\MSSQLLocalDB;Database=CameraMonitor;Trusted_Connection=True;TrustServerCertificate=True` |
| `Kestrel:Endpoints:Http:Url` | Địa chỉ/cổng web, mặc định `http://0.0.0.0:5080` |
| `Monitoring:IntervalMinutes` | Chu kỳ kiểm tra (mặc định 5 phút) |
| `Monitoring:ConfirmFailures` | Số lần lỗi liên tiếp mới coi là mất (mặc định 2, tức mất sau ~5 phút) |
| `Monitoring:RemindDaily` | `true`: camera mất kéo dài thì nhắc 1 thư/ngày; `false`: chỉ gửi 1 thư cho đến khi có tín hiệu lại |
| `Monitoring:PublicUrl` | Địa chỉ trang web, đưa vào nút "Mở trang giám sát" trong thư |
| `Smtp:*` | Máy chủ gửi email dự phòng (Host, Port, EnableSsl, User, Password, From). Nên cấu hình ở trang web *Quản trị → Máy chủ email* (lưu trong CSDL, mật khẩu mã hoá, có hiệu lực ngay); cấu hình trên web được ưu tiên hơn mục này |
| `Security:LanOnly` / `AllowedNetworks` | Chỉ cho phép truy cập từ các dải mạng nội bộ khai báo ở đây (mặc định: các dải IP riêng 10.x, 172.16–31.x, 192.168.x và localhost) |

Mật khẩu SMTP không nên để thẳng trong file nếu máy dùng chung: dùng biến môi trường `Smtp__Password` hoặc `dotnet user-secrets`.

## Quy trình sử dụng

1. **Nhà máy**: admin vào *Quản trị → Nhà máy*, thêm tên và địa chỉ.
2. **Đầu ghi**: *Đầu ghi & camera → Thêm đầu ghi*, chọn nhà máy, nhập địa chỉ và tài khoản đầu ghi (mật khẩu được mã hoá, không hiển thị lại).
   - **Hikvision (ISAPI)**: bấm *Kiểm tra kết nối* rồi *Đồng bộ camera* để lấy danh sách, tên, IP từ đầu ghi.
   - **Kiểm tra TCP (mọi hãng)**: thêm camera thủ công hoặc dán danh sách `Tên ; IP ; Cổng` từ Excel bằng *Nhập hàng loạt*.
3. **Email nhận cảnh báo**: *Quản trị → Email nhận cảnh báo*, thêm địa chỉ và bấm *Gửi thư kiểm tra*.
4. **Tài khoản**: *Quản trị → Tài khoản*. Vai trò **Người xem** chỉ xem trạng thái camera và lịch sử lỗi; **Quản trị viên** có toàn quyền. Mật khẩu lưu dạng băm một chiều nên không xem lại được; quên thì admin đặt lại ở trang *Sửa* (có nút tạo mật khẩu ngẫu nhiên).

## Quy tắc cảnh báo

- Kiểm tra mỗi 5 phút. Camera lỗi lần 1 → "đang kiểm tra lại"; lỗi lần 2 liên tiếp → **mất kết nối**, mở sự cố và gửi 1 thư (các camera cùng vòng gộp chung 1 thư).
- Camera có tín hiệu lại thì đóng sự cố. Mất lại sau đó là sự cố mới, gửi thư lại.
- Số thư tối đa cho mỗi lần mất và số ngày giữa hai thư đặt ở trang *Quản trị → Quy tắc gửi thư* (0 = nhắc đến khi có tín hiệu lại). Chưa lưu thì dùng mặc định: nhắc 1 thư/ngày (tắt bằng `RemindDaily=false`). "Ngày" theo giờ của máy chủ.
- Đầu ghi/VPN nhà máy đứt: camera của đầu ghi đó hiện **không xác định**, chỉ gửi 1 thư cho đầu ghi (không gửi từng camera).
- Gửi thư lỗi (SMTP): sẽ tự thử lại ở chu kỳ sau; lịch sử gửi xem ở trang *Email nhận cảnh báo*.

## Bảo mật

- Mật khẩu người dùng: PBKDF2-SHA256, 210.000 vòng. Mật khẩu đầu ghi: mã hoá bằng ASP.NET Data Protection; khoá lưu ở `App_Data/keys` (trên Windows được bọc thêm DPAPI theo máy). **Sao lưu thư mục này** cùng CSDL; mất khoá thì phải nhập lại mật khẩu các đầu ghi.
- Phân quyền kiểm tra ở máy chủ (không chỉ ẩn menu); đổi quyền hoặc khoá tài khoản có hiệu lực ngay. Sai mật khẩu 5 lần thì khoá 5 phút.
- Chỉ nên mở cổng 5080 trong mạng nội bộ. Windows có thể hỏi cho phép tường lửa lần đầu chạy: chỉ chọn mạng riêng (Private).
- Chưa dùng HTTPS. Nếu cần mã hoá đường truyền trong LAN, đặt sau IIS hoặc proxy có chứng chỉ.

## Giới hạn đã biết

- Chế độ **Hikvision (ISAPI)** đã được thử với máy chủ ISAPI giả (xác thực Basic), **chưa thử với đầu ghi thật** và chưa thử xác thực Digest, là kiểu đầu ghi thật thường dùng. Nếu *Kiểm tra kết nối* báo lỗi, gửi thông báo lỗi để chỉnh. Hãng khác (Dahua, Hanwha…) chưa có đọc tự động; dùng chế độ Kiểm tra TCP.
- Chế độ Kiểm tra TCP chỉ biết camera còn mở cổng, không phát hiện hình đen, mờ hoặc bị che.
- CSDL tạo bằng `EnsureCreated`, chưa có migration. Khi nâng cấp cấu trúc bảng ở bản sau cần thêm migration hoặc script.
- Chưa có kiểm thử tự động; đã kiểm thử tay các luồng chính (đăng nhập, phân quyền, quy tắc cảnh báo, gửi thư, chặn ngoài LAN, giao diện điện thoại).

## Chạy như dịch vụ Windows (tuỳ chọn)

```powershell
dotnet publish -c Release -o C:\CameraMonitor
sc.exe create CameraMonitor binPath= "C:\CameraMonitor\CameraMonitor.exe" start= auto
```

Thêm `builder.Host.UseWindowsService()` (gói `Microsoft.Extensions.Hosting.WindowsServices`) vào `Program.cs` trước khi dùng cách này.
