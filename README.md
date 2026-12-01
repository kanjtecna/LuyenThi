# Luyện Thi

Ứng dụng luyện thi dùng chung Razor UI cho host Web ASP.NET Core và Windows Forms (`BlazorWebView`). Nghiệp vụ, lưu trữ, giao diện và host được tách thành các project riêng.

## Cấu trúc

```text
src/
  LuyenThi.Domain/         Mô hình ngân hàng câu hỏi, đề thi, lượt thi
  LuyenThi.Application/    Quy tắc tạo đề, chấm điểm, nhập CSV, cổng repository/AI
  LuyenThi.Infrastructure/ SQLite repository, migration JSON cũ, dữ liệu mẫu
  LuyenThi.UI/              Razor Class Library: trang và CSS dùng chung
  LuyenThi.Web/             ASP.NET Core + Blazor Server interactive
  LuyenThi.WinForms/        Windows Forms + BlazorWebView dùng chung Razor UI
```

`Domain` không phụ thuộc host hoặc UI. `Application` chứa quy tắc nghiệp vụ và interface lưu trữ/sinh câu hỏi. `Infrastructure` cài các interface; hai host đăng ký cùng dịch vụ và Razor UI.

## Chạy thử

Cần .NET 10 SDK. Trong thư mục solution, chạy Web:

```powershell
dotnet run --project src/LuyenThi.Web
```

Web dùng địa chỉ `http://localhost:5199`. Chạy WinForms trên Windows:

```powershell
dotnet run --project src/LuyenThi.WinForms
```

Để mang WinForms sang máy Windows khác mà không cài .NET, publish bản self-contained:

```powershell
dotnet publish src/LuyenThi.WinForms -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -o publish/win-x64
```

Chạy `LuyenThi.WinForms.exe --initialize-database` để tạo SQLite cùng dữ liệu mẫu mà không mở cửa sổ; sau đó chạy `LuyenThi.WinForms.exe`. `LuyenThi.db` nằm cạnh executable. Đóng ứng dụng rồi sao chép cả thư mục publish để mang theo database. Đặt thư mục ở nơi người dùng có quyền ghi (ví dụ Documents), không phải `Program Files`. Máy đích vẫn cần Microsoft Edge WebView2 Runtime. Lần đầu build/publish cần restore các gói NuGet.

## Chức năng

1. Trang **Ngân hàng câu hỏi** có dữ liệu mẫu Toán và Vật lý; tạo danh sách, thêm câu thủ công, nhập CSV UTF-8 hoặc bấm **Sửa** để chỉnh nội dung, phương án, đáp án đúng và giải thích.
2. CSV dùng cột `Prompt,OptionA,OptionB,OptionC,OptionD,CorrectIndex,Explanation`. `CorrectIndex` đếm từ `0` (A) đến `3` (D); trường có dấu phẩy cần đặt trong dấu ngoặc kép. Có tệp mẫu tại [samples/questions-template.csv](samples/questions-template.csv).
3. Trang **Tạo đề thi** phối trộn nhiều danh sách, cấu hình số câu, điểm mỗi câu, thời gian và trộn thứ tự.
4. Khi làm bài, mỗi lần hiện một câu; có thể bỏ qua, quay lại hoặc chọn nhanh câu bất kỳ. Bài tự nộp khi hết giờ.
5. **Lịch sử & thống kê** lưu kết quả theo họ tên/mã/lớp. **Duyệt câu hỏi AI** có luồng chấp nhận hoặc bỏ qua bản nháp.

Ô nội dung hỗ trợ LaTeX cơ bản như `$\frac{1}{2}$`, `$\sqrt{x}$`, `\times`, `\pi`; có nút chèn nhanh phân số, căn, nhân, pi và ≤. Bộ render gọn hỗ trợ phân số/căn đơn giản và một số ký hiệu phổ biến.

## SQLite và dữ liệu

Ngân hàng, đề, câu hỏi trong đề, lượt thi, câu trả lời và bản nháp được lưu trong SQLite. Web mặc định dùng `%LOCALAPPDATA%\LuyenThi\LuyenThi.db`; WinForms dùng `LuyenThi.db` cạnh executable để có thể copy cùng ứng dụng. Đặt biến môi trường `LUYENTHI_DATABASE_PATH` để đổi đường dẫn.

Lần đầu tạo database, ứng dụng tự nhập dữ liệu cũ từ `%LOCALAPPDATA%\LuyenThi\exam-data.json` nếu tệp đó tồn tại; file JSON cũ được giữ lại.

## Tích hợp AI

`IQuestionGenerator` là ranh giới tích hợp nhà cung cấp AI. `DemoQuestionGenerator` hiện tạo gợi ý minh họa, **không gọi mô hình AI thật**. Muốn sinh câu tương tự thực sự, thay adapter trong Infrastructure bằng dịch vụ AI và đưa khóa API vào cấu hình bảo mật, giữ nguyên bước duyệt trước khi chấp nhận.
