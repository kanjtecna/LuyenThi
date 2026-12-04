namespace LuyenThi.Application;

/// <summary>
/// Báo hiệu cho các Blazor circuit khác rằng dữ liệu luyện thi đã thay đổi,
/// để chúng tự làm mới dữ liệu đang hiển thị (tránh cache lỗi thời giữa nhiều người dùng).
/// Đăng ký singleton; các component đăng ký theo vòng đời circuit và hủy đăng ký khi Dispose.
/// </summary>
public interface IDataChangeNotifier
{
    event Action? Changed;
    void NotifyChanged();
}

public sealed class DataChangeNotifier : IDataChangeNotifier
{
    public event Action? Changed;

    public void NotifyChanged() => Changed?.Invoke();
}
